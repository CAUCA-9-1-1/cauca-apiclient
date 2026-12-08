using System;
using System.Threading.Tasks;
using Cauca.ApiClient.Services;
using Cauca.ApiClient.Tests.Helpers;
using Cauca.ApiClient.Tests.Mocks;
using FluentAssertions;
using NUnit.Framework;

namespace Cauca.ApiClient.Tests.Services;

[TestFixture]
public class FluentRequestValidationTests
{
    private const string HeaderValueSecret = "secret-token-value";

    private MockConfiguration configuration;
    private TestHttpMessageHandler handler;

    [SetUp]
    public void SetupTest()
    {
        configuration = new MockConfiguration { ApiBaseUrl = "http://test/api" };
        handler = new TestHttpMessageHandler();
    }

    private MockRepository CreateRepository(string apiPrefix = null)
    {
        return new MockRepository(configuration, handler.CreateClientFactory(), apiPrefix);
    }

    [TestCase("https://evil.test/x")]
    [TestCase("http://evil.test/x")]
    [TestCase("\\\\evil.test\\x")]
    [TestCase("orders/..")]
    [TestCase("orders/%2e%2e/admin")]
    [TestCase("orders/%2E%2e/admin")]
    [TestCase("a\\..\\b")]
    [TestCase("./orders")]
    [TestCase("..#")]
    [TestCase("..#/admin")]
    [TestCase("a%2f..%2fb")]
    [TestCase("x/%2e%2e%2fy")]
    [TestCase("a%5c..%5cb")]
    [TestCase(" //evil.test/x")]
    [TestCase("\t//evil.test/x")]
    [TestCase("/https://evil.test/x")]
    public async Task Request_RouteIsNotAllowed_ThrowsArgumentExceptionAndSendsNothing(string route)
    {
        var action = () => CreateRepository().GetStringAsync(route);

        await action.Should().ThrowAsync<ArgumentException>();
        handler.Requests.Should().BeEmpty();
    }

    [Test]
    public async Task Request_RouteHasTrailingWhitespaceAndNavigatesPrefix_ThrowsArgumentExceptionAndSendsNothing()
    {
        var action = () => CreateRepository("v1").GetStringAsync(".. ");

        await action.Should().ThrowAsync<ArgumentException>();
        handler.Requests.Should().BeEmpty();
    }

    [TestCase("//orders", "/api/orders")]
    [TestCase("//evil.test/x", "/api/evil.test/x")]
    public async Task Request_RouteStartsWithTwoSlashes_TrimsThemAndStaysUnderBase(string route, string expectedPath)
    {
        await CreateRepository().GetStringAsync(route);

        var uri = handler.Requests.Should().ContainSingle().Which.Uri;
        uri.Host.Should().Be("test");
        uri.AbsolutePath.Should().Be(expectedPath);
    }

    [TestCase("https://evil.test/x")]
    [TestCase("/https://evil.test/x")]
    [TestCase("//https://evil.test/x")]
    [TestCase("//\\\\evil.test\\x")]
    [TestCase(" //evil.test/x")]
    [TestCase("\t//evil.test/x")]
    [TestCase("/ /evil.test/x")]
    [TestCase("/ .")]
    [TestCase(". /")]
    [TestCase("/ %2e")]
    public async Task SecureRequest_RouteIsNotAllowedAndLoggedOut_ThrowsBeforeAnyRequestIsSent(string route)
    {
        var repository = new MockSecureRepository(configuration, handler.CreateClientFactory());

        var action = () => repository.GetStringAsync(route);

        await action.Should().ThrowAsync<ArgumentException>();
        handler.Requests.Should().BeEmpty();
    }

    [TestCase("...")]
    [TestCase("a..b")]
    [TestCase("v1.2")]
    public async Task Request_RouteHasDotsButIsNotNavigation_IsSent(string route)
    {
        await CreateRepository().GetStringAsync(route);

        handler.Requests.Should().ContainSingle().Which.Uri.AbsolutePath.Should().Be($"/api/{route}");
    }

    [Test]
    public async Task Request_RouteQueryContainsDoubleDots_IsSent()
    {
        await CreateRepository().GetStringAsync("orders?path=../x");

        var uri = handler.Requests.Should().ContainSingle().Which.Uri;
        uri.AbsolutePath.Should().Be("/api/orders");
        uri.Query.Should().Be("?path=../x");
    }

    [Test]
    public async Task Request_RouteIsEmpty_SendsToPrefixRoot()
    {
        await CreateRepository("v1").GetStringAsync(string.Empty);

        handler.Requests.Should().ContainSingle().Which.Uri.AbsolutePath.Should().Be("/api/v1/");
    }

    [TestCase("..")]
    [TestCase("v1/../../admin")]
    [TestCase("%2e%2e")]
    [TestCase("https://evil.test")]
    [TestCase("\\\\evil.test")]
    [TestCase(" //evil.test")]
    [TestCase("\t//evil.test/api")]
    [TestCase(" //test/other")]
    public async Task Request_ApiPrefixIsNotAllowed_ThrowsArgumentExceptionAndSendsNothing(string apiPrefix)
    {
        var action = () => CreateRepository(apiPrefix).GetStringAsync("orders");

        await action.Should().ThrowAsync<ArgumentException>();
        handler.Requests.Should().BeEmpty();
    }

    [TestCase("..")]
    [TestCase("https://evil.test/x")]
    public void BuildAuthenticationUri_RouteIsNotAllowed_ThrowsArgumentException(string route)
    {
        configuration.ApiBaseUrlForAuthentication = "http://auth.test/";

        var action = () => RequestUriBuilder.BuildAuthenticationUri(configuration, null, route);

        action.Should().Throw<ArgumentException>();
    }

    [Test]
    public void BuildAuthenticationUri_ApiPrefixNavigatesThePath_ThrowsArgumentException()
    {
        configuration.ApiBaseUrlForAuthentication = "http://auth.test/";

        var action = () => RequestUriBuilder.BuildAuthenticationUri(configuration, "../x", "Authentication/Login");

        action.Should().Throw<ArgumentException>();
    }

    [TestCase("..")]
    [TestCase(" //evil.test")]
    [TestCase("\t//evil.test/api")]
    [TestCase(" //test/other")]
    public async Task Login_ApiPrefixIsNotAllowed_ThrowsArgumentExceptionAndSendsNothing(string apiPrefix)
    {
        var tokenHandler = new FluentRefreshTokenHandler(configuration, new AccessInformation(), new InstantRetryBuilder().BuildRetryPolicy(0), handler.CreateClientFactory(), apiPrefix);

        var action = () => tokenHandler.Login();

        await action.Should().ThrowAsync<ArgumentException>();
        handler.Requests.Should().BeEmpty();
    }

    [TestCase("X-Test\r\nInjected", "value")]
    [TestCase("X-Test\n", "value")]
    [TestCase("X\0Test", "value")]
    [TestCase("\r\n", "value")]
    [TestCase("\n", null)]
    public async Task WithHeader_NameContainsForbiddenCharacter_ThrowsArgumentException(string name, string value)
    {
        var action = () => CreateRepository().GetStringWithHeaderAsync("orders", name, value);

        await action.Should().ThrowAsync<ArgumentException>();
        handler.Requests.Should().BeEmpty();
    }

    [TestCase("\r")]
    [TestCase("\n")]
    [TestCase("\0")]
    [TestCase("first\r\nX-Injected: yes")]
    [TestCase("\u00e9")]
    [TestCase("\u2028")]
    [TestCase("\u001b")]
    [TestCase("\u007f")]
    public async Task WithHeader_ValueContainsForbiddenCharacter_ThrowsArgumentExceptionWithoutValueInMessage(string suffix)
    {
        var value = HeaderValueSecret + suffix;

        var action = () => CreateRepository().GetStringWithHeaderAsync("orders", "X-Test", value);

        var thrown = (await action.Should().ThrowAsync<ArgumentException>()).Which;
        thrown.Message.Should().Contain("X-Test").And.NotContain(HeaderValueSecret);
        handler.Requests.Should().BeEmpty();
    }

    [Test]
    public async Task WithHeaders_ValueConvertsToNull_SendsRequest()
    {
        var action = () => CreateRepository().GetStringWithHeadersAsync("orders", new { Empty = new NullStringValue() });

        await action.Should().NotThrowAsync();
        handler.Requests.Should().ContainSingle();
    }

    private sealed class NullStringValue
    {
        public override string ToString() => null;
    }

    [TestCase("..#")]
    [TestCase("..#/admin")]
    public async Task Request_PrefixIsSetAndRouteNavigatesWithFragment_ThrowsArgumentExceptionAndSendsNothing(string route)
    {
        configuration.ApiBaseUrl = "https://api.example/gw/";

        var action = () => CreateRepository("svc/v1").GetStringAsync(route);

        await action.Should().ThrowAsync<ArgumentException>();
        handler.Requests.Should().BeEmpty();
    }

    [Test]
    public void BuildUri_PrefixIsSetAndRequestLeavesPrefix_ThrowsArgumentException()
    {
        var action = () => RequestUriBuilder.BuildUri("https://api.example/gw/", "svc/v1", "orders/..%2F..");

        action.Should().Throw<ArgumentException>();
    }

    [Test]
    public void BuildAuthenticationUri_PrefixIsSet_KeepsUriUnderPrefix()
    {
        configuration.ApiBaseUrlForAuthentication = "https://api.example/gw/";

        var uri = RequestUriBuilder.BuildAuthenticationUri(configuration, "svc/v1", "Authentication/Login");

        uri.AbsolutePath.Should().Be("/gw/svc/v1/Authentication/Login");
    }

    [TestCase("\u00e9")]
    [TestCase("\u2028")]
    [TestCase("\u001b")]
    public async Task WithHeaders_ValueIsNotPrintableAscii_ThrowsArgumentExceptionWithoutValueInMessage(string forbidden)
    {
        var action = () => CreateRepository().GetStringWithHeadersAsync("orders", new { Another = HeaderValueSecret + forbidden });

        var thrown = (await action.Should().ThrowAsync<ArgumentException>()).Which;
        thrown.Message.Should().NotContain(HeaderValueSecret).And.NotContain(forbidden);
    }

    [Test]
    public async Task Request_RouteIsRejected_MessageDoesNotContainRouteValue()
    {
        var action = () => CreateRepository().GetStringAsync("https://evil.example/secret-route");

        var thrown = (await action.Should().ThrowAsync<ArgumentException>()).Which;
        thrown.Message.Should().NotContain("secret-route");
    }

    [Test]
    public async Task WithHeader_ValueContainsTab_IsSentOnTheWire()
    {
        await CreateRepository().GetStringWithHeaderAsync("orders", "X-Test", "a\tb");

        handler.Requests.Should().ContainSingle().Which.HasHeader("X-Test").Should().BeTrue();
    }

    [Test]
    public async Task WithHeader_NameAndValueContainForbiddenCharacters_MessageContainsNeitherOfThem()
    {
        var name = "Bad\nName";
        var value = HeaderValueSecret + "\r";

        var action = () => CreateRepository().GetStringWithHeaderAsync("orders", name, value);

        var thrown = (await action.Should().ThrowAsync<ArgumentException>()).Which;
        thrown.Message.Should().NotContain("Bad").And.NotContain(HeaderValueSecret);
    }

    [Test]
    public async Task WithHeaders_ValueContainsForbiddenCharacter_ThrowsArgumentExceptionWithoutValueInMessage()
    {
        var action = () => CreateRepository().GetStringWithHeadersAsync("orders", new { Another = HeaderValueSecret + "\n" });

        var thrown = (await action.Should().ThrowAsync<ArgumentException>()).Which;
        thrown.Message.Should().Contain("Another").And.NotContain(HeaderValueSecret);
    }

    [Test]
    public async Task WithHeader_ValueIsNormal_IsSentOnTheWire()
    {
        await CreateRepository().GetStringWithHeaderAsync("orders", "X-Test", "value with spaces; and=symbols");

        handler.Requests.Should().ContainSingle().Which.HasHeader("X-Test", "value with spaces; and=symbols").Should().BeTrue();
    }
}
