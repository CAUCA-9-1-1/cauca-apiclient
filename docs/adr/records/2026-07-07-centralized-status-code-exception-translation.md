# Centralized Status-Code To Typed-Exception Translation

* Status: accepted
* Date: 2026-07-07
* Deciders: Cauca.ApiClient maintainers
* Technical Story: Repository architecture baseline

## Context and Problem Statement

When a request fails, consumers need meaningful, catchable error types rather than raw `HttpResponseMessage` inspection scattered across call sites. Both the fluent and legacy stacks must produce the same error semantics, and the failure detail (request URI, status code, response body) must be preserved for diagnostics and for the secure-auth flows that key off specific status codes.

## Decision Drivers

* Consumers should catch typed exceptions that express the failure (forbidden, not found, bad parameter, …).
* Consistent error semantics across every verb and across both the fluent and legacy stacks.
* Preserve request URI, status code, and response body through the failure.

## Considered Options

* **Option A**: A single `RestResponseValidator` that translates status codes into typed exceptions at the execution boundary, fed by an `ApiHttpException` that carries the transport failure.
* **Option B**: Let each call site inspect the `HttpResponseMessage`/status code and decide how to fail.

## Decision Outcome

Chosen option: **Option A**, because one translation point produces uniform typed exceptions for all callers, keeps the mapping in a single place to evolve, and preserves the failure detail that both consumers and the secure-auth retry logic depend on.

### Consequences

* Good: Uniform typed exceptions (`BadParameterApiException`, `UnauthorizedApiException`, `ForbiddenApiException`, `NotFoundApiException`, `InternalErrorApiException`, `UnexpectedResultException`, …) regardless of verb or stack.
* Good: A single mapping to evolve as API error contracts change.
* Bad: Control flow is exception-based.
* Bad: The mapping must be kept in sync with the server-side error contracts it translates.

## Maintenance Invariants
<!-- Behaviors to preserve; this decision is implemented -->
- Keep `RestResponseValidator.ThrowExceptionForStatusCode` as the single translation point for both the fluent and legacy stacks.
- `ApiHttpException` carries `RequestUri`, `StatusCode`, and `ResponseBody` from the transport failure into translation.
- Each handled status code maps to its dedicated typed exception; unmapped failures surface as an unexpected-result exception.
- Auth-expiry signals drive the secure refresh/re-login flows; keep them consistent with [Reactive Token Lifecycle For Secure Services](2026-07-07-reactive-secure-service-token-lifecycle.md) and [Self-Authenticating External-System Delegating Handler With Single-Flight Re-Auth](2026-07-07-external-system-self-auth-handler.md).

## Amendment 2026-11-26: UnexpectedStatusCodeApiException

* Status: accepted
* Date: 2026-11-26
* Deciders: Cauca.ApiClient maintainers
* Technical Story: https://github.com/CAUCA-9-1-1/cauca-apiclient/issues/12

### Context

A status code with a received answer but no dedicated exception (for example 409 or 422) used to rethrow the internal `ApiHttpException`, which consumers cannot catch by type.

### Decision

Add `UnexpectedStatusCodeApiException : ApiClientException`, exposing `StatusCode`, to the typed exceptions. `RestResponseValidator.ThrowExceptionForStatusCode` throws it when an answer was received and the code is not 2xx and not otherwise mapped. The legacy stack still reports unmapped codes as `NoResponseApiException`, because it passes `Call.Succeeded` as `answerReceived`.

### Consequences

* Good: Every non-success status surfaces as a catchable `ApiClientException` subtype on the fluent stack.
* Bad: Callers that inspected the message of the former internal exception for unmapped codes see a different type and message.

## Amendment 2026-11-26: ResponseBodyNotReceivedApiException

* Status: accepted
* Date: 2026-11-26
* Deciders: Cauca.ApiClient maintainers
* Technical Story: https://github.com/CAUCA-9-1-1/cauca-apiclient/issues/12

### Context

The request timeout now covers reading the response body. A body that cannot be read after a status was received must be distinguishable from a request that got no answer, because the server may already have processed the request.

### Decision

Add `ResponseBodyNotReceivedApiException : NoResponseApiException`, exposing `StatusCode`. `ApiHttpException` flags the case, and an internal `RestResponseValidator.ThrowExceptionForApiHttpException` throws the new exception for it and delegates to `ThrowExceptionForStatusCode` otherwise, so the validator stays the single translation point.

### Consequences

* Good: Callers can catch `NoResponseApiException` for both cases, or the subtype to know a status was received.
* Bad: `NoResponseApiException` gained a protected constructor taking a message (additive).

## Amendment 2026-12-07: TooManyRequestsApiException

* Status: accepted
* Date: 2026-12-07
* Deciders: Cauca.ApiClient maintainers
* Technical Story: https://github.com/CAUCA-9-1-1/cauca-apiclient/issues/15

### Context

A 429 answer surfaced as a generic `UnexpectedStatusCodeApiException` without the delay the server asks for, and as `InternalErrorApiException` at login.

### Decision

Add `TooManyRequestsApiException : UnexpectedStatusCodeApiException`, exposing `RetryAfter` (`TimeSpan?`, from the `Retry-After` seconds or HTTP date, never negative). The internal `RestResponseValidator.ThrowExceptionForApiHttpException` throws it for a 429 with an answer; the public `ThrowExceptionForStatusCode` is unchanged, so the legacy stack is unchanged. The fluent login (`FluentRefreshTokenHandler.GetInitialAccessToken`) is a second mapping point and throws it too. A 429 is not retried.

### Consequences

* Good: An existing `catch (UnexpectedStatusCodeApiException)` still matches.
* Bad: Two behaviour changes under [Backward Compatibility Is The Default For The Public API And Target Frameworks](2026-07-14-public-api-compatibility-policy.md), accepted by the maintainer because no public signature changes: a 429 at login no longer throws `InternalErrorApiException`, and null or empty path segments, and an empty segment collection, now throw instead of being skipped.
