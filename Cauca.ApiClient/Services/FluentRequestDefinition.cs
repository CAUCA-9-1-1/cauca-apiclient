using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Cauca.ApiClient.Services;

internal sealed class FluentRequestDefinition
{
    public FluentRequestDefinition(string route)
    {
        RequestUriValidator.EnsureRelativePath(RequestUriBuilder.SplitRoute(route).Path, nameof(route));
        Route = route;
    }

    public string Route { get; }

    public IList<string> Segments { get; } = new List<string>();

    public IDictionary<string, object> QueryParameters { get; } = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);

    public IDictionary<string, string> Headers { get; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

    public object Body { get; private set; }

    public Action<MultipartFormDataBuilder> MultipartContentBuilder { get; private set; }

    public void AppendSegments(IEnumerable<object> segments)
    {
        ArgumentNullException.ThrowIfNull(segments);

        if (!segments.Any())
            throw new ArgumentException("At least one path segment is required.", nameof(segments));

        foreach (var segment in segments)
        {
            ArgumentNullException.ThrowIfNull(segment, "segment");

            Segments.Add(EscapeSegment(Convert.ToString(segment, CultureInfo.InvariantCulture)));
        }
    }

    private static string EscapeSegment(string value)
    {
        var trimmed = value?.Trim('/');
        if (trimmed is null)
            throw new ArgumentNullException("segment");

        if (string.IsNullOrWhiteSpace(trimmed))
            throw new ArgumentException("The path segment must not be empty.", "segment");

        RequestUriValidator.EnsureSegmentDoesNotNavigate(trimmed, "segment");

        return Uri.EscapeDataString(trimmed);
    }

    public void MergeQueryParameters(object queryParameters)
    {
        foreach (var (key, value) in RequestUriBuilder.EnumerateParameters(queryParameters))
        {
            if (string.IsNullOrWhiteSpace(key))
                continue;

            QueryParameters[key] = value;
        }
    }

    public void MergeHeaders(object headers)
    {
        foreach (var (key, value) in RequestUriBuilder.EnumerateParameters(headers))
        {
            EnsureHeaderNameIsValid(key);
            if (string.IsNullOrWhiteSpace(key) || value is null)
                continue;

            var headerValue = Convert.ToString(value, CultureInfo.InvariantCulture);
            EnsureHeaderValueIsValid(key, headerValue);
            Headers[key] = headerValue;
        }
    }

    private static void EnsureHeaderNameIsValid(string name)
    {
        if (ContainsLineBreakOrNull(name))
            throw new ArgumentException("A header name must not contain CR, LF or NUL characters.", "name");
    }

    private static void EnsureHeaderValueIsValid(string name, string value)
    {
        if (!IsPrintableHeaderValue(value))
            throw new ArgumentException($"The value of header '{name}' must contain only printable ASCII characters and tabs.", "value");
    }

    private static bool IsPrintableHeaderValue(string value)
    {
        return value is null || value.All(character => character is '\t' or (>= ' ' and <= '~'));
    }

    private static bool ContainsLineBreakOrNull(string text)
    {
        return text.AsSpan().IndexOfAny('\r', '\n', '\0') >= 0;
    }

    public void SetBody(object body)
    {
        Body = body;
        MultipartContentBuilder = null;
    }

    public void SetMultipart(Action<MultipartFormDataBuilder> configureMultipart)
    {
        MultipartContentBuilder = configureMultipart;
        Body = null;
    }

    public string BuildRoute()
    {
        var (path, query) = RequestUriBuilder.SplitRoute(Route);

        var parts = new List<string>();
        if (!string.IsNullOrWhiteSpace(path))
            parts.Add(path.Trim('/'));

        parts.AddRange(Segments);

        return string.Join("/", parts) + query;
    }
}
