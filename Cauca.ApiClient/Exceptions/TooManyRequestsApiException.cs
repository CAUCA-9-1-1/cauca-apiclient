using System;
using System.Net;

namespace Cauca.ApiClient.Exceptions;

public class TooManyRequestsApiException(string url, TimeSpan? retryAfter, Exception innerException = null, string body = null)
    : UnexpectedStatusCodeApiException(url, HttpStatusCode.TooManyRequests, innerException, body)
{
    public TimeSpan? RetryAfter { get; } = retryAfter;
}
