using System;
using System.Linq;
using System.Text.RegularExpressions;

namespace Cauca.ApiClient.Services;

internal static partial class RequestUriValidator
{
    private static readonly char[] PathSeparators = ['/', '\\'];

    public static void EnsureRelativePath(string value, string parameterName)
    {
        if (string.IsNullOrWhiteSpace(value))
            return;

        var trimmed = value.Trim();
        if (HasUriScheme().IsMatch(trimmed.TrimStart('/')))
            throw new ArgumentException("The value must be a relative path, not an absolute URI.", parameterName);

        if (StartsWithBackslashNetworkPath(trimmed))
            throw new ArgumentException("The value must be a relative path, not a network path.", parameterName);

        if (trimmed.Contains('#'))
            throw new ArgumentException("The value must not contain a fragment marker.", parameterName);

        foreach (var part in trimmed.Split(PathSeparators))
        {
            if (HasNavigationPart(Uri.UnescapeDataString(part)))
                throw new ArgumentException("The value is not allowed because it navigates the path.", parameterName);
        }
    }

    public static void EnsureSegmentDoesNotNavigate(string value, string parameterName)
    {
        if (HasNavigationPart(value))
            throw new ArgumentException("The path segment is not allowed because it navigates the path.", parameterName);
    }

    private static bool HasNavigationPart(string value)
    {
        return value.Split(PathSeparators).Any(part => part is "." or "..");
    }

    public static void EnsureUnderBaseUrl(Uri baseUri, Uri requestUri)
    {
        var isSameOrigin = string.Equals(baseUri.Scheme, requestUri.Scheme, StringComparison.OrdinalIgnoreCase)
            && string.Equals(baseUri.Host, requestUri.Host, StringComparison.OrdinalIgnoreCase)
            && baseUri.Port == requestUri.Port;
        if (!isSameOrigin)
            throw new ArgumentException("The request URI must keep the scheme, host and port of the configured base URL.");

        var basePath = baseUri.AbsolutePath.EndsWith('/') ? baseUri.AbsolutePath : baseUri.AbsolutePath + "/";
        var requestPath = requestUri.AbsolutePath;
        var isUnderBasePath = requestPath.StartsWith(basePath, StringComparison.Ordinal)
            || requestPath + "/" == basePath;
        if (!isUnderBasePath)
            throw new ArgumentException("The request URI must stay under the path of the configured base URL.");
    }

    private static bool StartsWithBackslashNetworkPath(string value)
    {
        return value.Length >= 2
            && Array.IndexOf(PathSeparators, value[0]) >= 0
            && Array.IndexOf(PathSeparators, value[1]) >= 0
            && (value[0] == '\\' || value[1] == '\\');
    }

    [GeneratedRegex(@"^[A-Za-z][A-Za-z0-9+.\-]*:")]
    private static partial Regex HasUriScheme();
}
