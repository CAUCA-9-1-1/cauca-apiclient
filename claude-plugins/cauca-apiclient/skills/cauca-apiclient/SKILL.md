---
name: cauca-apiclient
description: >
  Cauca.ApiClient, the Cauca library for typed HTTP clients between Cauca services (net10.0 and
  net11.0): FluentBaseService / FluentBaseSecureService and the Request(...) builder, automatic
  login and token refresh against Cause.SecurityManagement APIs, AddClient / AddSecureClient /
  AddCaucaExternalSystemAuth registration, retries, timeouts, exception mapping, and migration from
  the obsolete Flurl-based BaseService / BaseSecureService. Use it whenever code references
  Cauca.ApiClient, inherits one of its base classes, or when someone asks to write, fix, migrate or
  register a client that calls another Cauca API — even if the library is not named. Triggers:
  "client API", "appeler l'API de", "migrer vers FluentBaseService", "BaseSecureService obsolète",
  "AddSecureClient", "Flurl", "NotFoundApiException", "Cauca.ApiClient".
---

# Cauca.ApiClient

Package `Cauca.ApiClient` 4.2.0, `net10.0` and `net11.0`. Source: the `cauca-apiclient` repository
(GitHub `CAUCA-9-1-1`), project `Cauca.ApiClient/`. Every fact below was checked on 2026-12-07 against
the 4.2.0 source plus the fixes of issues #12 and #15 (route query, segment escaping, exception mapping,
body timeout, route and header validation, 429, shared client), which ship in the first release after
4.2.0. On 4.2.0 itself, read "Still on 4.2.0" below.
The repository's `docs/UPGRADING.md` is the migration guide. Where it disagrees with this skill, the
source wins.

New clients inherit `FluentBaseService<TConfiguration>` or `FluentBaseSecureService<TConfiguration>`
(namespace `Cauca.ApiClient.Services`). `BaseService` and `BaseSecureService` (Flurl) are `[Obsolete]`
and will be removed in a future major version.

Example in production: `caucaappsv2`, `CaucaAppsV2/Cause.CAD.Fire.Domain/WebApi/SurviRaoClient.cs` (a
plain client). It passes no `CancellationToken` and relies on the case-sensitive `GetResponseAsync<T>()`:
do not copy those two points.

```csharp
public class OrdersClient(OrdersConfiguration configuration, Func<HttpClient> clientFactory)
    : FluentBaseSecureService<OrdersConfiguration>(configuration, clientFactory, apiPrefix: "api")
{
    public Task<OrderDto> GetOrderAsync(Guid orderId, CancellationToken cancellationToken)
        => Request("orders").AppendSegment(orderId).GetAsync<OrderDto>(cancellationToken);
}

services.AddSingleton(new OrdersConfiguration { ApiBaseUrl = "...", RequestTimeoutInSeconds = 30, /* ... */ });
services.AddSecureClient<OrdersClient>(ServiceLifetime.Scoped);
```

## Where to read next

| Task | Read |
|---|---|
| Write requests: segments, query, headers, body, files, response types, errors | [references/fluent-requests.md](references/fluent-requests.md) |
| Register a client, configuration, timeouts, retries, lifetimes | [references/registration-and-resilience.md](references/registration-and-resilience.md) |
| Call a secured API: user or external-system login, refresh, `AddCaucaExternalSystemAuth` | [references/secure-clients.md](references/secure-clients.md) |
| Migrate a `BaseService` / `BaseSecureService` client | [references/migration-from-legacy.md](references/migration-from-legacy.md) |

## Facts that bite

**Configuration**
- `IConfiguration.RequestTimeoutInSeconds` defaults to `0` in any class that does not set it, and `0`
  cancels every request at once: each call fails with `NoResponseApiException` after the retries.
  Always set it.
- That timeout covers each whole attempt, body read included. Still pass the caller's token: it is
  the only bound on the full call (retries and secure-client phases add up).
- The constructor takes the concrete configuration type. `services.Configure<T>()` alone registers
  only `IOptions<T>`, so the client fails to resolve. Register the concrete instance.

**Construction**
- Take `Func<HttpClient>` in the constructor and pass it to the base. Without it, the base uses one
  `HttpClient` per call over one shared handler (2 minute connection lifetime, infinite timeout), and `AddClient` cannot
  inject the factory.
- `FluentBaseSecureService` has two constructors: `(configuration, policyBuilder)` and
  `(configuration, clientFactory, apiPrefix)`. You cannot pass both a factory and a custom retry
  policy builder.

**Requests**
- A query string written in the route (`Request("orders?status=open")`) is kept and merged with the
  builder's parameters; a builder parameter of the same name (case-insensitive) replaces it, a `null`
  one removes it. Prefer the builder methods anyway.
- Each segment is trimmed of leading and trailing `/`, then escaped with `Uri.EscapeDataString`: one
  value is exactly one segment (`AppendSegment("a/b")` → `a%2Fb`). Do **not** pre-escape: `%` becomes
  `%25`. Pass several path pieces as `AppendSegments("a", "b")`. A `null` segment throws
  `ArgumentNullException`, and an empty or whitespace-only one (`""`, `"/"`, `"  "`) throws
  `ArgumentException`; an empty `AppendSegments()` array throws `ArgumentException` and a `null` array
  `ArgumentNullException`. A segment holding a `.` or `..` part once split on `/` and `\` (`..`,
  `../admin`, `a/../b`) throws `ArgumentException`. Segments go into the path even when the route holds
  a query.
- The route and `apiPrefix` must be relative: an absolute URI (`https://host/x`), a value that still starts with `/`
  or `\` once its leading `/` and whitespace are trimmed (`\\host`, ` //host`; a plain leading `//` is trimmed), or a `.` / `..` path part (also `%2e`, `%2E%2e`, `a\..\b`, or hidden behind `%2F` / `%5C`
  as in `a%2F..%2Fb`) or a `#` in the route path throws `ArgumentException`, as does a final URI outside the base URL (scheme, host, port, path). `...`,
  `a..b`, `v1.2` and `..` in the route query are fine. This also covers the login and refresh URLs.
  A colon in the first path part reads as a URI scheme and throws: put such a value in `AppendSegment`,
  which sends it as `%3A`.
- Query values go through `Convert.ToString(value, InvariantCulture)`. Collections are not expanded
  (`ids=System.Collections.Generic.List...`), one key holds one value, and a `DateTime` comes out as
  `MM/dd/yyyy HH:mm:ss`. Pre-format dates (`"O"`) and avoid collection parameters.
- `PutAsync` and `PatchAsync` exist only as generic `PutAsync<T>()` / `PatchAsync<T>()`. With a JSON
  `T`, a 204 No Content throws `JsonException` after the server applied the change: use `<string>`.
- `WithHeader` / `WithHeaders` throw `ArgumentException` when a name contains CR, LF or NUL or a value holds
  anything but a tab and printable ASCII (0x20-0x7E; no accents, so encode such text first). The message
  never shows the value.
- `Content-Type` cannot be set: `WithHeader` drops content headers and bodies are always
  `application/json`.

**Errors and retries**
- 400, 401, 403, 404 and 500 become `BadParameterApiException`, `UnauthorizedApiException`,
  `ForbiddenApiException`, `NotFoundApiException` and `InternalErrorApiException`; no response becomes
  `NoResponseApiException`. 429 becomes `TooManyRequestsApiException` (derives from
  `UnexpectedStatusCodeApiException`), whose `RetryAfter` (`TimeSpan?`) comes from `Retry-After`; it is
  never retried. Any **other** non-2xx status (409, 422, 503 after retries…) becomes
  `UnexpectedStatusCodeApiException`, whose `StatusCode` property holds the code. All derive from
  `ApiClientException`; the request resent after a token refresh is mapped the same way. The `Body` of
  these exceptions holds at most the first 64 KB of the response.
- The default policy retries 408, 502, 503, 504 and timeouts 3 times (2 s, 4 s, 8 s) for **every**
  verb, POST included. A non-idempotent call can run twice on the server.
- When the status arrived but the body did not (timeout or connection cut while reading it), the call
  is **not** retried and throws `ResponseBodyNotReceivedApiException` (a `NoResponseApiException`
  carrying the received `StatusCode`): the server accepted the call, so do not blindly resend it.
- `ApiClientException.GetResponseAsync<T>()` deserializes the error body with default
  `JsonSerializer` options: property names are **case-sensitive**, unlike the client's own reads.

**Secure clients**
- The token lives in the client instance. `AddSecureClient` refuses `Singleton`; with the default
  `Transient` lifetime, every resolved instance logs in again. Prefer `Scoped` in a web API and one
  instance per unit of work in a worker.

## Still on 4.2.0

Until a consumer upgrades past 4.2.0, these 4.2.0 behaviours apply instead: a query in the route is
**dropped**; segments are **not escaped** (escape free text yourself); unmapped status codes (a 429
included, there is no `TooManyRequestsApiException`) and any failure of a request resent after a token
refresh escape as the internal `ApiHttpException` (catch `Exception`); `RequestTimeoutInSeconds` stops
at the response headers, so a stalled body blocks until the caller's token cancels. There is no
validation of routes, prefixes or header values; a `null` segment is skipped and an empty one gives an
empty path part; error bodies are not capped; without a factory, a new `HttpClient` is created per
request.

## Before production

These clients carry calls between 9-1-1 systems. Before a new or migrated client reaches production:
- compare the URLs, query strings, headers and bodies it sends with the previous version, in a test
  against a recorded or mocked server;
- test login, token expiry and refresh-token expiry against the real authentication API in a test
  environment;
- confirm the timeout and retry budget (up to 4 attempts × timeout + 14 s per phase; a secure client
  can chain login, request, refresh and resend) fits the caller's own deadline, and that retried POSTs
  are safe.
