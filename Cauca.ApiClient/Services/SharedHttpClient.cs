using System;
using System.Net.Http;
using System.Threading;

namespace Cauca.ApiClient.Services;

internal static class SharedHttpClient
{
    public static HttpClient Instance { get; } = new(new SocketsHttpHandler { PooledConnectionLifetime = TimeSpan.FromMinutes(2) })
    {
        Timeout = Timeout.InfiniteTimeSpan
    };
}
