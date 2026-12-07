using System;
using System.Net;
using System.Threading.Tasks;
using Cauca.ApiClient.Exceptions;
using Cauca.ApiClient.Extensions;
using Cauca.ApiClient.Services;
using Cauca.ApiClient.Tests.Helpers;
using Cauca.ApiClient.Tests.Mocks;
using FluentAssertions;
using NUnit.Framework;

namespace Cauca.ApiClient.Tests.Services;

[TestFixture]
public class FluentTooManyRequestsTests
{
    private MockConfiguration configuration;
    private TestHttpMessageHandler handler;

    [SetUp]
    public void SetupTest()
    {
        configuration = new MockConfiguration
        {
            ApiBaseUrl = "http://test/",
            UserId = "user",
            Password = "password"
        };
        handler = new TestHttpMessageHandler();
    }

    private MockRepository CreateRepository()
    {
        return new MockRepository(configuration, handler.CreateClientFactory());
    }

    [Test]
    public async Task Request_AnsweredWithRetryAfterSeconds_ExposesDelta()
    {
        handler.EnqueueResponse(HttpStatusCode.TooManyRequests, "slow down", "text/plain", ("Retry-After", "5"));

        var action = () => CreateRepository().GetStringAsync("orders");

        var thrown = (await action.Should().ThrowAsync<TooManyRequestsApiException>()).Which;
        thrown.RetryAfter.Should().Be(TimeSpan.FromSeconds(5));
        thrown.StatusCode.Should().Be(HttpStatusCode.TooManyRequests);
        thrown.Body.Should().Be("slow down");
    }

    [Test]
    public async Task Request_AnsweredWithFutureRetryAfterDate_ExposesPositiveDelay()
    {
        var date = DateTimeOffset.UtcNow.AddMinutes(10).ToString("R");
        handler.EnqueueResponse(HttpStatusCode.TooManyRequests, null, "text/plain", ("Retry-After", date));

        var action = () => CreateRepository().GetStringAsync("orders");

        var thrown = (await action.Should().ThrowAsync<TooManyRequestsApiException>()).Which;
        thrown.RetryAfter.Should().BeGreaterThan(TimeSpan.Zero).And.BeLessThanOrEqualTo(TimeSpan.FromMinutes(10));
    }

    [Test]
    public async Task Request_AnsweredWithPastRetryAfterDate_ExposesZero()
    {
        var date = DateTimeOffset.UtcNow.AddMinutes(-10).ToString("R");
        handler.EnqueueResponse(HttpStatusCode.TooManyRequests, null, "text/plain", ("Retry-After", date));

        var action = () => CreateRepository().GetStringAsync("orders");

        (await action.Should().ThrowAsync<TooManyRequestsApiException>()).Which.RetryAfter.Should().Be(TimeSpan.Zero);
    }

    [Test]
    public async Task Request_AnsweredWithInvalidRetryAfter_ExposesNull()
    {
        handler.EnqueueResponse(HttpStatusCode.TooManyRequests, null, "text/plain", ("Retry-After", "abc"));

        var action = () => CreateRepository().GetStringAsync("orders");

        (await action.Should().ThrowAsync<TooManyRequestsApiException>()).Which.RetryAfter.Should().BeNull();
    }

    [Test]
    public async Task SecureRequest_TooManyRequestsAfterTokenRefresh_ThrowsTooManyRequestsApiExceptionAfterThreeRequests()
    {
        var repository = new MockSecureRepository(configuration, handler.CreateClientFactory());
        repository.AccessInformation.AccessToken = "Token";
        repository.AccessInformation.RefreshToken = "RefreshToken";
        repository.AccessInformation.AuthorizationType = "Mock";
        handler.EnqueueJsonResponse(new MockResponse(), HttpStatusCode.Unauthorized, (RestResponseExtensions.AccessTokenExpired, "True"));
        handler.EnqueueJsonResponse(new TokenRefreshResult { AccessToken = "NewToken" });
        handler.EnqueueResponse(HttpStatusCode.TooManyRequests, null, "text/plain", ("Retry-After", "2"));

        var action = () => repository.GetMockStringAsync();

        (await action.Should().ThrowAsync<TooManyRequestsApiException>()).Which.RetryAfter.Should().Be(TimeSpan.FromSeconds(2));
        handler.Requests.Should().HaveCount(3);
    }

    [Test]
    public async Task Request_AnsweredWithoutRetryAfter_ExposesNull()
    {
        handler.EnqueueResponse(HttpStatusCode.TooManyRequests);

        var action = () => CreateRepository().GetStringAsync("orders");

        (await action.Should().ThrowAsync<TooManyRequestsApiException>()).Which.RetryAfter.Should().BeNull();
    }

    [Test]
    public async Task Request_AnsweredWithTooManyRequests_StillCaughtAsUnexpectedStatusCodeApiException()
    {
        handler.EnqueueResponse(HttpStatusCode.TooManyRequests);

        var action = () => CreateRepository().GetStringAsync("orders");

        await action.Should().ThrowAsync<UnexpectedStatusCodeApiException>();
    }

    [Test]
    public async Task Request_AnsweredWithTooManyRequestsAndRetriesEnabled_IsSentOnlyOnce()
    {
        handler.EnqueueResponse(HttpStatusCode.TooManyRequests);
        var repository = new MockRepositoryWithRetries(configuration, new InstantRetryBuilder(), handler.CreateClientFactory());

        var action = () => repository.GetMockStringAsync();

        await action.Should().ThrowAsync<TooManyRequestsApiException>();
        handler.Requests.Should().ContainSingle();
    }

    [Test]
    public async Task SecureRequest_AnsweredWithTooManyRequests_ThrowsTooManyRequestsApiExceptionAndIsSentOnce()
    {
        var repository = new MockSecureRepository(configuration, handler.CreateClientFactory());
        repository.AccessInformation.AccessToken = "Token";
        repository.AccessInformation.RefreshToken = "RefreshToken";
        repository.AccessInformation.AuthorizationType = "Mock";
        handler.EnqueueResponse(HttpStatusCode.TooManyRequests, null, "text/plain", ("Retry-After", "7"));

        var action = () => repository.GetMockStringAsync();

        (await action.Should().ThrowAsync<TooManyRequestsApiException>()).Which.RetryAfter.Should().Be(TimeSpan.FromSeconds(7));
        handler.Requests.Should().ContainSingle();
    }

    [Test]
    public async Task Login_AnsweredWithTooManyRequests_ThrowsTooManyRequestsApiExceptionAndIsSentOnce()
    {
        handler.EnqueueResponse(HttpStatusCode.TooManyRequests, null, "text/plain", ("Retry-After", "3"));
        var tokenHandler = new FluentRefreshTokenHandler(configuration, new AccessInformation(), new InstantRetryBuilder().BuildRetryPolicy(3), handler.CreateClientFactory());

        var action = () => tokenHandler.Login();

        (await action.Should().ThrowAsync<TooManyRequestsApiException>()).Which.RetryAfter.Should().Be(TimeSpan.FromSeconds(3));
        handler.Requests.Should().ContainSingle();
    }

    [Test]
    public async Task Login_AnsweredWithOtherStatusCode_StillThrowsInternalErrorApiException()
    {
        handler.EnqueueResponse(HttpStatusCode.Conflict);
        var tokenHandler = new FluentRefreshTokenHandler(configuration, new AccessInformation(), new InstantRetryBuilder().BuildRetryPolicy(0), handler.CreateClientFactory());

        var action = () => tokenHandler.Login();

        await action.Should().ThrowAsync<InternalErrorApiException>();
    }

    [Test]
    public void ThrowExceptionForStatusCode_PublicEntryPointWith429_ThrowsUnexpectedStatusCodeApiException()
    {
        var action = () => new RestResponseValidator().ThrowExceptionForStatusCode("http://test/", true, HttpStatusCode.TooManyRequests, new Exception());

        action.Should().Throw<UnexpectedStatusCodeApiException>().Which.Should().NotBeOfType<TooManyRequestsApiException>();
    }
}
