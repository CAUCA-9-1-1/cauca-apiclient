using System;
using System.Net.Http;
using System.Threading;

namespace Cauca.ApiClient.Services;

internal static class SharedHttpClient
{
    internal static SocketsHttpHandler Handler { get; } = CreateHandler();

    public static HttpClient Create()
    {
        return new HttpClient(Handler, disposeHandler: false)
        {
            Timeout = Timeout.InfiniteTimeSpan
        };
    }

    internal static SocketsHttpHandler CreateHandler()
    {
        return new SocketsHttpHandler
        {
            PooledConnectionLifetime = TimeSpan.FromMinutes(2),
            UseCookies = false
        };
    }
}
