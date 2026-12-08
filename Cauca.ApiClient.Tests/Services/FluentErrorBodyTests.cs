using System.Net;
using System.Threading.Tasks;
using Cauca.ApiClient.Exceptions;
using Cauca.ApiClient.Services;
using Cauca.ApiClient.Tests.Helpers;
using Cauca.ApiClient.Tests.Mocks;
using FluentAssertions;
using NUnit.Framework;

namespace Cauca.ApiClient.Tests.Services;

[TestFixture]
public class FluentErrorBodyTests
{
    private const int BodyLimit = ApiHttpException.MaxResponseBodyBytes;

    private TestHttpMessageHandler handler;
    private MockRepository repo;

    [SetUp]
    public void SetupTest()
    {
        handler = new TestHttpMessageHandler();
        repo = new MockRepository(new MockConfiguration { ApiBaseUrl = "http://test/" }, handler.CreateClientFactory());
    }

    [Test]
    public async Task Request_ErrorBodyIsLargerThanLimit_BodyIsTruncatedToLimit()
    {
        handler.EnqueueResponse(HttpStatusCode.BadRequest, new string('a', BodyLimit + 5000));

        var action = () => repo.GetStringAsync("orders");

        var thrown = (await action.Should().ThrowAsync<BadParameterApiException>()).Which;
        thrown.Body.Should().Be(new string('a', BodyLimit));
    }

    [Test]
    public async Task Request_ErrorBodyIsSmall_BodyIsUnchanged()
    {
        handler.EnqueueResponse(HttpStatusCode.BadRequest, "small error");

        var action = () => repo.GetStringAsync("orders");

        (await action.Should().ThrowAsync<BadParameterApiException>()).Which.Body.Should().Be("small error");
    }

    [Test]
    public async Task Request_ErrorBodyHasExactlyLimitBytes_BodyIsComplete()
    {
        handler.EnqueueResponse(HttpStatusCode.BadRequest, new string('a', BodyLimit));

        var action = () => repo.GetStringAsync("orders");

        (await action.Should().ThrowAsync<BadParameterApiException>()).Which.Body.Should().HaveLength(BodyLimit);
    }

    [Test]
    public async Task Request_LimitCutsInsideMultiByteCharacter_BodyEndsWithReplacementCharacter()
    {
        handler.EnqueueResponse(HttpStatusCode.BadRequest, "a" + new string('é', BodyLimit));

        var action = () => repo.GetStringAsync("orders");

        var body = (await action.Should().ThrowAsync<BadParameterApiException>()).Which.Body;
        body.Should().StartWith("aé").And.EndWith("é�");
        body.Should().HaveLength(1 + (BodyLimit - 1) / 2 + 1);
    }

    [Test]
    public async Task Request_ErrorBodyDeclaresCharset_BodyIsDecodedWithThatCharset()
    {
        handler.EnqueueResponse(HttpStatusCode.BadRequest, "é", "text/plain; charset=iso-8859-1");

        var action = () => repo.GetStringAsync("orders");

        (await action.Should().ThrowAsync<BadParameterApiException>()).Which.Body.Should().Be("Ã©");
    }

    [Test]
    public async Task Request_ErrorBodyDeclaresUnsupportedCharset_BodyIsDecodedAsUtf8()
    {
        handler.EnqueueResponse(HttpStatusCode.BadRequest, "é", "text/plain; charset=utf-7");

        var action = () => repo.GetStringAsync("orders");

        (await action.Should().ThrowAsync<BadParameterApiException>()).Which.Body.Should().Be("é");
    }

    [Test]
    public async Task Request_ErrorBodyStartsWithUtf8Bom_BodyDoesNotContainTheBom()
    {
        handler.EnqueueResponse(HttpStatusCode.BadRequest, "﻿hello");

        var action = () => repo.GetStringAsync("orders");

        (await action.Should().ThrowAsync<BadParameterApiException>()).Which.Body.Should().Be("hello");
    }

    [Test]
    public async Task Request_ErrorBodyBreaksWhileReading_BodyIsNull()
    {
        handler.EnqueueBrokenBodyResponse(HttpStatusCode.BadRequest);

        var action = () => repo.GetStringAsync("orders");

        (await action.Should().ThrowAsync<BadParameterApiException>()).Which.Body.Should().BeNull();
    }

    [Test]
    public async Task Request_ErrorBodyDeclaresUnknownCharset_BodyIsDecodedAsUtf8()
    {
        handler.EnqueueResponse(HttpStatusCode.BadRequest, "é", "text/plain; charset=unknown-charset");

        var action = () => repo.GetStringAsync("orders");

        (await action.Should().ThrowAsync<BadParameterApiException>()).Which.Body.Should().Be("é");
    }
}
