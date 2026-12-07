using System;
using System.Text.RegularExpressions;

namespace Cauca.ApiClient.Services;

internal static partial class RequestUriValidator
{
    private static readonly char[] PathSeparators = ['/', '\\'];

    public static void EnsureRelativePath(string value, string parameterName)
    {
        if (string.IsNullOrWhiteSpace(value))
            return;

        var trimmed = value.TrimStart();
        if (HasUriScheme().IsMatch(trimmed))
            throw new ArgumentException($"The value '{value}' must be a relative path, not an absolute URI.", parameterName);

        if (trimmed.Length >= 2 && IsSeparator(trimmed[0]) && IsSeparator(trimmed[1]))
            throw new ArgumentException($"The value '{value}' must be a relative path, not a network path.", parameterName);

        foreach (var part in trimmed.Split(PathSeparators))
        {
            var unescaped = Uri.UnescapeDataString(part);
            if (unescaped is "." or "..")
                throw new ArgumentException($"The value '{value}' is not allowed because it navigates the path.", parameterName);
        }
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

    private static bool IsSeparator(char character)
    {
        return character is '/' or '\\';
    }

    [GeneratedRegex(@"^[A-Za-z][A-Za-z0-9+.\-]*:")]
    private static partial Regex HasUriScheme();
}
