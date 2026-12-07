using System;
using System.Net.Http;
using System.Threading;

namespace Cauca.ApiClient.Services;

internal static class SharedHttpClient
{
    public static HttpClient Instance { get; } = new(CreateHandler())
    {
        Timeout = Timeout.InfiniteTimeSpan
    };

    internal static SocketsHttpHandler CreateHandler()
    {
        return new SocketsHttpHandler
        {
            PooledConnectionLifetime = TimeSpan.FromMinutes(2),
            UseCookies = false
        };
    }
}
