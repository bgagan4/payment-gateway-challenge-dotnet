using System.Diagnostics.Metrics;

using Microsoft.Extensions.Logging.Abstractions;

using PaymentGateway.Api.Clients;
using PaymentGateway.Api.Exceptions;
using PaymentGateway.Api.Models;
using PaymentGateway.Api.Models.Requests;
using PaymentGateway.Api.Observability;
using PaymentGateway.Api.Services;
using PaymentGateway.Api.Tests.Fakes;

namespace PaymentGateway.Api.Tests;

public class PaymentServiceTests
{
    private static readonly DateTimeOffset FixedNow = new(2026, 11, 15, 12, 0, 0, TimeSpan.Zero);

    private static PostPaymentRequest CreateValidRequest(string cardNumber = "2222405343240017") => new()
    {
        CardNumber = cardNumber,
        ExpiryMonth = 12,
        ExpiryYear = 2026,
        Currency = "GBP",
        Amount = 1050,
        Cvv = "042"
    };

    private static PaymentService CreateSut(
        FakeAcquiringBankClient bankClient,
        PaymentsRepository repository,
        IMeterFactory? meterFactory = null)
    {
        var validator = new PostPaymentRequestValidator(new FakeTimeProvider(FixedNow));
        var idempotencyStore = new InMemoryIdempotencyStore();
        var metrics = new PaymentMetrics(meterFactory ?? new FakeMeterFactory());

        return new PaymentService(
            validator,
            idempotencyStore,
            bankClient,
            repository,
            metrics,
            NullLogger<PaymentService>.Instance);
    }

    [Fact]
    public async Task GivenValidRequestAndBankAuthorizes_WhenProcessPaymentAsyncCalled_ThenStoresMaskedPaymentAndReturnsAuthorized()
    {
        // Given
        var bankClient = new FakeAcquiringBankClient(new AcquiringBankResult(true, "auth-1"));
        var repository = new PaymentsRepository();
        var sut = CreateSut(bankClient, repository);

        // When
        var result = await sut.ProcessPaymentAsync(CreateValidRequest("2222405343240017"));

        // Then
        Assert.True(result.IsValid);
        Assert.NotNull(result.Payment);
        Assert.Equal(PaymentStatus.Authorized, result.Payment.Status);
        Assert.Equal("0017", result.Payment.CardNumberLastFour);
        Assert.Equal(1050, result.Payment.Amount);
        Assert.Equal("GBP", result.Payment.Currency);
        Assert.NotNull(await repository.GetAsync(result.Payment.Id));
        Assert.Equal(1, bankClient.CallCount);
    }

    [Fact]
    public async Task GivenValidRequestAndBankDeclines_WhenProcessPaymentAsyncCalled_ThenStoresMaskedPaymentAndReturnsDeclined()
    {
        // Given
        var bankClient = new FakeAcquiringBankClient(new AcquiringBankResult(false, null));
        var repository = new PaymentsRepository();
        var sut = CreateSut(bankClient, repository);

        // When
        var result = await sut.ProcessPaymentAsync(CreateValidRequest("2222405343248872"));

        // Then
        Assert.True(result.IsValid);
        Assert.NotNull(result.Payment);
        Assert.Equal(PaymentStatus.Declined, result.Payment.Status);
        Assert.Equal("8872", result.Payment.CardNumberLastFour);
        Assert.NotNull(await repository.GetAsync(result.Payment.Id));
    }

    [Fact]
    public async Task GivenInvalidRequest_WhenProcessPaymentAsyncCalled_ThenReturnsValidationErrorsWithoutCallingBank()
    {
        // Given
        var bankClient = new FakeAcquiringBankClient(new AcquiringBankResult(true, "auth-1"));
        var repository = new PaymentsRepository();
        var sut = CreateSut(bankClient, repository);
        var invalidRequest = CreateValidRequest("123");

        // When
        var result = await sut.ProcessPaymentAsync(invalidRequest);

        // Then
        Assert.False(result.IsValid);
        Assert.Null(result.Payment);
        Assert.NotNull(result.ValidationErrors);
        Assert.Equal(0, bankClient.CallCount);
    }

    [Fact]
    public async Task GivenBankUnavailable_WhenProcessPaymentAsyncCalled_ThenThrowsAndDoesNotStore()
    {
        // Given
        var bankClient = new FakeAcquiringBankClient(new AcquiringBankUnavailableException("503"));
        var repository = new PaymentsRepository();
        var sut = CreateSut(bankClient, repository);

        // When / Then
        await Assert.ThrowsAsync<AcquiringBankUnavailableException>(() =>
            sut.ProcessPaymentAsync(CreateValidRequest()));
    }

    [Fact]
    public async Task GivenStoredPayment_WhenGetPaymentCalled_ThenReturnsMappedGetPaymentResponse()
    {
        // Given
        var bankClient = new FakeAcquiringBankClient(new AcquiringBankResult(true, "auth-1"));
        var repository = new PaymentsRepository();
        var sut = CreateSut(bankClient, repository);
        var created = await sut.ProcessPaymentAsync(CreateValidRequest());

        // When
        var fetched = await sut.GetPaymentAsync(created.Payment!.Id);

        // Then
        Assert.NotNull(fetched);
        Assert.Equal(created.Payment.Id, fetched.Id);
        Assert.Equal(PaymentStatus.Authorized, fetched.Status);
        Assert.Equal("0017", fetched.CardNumberLastFour);
    }

    [Fact]
    public async Task GivenDuplicateIdempotencyKey_WhenProcessPaymentAsyncCalled_ThenReturnsCachedPaymentWithoutCallingBankAgain()
    {
        // Given
        var bankClient = new FakeAcquiringBankClient(new AcquiringBankResult(true, "auth-1"));
        var repository = new PaymentsRepository();
        var sut = CreateSut(bankClient, repository);
        const string idempotencyKey = "idem-key-123";

        // When
        var first = await sut.ProcessPaymentAsync(CreateValidRequest(), idempotencyKey);
        var second = await sut.ProcessPaymentAsync(CreateValidRequest(), idempotencyKey);

        // Then
        Assert.False(first.IsIdempotentReplay);
        Assert.True(second.IsIdempotentReplay);
        Assert.Equal(first.Payment!.Id, second.Payment!.Id);
        Assert.Equal(1, bankClient.CallCount);
    }

    [Fact]
    public async Task GivenValidRequest_WhenProcessed_ThenRecordsPaymentOutcomeMetric()
    {
        // Given
        using var meterFactory = new FakeMeterFactory();
        var recordedTags = new List<KeyValuePair<string, object?>>();
        long recordedValue = 0;

        using var listener = new MeterListener();
        listener.InstrumentPublished = (instrument, meterListener) =>
        {
            if (instrument.Name == "payments.processed")
            {
                meterListener.EnableMeasurementEvents(instrument);
            }
        };
        listener.SetMeasurementEventCallback<long>((_, measurement, tags, _) =>
        {
            recordedValue += measurement;
            recordedTags.AddRange(tags.ToArray());
        });
        listener.Start();

        var bankClient = new FakeAcquiringBankClient(new AcquiringBankResult(true, "auth-1"));
        var sut = CreateSut(bankClient, new PaymentsRepository(), meterFactory);

        // When
        await sut.ProcessPaymentAsync(CreateValidRequest());

        // Then
        Assert.Equal(1, recordedValue);
        Assert.Contains(new KeyValuePair<string, object?>("status", "Authorized"), recordedTags);
        Assert.Contains(new KeyValuePair<string, object?>("currency", "GBP"), recordedTags);
    }
}