using System;
using System.Threading;
using Cauca.ApiClient.Services;
using Cauca.ApiClient.Tests.Mocks;
using FluentAssertions;
using NUnit.Framework;

namespace Cauca.ApiClient.Tests.Services;

[TestFixture]
public class SharedHttpClientTests
{
    [Test]
    public void Service_TwoServicesWithoutClientFactory_ShareTheSameHttpClient()
    {
        var configuration = new MockConfiguration { ApiBaseUrl = "http://test/" };
        var first = new MockRepository(configuration);
        var second = new MockRepository(configuration);

        first.ResolveClient().Should().BeSameAs(second.ResolveClient());
    }

    [Test]
    public void CreateHandler_Always_DisablesCookiesAndRecyclesConnections()
    {
        using var handler = SharedHttpClient.CreateHandler();

        handler.UseCookies.Should().BeFalse();
        handler.PooledConnectionLifetime.Should().Be(TimeSpan.FromMinutes(2));
    }

    [Test]
    public void Service_NoClientFactory_UsesTheSharedInstanceWithInfiniteTimeout()
    {
        var client = new MockRepository(new MockConfiguration { ApiBaseUrl = "http://test/" }).ResolveClient();

        client.Should().BeSameAs(SharedHttpClient.Instance);
        client.Timeout.Should().Be(Timeout.InfiniteTimeSpan);
    }
}
