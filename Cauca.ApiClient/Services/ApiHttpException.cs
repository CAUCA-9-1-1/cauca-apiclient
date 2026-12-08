using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Cauca.ApiClient.Services;

internal sealed class ApiHttpException : Exception
{
    internal const int MaxResponseBodyBytes = 64 * 1024;

    public ApiHttpException(string requestUri, HttpStatusCode? statusCode, bool answerReceived, string responseBody = null, Exception innerException = null)
        : base(CreateMessage(requestUri, statusCode, answerReceived), innerException)
    {
        RequestUri = requestUri;
        StatusCode = statusCode;
        AnswerReceived = answerReceived;
        ResponseBody = responseBody;
    }

    public string RequestUri { get; }

    public HttpStatusCode? StatusCode { get; }

    public bool AnswerReceived { get; }

    public string ResponseBody { get; }

    public bool IsResponseBodyNotReceived { get; init; }

    public IReadOnlyCollection<string> ResponseHeaders { get; init; } = Array.Empty<string>();

    public TimeSpan? RetryAfter { get; init; }

    public static async Task<ApiHttpException> CreateAsync(HttpRequestMessage request, HttpResponseMessage response, CancellationToken cancellationToken, Exception innerException = null)
    {
        return new ApiHttpException(
            request.RequestUri?.ToString(),
            response?.StatusCode,
            response is not null,
            await ReadResponseBodyAsync(response, cancellationToken),
            innerException)
        {
            ResponseHeaders = GetHeaders(response),
            RetryAfter = GetRetryAfter(response)
        };
    }

    public static ApiHttpException NoResponse(HttpRequestMessage request, Exception innerException)
    {
        return new ApiHttpException(request.RequestUri?.ToString(), null, false, null, innerException);
    }

    public static ApiHttpException ResponseBodyNotReceived(HttpRequestMessage request, HttpStatusCode statusCode, Exception innerException)
    {
        return new ApiHttpException(request.RequestUri?.ToString(), statusCode, false, null, innerException)
        {
            IsResponseBodyNotReceived = true
        };
    }

    private static async Task<string> ReadResponseBodyAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        if (response?.Content is null)
            return null;

        try
        {
            await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
            var buffer = new byte[(int)Math.Min(response.Content.Headers.ContentLength ?? MaxResponseBodyBytes, MaxResponseBodyBytes)];
            var length = 0;
            while (length < buffer.Length)
            {
                var read = await stream.ReadAsync(buffer.AsMemory(length), cancellationToken);
                if (read == 0)
                    break;

                length += read;
            }

            return DecodeBody(buffer, length, response.Content.Headers.ContentType?.CharSet);
        }
        catch
        {
            return null;
        }
    }

    private static string DecodeBody(byte[] buffer, int length, string charSet)
    {
        var encoding = ResolveEncoding(charSet);
        var preambleLength = buffer.AsSpan(0, length).StartsWith(encoding.Preamble) ? encoding.Preamble.Length : 0;

        return encoding.GetString(buffer, preambleLength, length - preambleLength);
    }

    private static Encoding ResolveEncoding(string charSet)
    {
        if (string.IsNullOrWhiteSpace(charSet))
            return Encoding.UTF8;

        try
        {
            return Encoding.GetEncoding(charSet.Trim('"'));
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException)
        {
            return Encoding.UTF8;
        }
    }

    private static TimeSpan? GetRetryAfter(HttpResponseMessage response)
    {
        var retryAfter = response?.Headers.RetryAfter;
        if (retryAfter?.Delta is { } delta)
            return delta;

        if (retryAfter?.Date is { } date)
        {
            var remaining = date - DateTimeOffset.UtcNow;
            return remaining > TimeSpan.Zero ? remaining : TimeSpan.Zero;
        }

        return null;
    }

    private static string CreateMessage(string requestUri, HttpStatusCode? statusCode, bool answerReceived)
    {
        if (!answerReceived)
            return $"Request to '{requestUri}' did not receive a response.";

        return $"Request to '{requestUri}' failed with status code {(int?)statusCode ?? 0}.";
    }

    private static IReadOnlyCollection<string> GetHeaders(HttpResponseMessage response)
    {
        if (response is null)
            return Array.Empty<string>();

        return response.Headers.Select(header => header.Key)
            .Concat(response.Content?.Headers.Select(header => header.Key) ?? [])
            .ToArray();
    }
}