using System;
using Cauca.ApiClient.Services;
using FluentAssertions;
using NUnit.Framework;

namespace Cauca.ApiClient.Tests.Services;

[TestFixture]
public class RequestUriValidatorTests
{
    [TestCase("https://evil.test/x")]
    [TestCase("http://evil.test/x")]
    [TestCase("ftp://evil.test/x")]
    [TestCase("mailto:someone@test")]
    [TestCase("C:/x")]
    [TestCase("\\\\evil.test\\x")]
    [TestCase("/\\evil.test/x")]
    [TestCase("//\\\\evil.test\\x")]
    [TestCase(" //evil.test/x")]
    [TestCase("\t//evil.test/x")]
    [TestCase("/ /evil.test/x")]
    [TestCase(" /orders")]
    [TestCase("\\orders")]
    [TestCase("/ .")]
    [TestCase(". /")]
    [TestCase("/\t%2e")]
    [TestCase(" .. /")]
    [TestCase(".")]
    [TestCase("..")]
    [TestCase("orders/./5")]
    [TestCase("orders/../5")]
    [TestCase("orders/%2e")]
    [TestCase("orders/%2E%2e/5")]
    [TestCase("a\\..\\b")]
    [TestCase(".. ")]
    [TestCase("..\t")]
    [TestCase("..\n")]
    [TestCase("orders/.. ")]
    [TestCase(". ")]
    [TestCase("..#")]
    [TestCase("..#/admin")]
    [TestCase("orders#x")]
    [TestCase("a%2f..%2fb")]
    [TestCase("x/%2e%2e%2fy")]
    [TestCase("a%5c..%5cb")]
    [TestCase("%2e%2e%2f")]
    public void EnsureRelativePath_ValueIsNotAllowed_ThrowsArgumentException(string value)
    {
        var action = () => RequestUriValidator.EnsureRelativePath(value, "route");

        action.Should().Throw<ArgumentException>();
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("orders")]
    [TestCase("/orders/")]
    [TestCase("//orders")]
    [TestCase("api/v1.2/orders")]
    [TestCase("...")]
    [TestCase("a..b")]
    [TestCase("orders/%2e%2e%2e")]
    public void EnsureRelativePath_ValueIsRelative_DoesNotThrow(string value)
    {
        var action = () => RequestUriValidator.EnsureRelativePath(value, "route");

        action.Should().NotThrow();
    }

    [TestCase("http://test/api/", "http://test/api/orders")]
    [TestCase("http://test/api/", "http://test/api")]
    [TestCase("http://test/", "http://test/")]
    [TestCase("http://TEST/", "http://test/orders")]
    public void EnsureUnderBaseUrl_RequestStaysUnderBase_DoesNotThrow(string baseUrl, string requestUrl)
    {
        var action = () => RequestUriValidator.EnsureUnderBaseUrl(new Uri(baseUrl), new Uri(requestUrl));

        action.Should().NotThrow();
    }

    [TestCase("http://test/api/", "https://test/api/orders")]
    [TestCase("http://test/api/", "http://other/api/orders")]
    [TestCase("http://test/api/", "http://test:8080/api/orders")]
    [TestCase("http://test/api/", "http://test/other/orders")]
    [TestCase("http://test/api/", "http://test/apiary/orders")]
    public void EnsureUnderBaseUrl_RequestLeavesBase_ThrowsArgumentException(string baseUrl, string requestUrl)
    {
        var action = () => RequestUriValidator.EnsureUnderBaseUrl(new Uri(baseUrl), new Uri(requestUrl));

        action.Should().Throw<ArgumentException>();
    }
}
