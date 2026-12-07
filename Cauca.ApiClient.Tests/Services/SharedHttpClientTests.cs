using System;
using System.Net.Http;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using Cauca.ApiClient.Services;
using Cauca.ApiClient.Tests.Mocks;
using FluentAssertions;
using NUnit.Framework;

namespace Cauca.ApiClient.Tests.Services;

[TestFixture]
public class SharedHttpClientTests
{
    private MockConfiguration configuration;

    [SetUp]
    public void SetupTest()
    {
        configuration = new MockConfiguration { ApiBaseUrl = "http://test/" };
    }

    private static object GetHandler(HttpClient client)
    {
        var field = typeof(HttpMessageInvoker).GetField("_handler", BindingFlags.Instance | BindingFlags.NonPublic);
        return field.GetValue(client);
    }

    [Test]
    public void Service_TwoServicesWithoutClientFactory_GetDifferentClientsOverTheSameHandler()
    {
        var first = new MockRepository(configuration).ResolveClient();
        var second = new MockRepository(configuration).ResolveClient();

        first.Should().NotBeSameAs(second);
        GetHandler(first).Should().BeSameAs(GetHandler(second)).And.BeSameAs(SharedHttpClient.Handler);
    }

    [Test]
    public void Service_ClientWithoutFactory_HasInfiniteTimeout()
    {
        new MockRepository(configuration).ResolveClient().Timeout.Should().Be(Timeout.InfiniteTimeSpan);
    }

    [Test]
    public async Task Service_ClientWithoutFactoryIsDisposed_NextClientStillWorks()
    {
        new MockRepository(configuration).ResolveClient().Dispose();
        var next = new MockRepository(configuration).ResolveClient();

        var action = () => next.GetAsync("http://127.0.0.1:1/");

        await action.Should().ThrowAsync<HttpRequestException>();
    }

    [Test]
    public void Service_HeaderAddedToOneClient_IsNotOnTheNextClient()
    {
        var repository = new MockRepository(configuration);
        repository.ResolveClient().DefaultRequestHeaders.Add("Authorization", "Bearer leaked");

        repository.ResolveClient().DefaultRequestHeaders.Contains("Authorization").Should().BeFalse();
    }

    [Test]
    public void CreateHandler_Always_DisablesCookiesAndRecyclesConnections()
    {
        using var handler = SharedHttpClient.CreateHandler();

        handler.UseCookies.Should().BeFalse();
        handler.PooledConnectionLifetime.Should().Be(TimeSpan.FromMinutes(2));
    }

    [Test]
    public void Handler_Always_UsesTheSharedHandlerSettings()
    {
        SharedHttpClient.Handler.UseCookies.Should().BeFalse();
        SharedHttpClient.Handler.PooledConnectionLifetime.Should().Be(TimeSpan.FromMinutes(2));
    }
}
