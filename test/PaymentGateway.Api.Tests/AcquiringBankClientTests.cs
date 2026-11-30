using System.Net;

using Microsoft.Extensions.Logging.Abstractions;

using PaymentGateway.Api.Clients;
using PaymentGateway.Api.Exceptions;
using PaymentGateway.Api.Models;
using PaymentGateway.Api.Tests.Fakes;

namespace PaymentGateway.Api.Tests;

public class AcquiringBankClientTests
{
    private static AcquiringBankPaymentRequest CreateRequest() => new(
        "2222405343248877",
        4,
        2027,
        "GBP",
        100,
        "123");

    private static AcquiringBankClient CreateClient(FakeHttpMessageHandler handler)
    {
        var httpClient = new HttpClient(handler) { BaseAddress = new Uri("http://localhost:8080") };
        return new AcquiringBankClient(httpClient, NullLogger<AcquiringBankClient>.Instance);
    }

    [Fact]
    public async Task GivenBankAuthorizes_WhenProcessPaymentAsyncCalled_ThenReturnsAuthorizedAndFormatsExpiryDate()
    {
        // Given
        var handler = FakeHttpMessageHandler.RespondWith(
            HttpStatusCode.OK,
            """{ "authorized": true, "authorization_code": "auth-123" }""");
        var sut = CreateClient(handler);

        // When
        var result = await sut.ProcessPaymentAsync(CreateRequest());

        // Then
        Assert.True(result.Authorized);
        Assert.Equal("auth-123", result.AuthorizationCode);
        Assert.Equal("/payments", handler.LastRequestUri?.AbsolutePath);
        Assert.Contains("\"expiry_date\":\"04/2027\"", handler.LastRequestBody);
        Assert.Contains("\"card_number\":\"2222405343248877\"", handler.LastRequestBody);
    }

    [Fact]
    public async Task GivenBankDeclines_WhenProcessPaymentAsyncCalled_ThenReturnsDeclinedResult()
    {
        // Given
        var handler = FakeHttpMessageHandler.RespondWith(
            HttpStatusCode.OK,
            """{ "authorized": false, "authorization_code": "" }""");
        var sut = CreateClient(handler);

        // When
        var result = await sut.ProcessPaymentAsync(CreateRequest());

        // Then
        Assert.False(result.Authorized);
    }

    [Fact]
    public async Task GivenBankReturns503_WhenProcessPaymentAsyncCalled_ThenThrowsAcquiringBankUnavailableException()
    {
        // Given
        var handler = FakeHttpMessageHandler.RespondWith(HttpStatusCode.ServiceUnavailable);
        var sut = CreateClient(handler);

        // When / Then
        await Assert.ThrowsAsync<AcquiringBankUnavailableException>(() => _ = sut.ProcessPaymentAsync(CreateRequest()));
    }

    [Fact]
    public async Task GivenBankReturns400_WhenProcessPaymentAsyncCalled_ThenThrowsAcquiringBankRejectedException()
    {
        // Given
        var handler = FakeHttpMessageHandler.RespondWith(HttpStatusCode.BadRequest);
        var sut = CreateClient(handler);

        // When / Then
        await Assert.ThrowsAsync<AcquiringBankRejectedException>(() => _ = sut.ProcessPaymentAsync(CreateRequest()));
    }

    [Fact]
    public async Task GivenRequestTimesOut_WhenProcessPaymentAsyncCalled_ThenThrowsAcquiringBankUnavailableException()
    {
        // Given
        var handler = new FakeHttpMessageHandler((_, _, _) =>
            Task.FromException<HttpResponseMessage>(new TaskCanceledException("Timed out")));
        var sut = CreateClient(handler);

        // When / Then
        await Assert.ThrowsAsync<AcquiringBankUnavailableException>(() => sut.ProcessPaymentAsync(CreateRequest()));
    }
}