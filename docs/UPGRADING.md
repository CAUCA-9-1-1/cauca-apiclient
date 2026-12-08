# Upgrading to the Fluent API

## Summary

`Cauca.ApiClient` now exposes a new fluent API built on `HttpClient` while keeping the original Flurl-based base classes available for compatibility.

Use this migration path:

1. Keep existing legacy clients working as-is.
2. Move one client at a time to `FluentBaseService<TConfiguration>` or `FluentBaseSecureService<TConfiguration>`.
3. Replace direct verb calls with `Request("...")` builder chains.
4. Register migrated clients with `services.AddClient<TClient>()` or `services.AddSecureClient<TClient>()`.

## Base class changes

Old:

```csharp
public class OrdersClient : BaseSecureService<MyConfiguration>
```

New:

```csharp
public class OrdersClient : FluentBaseSecureService<MyConfiguration>
```

Constructor shape for fluent clients:

```csharp
public OrdersClient(MyConfiguration configuration, Func<HttpClient> clientFactory)
    : base(configuration, clientFactory, "api")
{
}
```

## Request migration patterns

### GET

Old:

```csharp
await GetAsync<OrderDto>("orders/123");
```

New:

```csharp
await Request("orders")
    .AppendSegment(123)
    .GetAsync<OrderDto>();
```

### GET with query parameters

Old:

```csharp
await GetAsync<PagedResult<OrderDto>>("orders", new { page = 2, pageSize = 20 });
```

New:

```csharp
await Request("orders")
    .AddQueryParameter("page", 2)
    .AddQueryParameter("pageSize", 20)
    .GetAsync<PagedResult<OrderDto>>();
```

Or:

```csharp
await Request("orders")
    .WithQueryParameters(new { page = 2, pageSize = 20 })
    .GetAsync<PagedResult<OrderDto>>();
```

### POST / PUT / DELETE with body

Old:

```csharp
await PostAsync<OrderDto>("orders", command);
await PutAsync<OrderDto>("orders/123", command);
await DeleteAsync("orders/123", command);
```

New:

```csharp
await Request("orders")
    .WithBody(command)
    .PostAsync<OrderDto>();

await Request("orders")
    .AppendSegment(123)
    .WithBody(command)
    .PutAsync<OrderDto>();

await Request("orders")
    .AppendSegment(123)
    .WithBody(command)
    .DeleteAsync();
```

### Headers

Old:

Headers usually required overriding request generation or using Flurl-specific APIs.

New:

```csharp
await Request("orders")
    .WithHeader("X-Correlation-Id", correlationId)
    .WithHeaders(new { Region = "ca" })
    .GetAsync<OrderDto>();
```

### Path segments

New path composition is explicit and safe:

```csharp
await Request("customers")
    .AppendSegments(customerId, "orders", orderId)
    .GetAsync<OrderDto>();
```

## Behaviour changes

The fluent request pipeline behaves differently from earlier fluent releases in these cases:

- Path segments are escaped with `Uri.EscapeDataString`. One value is exactly one segment: `/`, `?` and `#` inside a value are sent as `%2F`, `%3F` and `%23`. Callers that passed `"a/b"` to get two segments must call `AppendSegments("a", "b")`.
- A query string written in the route (`Request("orders?status=open")`) is kept and merged with the builder parameters. A builder parameter replaces a route parameter of the same name (case-insensitive); a builder parameter set to `null` removes it.
- Segment values must no longer be escaped by the caller: `%` is now sent as `%25`, so a pre-escaped value is escaped twice.
- Leading and trailing `/` are trimmed from each segment before escaping, as the legacy services did (`AppendSegment("/details")` sends `/details`). A `/` inside a value is still sent as `%2F`.
- `AppendSegment` throws `ArgumentException` for a segment that contains a `.` or `..` part once split on `/` and `\` (after trimming `/`; `../admin` and `a/../b` are rejected, `a/b` is still sent as `a%2Fb`), because `System.Uri` would otherwise navigate the path. Values such as `...` or `a..b` are accepted.
- A segment appended to a route that already carries a query goes into the path: `Request("orders?status=open").AppendSegment(5)` sends `/orders/5?status=open`.
- When the response body cannot be read after a status was received (stall, timeout, connection cut), the call throws `ResponseBodyNotReceivedApiException` (a `NoResponseApiException` exposing `StatusCode`) and is never retried, so a non-idempotent request such as a POST is not sent twice.
- `RestResponseValidator.ThrowExceptionForStatusCode` (public), called with `answerReceived` true and a non-2xx unmapped code, now throws `UnexpectedStatusCodeApiException` instead of rethrowing the exception it received. The legacy services pass `Call.Succeeded`, so they keep reporting unmapped codes as `NoResponseApiException`.
- A status code without a dedicated exception (for example 409 or 422) now throws `UnexpectedStatusCodeApiException`, which derives from `ApiClientException` and exposes `StatusCode`. It was an internal exception type that callers could not catch.
- A request resent after an access-token refresh goes through the same status-code translation as the first attempt (a 404 now throws `NotFoundApiException`).
- `RequestTimeoutInSeconds` covers the whole attempt, including reading the response body (and the login and refresh calls). A stalled body now throws `ResponseBodyNotReceivedApiException` instead of waiting indefinitely. For the login call the same failure surfaces as a plain `NoResponseApiException` and is not retried; for the token refresh the failure is swallowed as before (existing behaviour).
- A route or API prefix is validated before the URI is built, for the API call and for the login and refresh calls. The route is checked when `Request(route)` is called, so the exception is thrown at that call, not from the returned `Task`. `ArgumentException` is thrown for an absolute URI (`https://host/x`, `mailto:...`; a colon in the first path part reads as a URI scheme, so pass such a value to `AppendSegment`, which sends it as `%3A`), for a value that still starts with `/` or `\` once its leading `/` and whitespace are trimmed (`\\host`, `/\host`, ` //host`, `/ /x`; a plain leading `//` is still trimmed as before), for a `#` in the route path (a `#` in the route query is kept as before) and for any `.` or `..` path part, including percent-encoded (`%2e`, `%2E%2e`), backslash-separated forms and parts hidden behind an encoded separator (`a%2F..%2Fb`, `a%5C..%5Cb`). The exception messages do not repeat the rejected value. The final URI must also keep the base URL's scheme, host and port and stay under its path. Values such as `...`, `a..b` or `v1.2` are accepted, and the query part of a route may contain `..`.
- `WithHeader` and `WithHeaders` throw `ArgumentException` when a header name contains CR, LF or NUL, or when a header value contains anything other than a tab or printable ASCII characters (0x20 to 0x7E). The message never contains the header value.
- `AppendSegment` and `AppendSegments` throw `ArgumentNullException` (parameter `segment`) for a `null` value, which used to be skipped silently, and `ArgumentException` for a value that is empty or whitespace-only once the leading and trailing `/` are trimmed (`""`, `"/"`, `"//"`, `"  "`). Nothing is sent. The messages do not repeat the value. `AppendSegments()` with an empty array throws `ArgumentException` (parameter `segments`) and with a `null` array `ArgumentNullException`. A value such as `0` or `a` is valid.
- The `Body` of an API exception is read from at most 64 KB (65,536 bytes) of the response, decoded with the response charset (UTF-8 when it is missing or unknown). Beyond that the body is truncated, and a multi-byte character cut at the limit ends with a replacement character. Successful (2xx) responses are not limited.
- A 429 answer now throws `TooManyRequestsApiException`, which derives from `UnexpectedStatusCodeApiException` (an existing `catch` keeps working) and exposes `RetryAfter` (`TimeSpan?`) read from the `Retry-After` header: the delay for a number of seconds, the remaining time (never negative) for an HTTP date, `null` when the header is absent. It applies to API calls and to the login, where a 429 used to throw `InternalErrorApiException`. It is never retried automatically. The legacy services are unchanged.
- A fluent service or token handler built without a client factory now creates its `HttpClient` over one shared `SocketsHttpHandler` (2 minute connection lifetime, cookies disabled), so connections are pooled across services; each call gets its own client with an infinite timeout like the DI registration, so headers set on it or its disposal affect nothing else. `RequestTimeoutInSeconds` still bounds each attempt.

## Secure clients

`FluentBaseSecureService<TConfiguration>` keeps the same high-level behavior as the legacy secure base:

- automatic login when no token is present
- automatic refresh when the access token is expired
- automatic re-login when the refresh token is expired or invalid

Existing authentication configuration still applies.

## DI migration

For migrated clients, the library ships two low-level helpers:

```csharp
services.AddClient<MyClient>();
services.AddSecureClient<MySecureClient>();
```

Both register a named `HttpClient` through `IHttpClientFactory` and resolve the client through `ActivatorUtilities`, injecting a `Func<HttpClient>` factory when the constructor asks for one. They support both fluent and legacy constructor shapes, so you can migrate incrementally.

Because `ActivatorUtilities` resolves the client's `TConfiguration` constructor argument from the container, the configuration must be registered as its **concrete type**:

```csharp
services.AddSingleton(new MyConfiguration { ApiBaseUrl = "https://api.example.ca" });
services.AddClient<MyClient>();
```

> `services.Configure<MyConfiguration>(...)` on its own is **not** enough: it registers `IOptions<MyConfiguration>`, not the bare `MyConfiguration` that the fluent constructor takes, so the client fails to resolve. Register the concrete type — either directly as shown above, or by materializing it inside your own registration extension (below).

### Recommended: ship a per-client registration extension

Rather than make every consumer call `AddClient` and wire up the interface and configuration by hand, give each client library its own `Add<Name>Client` extension. It encapsulates the `IHttpClientFactory` registration, maps the client interface to the same instance, and offers a configuration overload:

```csharp
public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddSurviCartoClient(
        this IServiceCollection services,
        ServiceLifetime lifetime = ServiceLifetime.Transient)
    {
        services.AddClient<SurviCartoClient>(lifetime);
        services.Add(new ServiceDescriptor(
            typeof(ISurviCartoClient),
            provider => provider.GetRequiredService<SurviCartoClient>(),
            lifetime));

        return services;
    }

    public static IServiceCollection AddSurviCartoClient(
        this IServiceCollection services,
        Action<SurviCartoClientConfiguration> configureSettings,
        ServiceLifetime lifetime = ServiceLifetime.Transient)
    {
        var configuration = new SurviCartoClientConfiguration();
        configureSettings(configuration);
        services.AddSingleton(configuration);

        return services.AddSurviCartoClient(lifetime);
    }
}
```

Consumers then register the client in one line:

```csharp
services.AddSurviCartoClient(settings =>
{
    settings.ApiBaseUrl = "https://survicarto.example.ca";
});
```

Notes:

- The configuration overload materializes and registers the concrete `SurviCartoClientConfiguration` (not `IOptions<...>`), which is what the client constructor resolves. If you prefer `Configure<T>` / `IOptions<T>`, add a bridging registration — `services.AddSingleton(sp => sp.GetRequiredService<IOptions<SurviCartoClientConfiguration>>().Value)` — so the bare type is still resolvable.
- The interface descriptor forwards to the concrete registration, so `ISurviCartoClient` and `SurviCartoClient` resolve the **same** instance and share the registered lifetime.
- Respect the lifetime rules of the underlying client: a secure client registered through `AddSecureClient` cannot be a singleton, because it keeps per-instance access-token state.
- Keep the extension in the client library itself, so the concrete client type and its configuration can remain `internal` to that assembly if you want to expose only the interface.

## Recommended migration order

1. Migrate regular clients first.
2. Migrate secure clients after verifying authentication flows.
3. Replace route strings that manually concatenate path pieces with `AppendSegment` or `AppendSegments`.
4. Replace optional query-object arguments with `AddQueryParameter` or `WithQueryParameters`.
5. Replace manual request payload plumbing with `WithBody`.

## Validation checklist

After migrating a client, verify:

- request URLs still match the previous route structure
- query strings are still emitted correctly
- required headers are present
- body payloads serialize as expected
- secure clients still log in and refresh tokens correctly
- DI registration still resolves the client successfully
