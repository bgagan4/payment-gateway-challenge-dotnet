using PaymentGateway.Api.Models.Requests;
using PaymentGateway.Api.Services;
using PaymentGateway.Api.Tests.Fakes;

namespace PaymentGateway.Api.Tests;

public class PostPaymentRequestValidatorTests
{
    private static readonly DateTimeOffset FixedNow = new(2026, 11, 15, 12, 0, 0, TimeSpan.Zero);
    private readonly PostPaymentRequestValidator _validator = new(new FakeTimeProvider(FixedNow));

    private static PostPaymentRequest CreateValidRequest(
        string cardNumber = "2222405343248877",
        int expiryMonth = 12,
        int expiryYear = 2026,
        string currency = "GBP",
        int amount = 1050,
        string cvv = "042") => new()
        {
            CardNumber = cardNumber,
            ExpiryMonth = expiryMonth,
            ExpiryYear = expiryYear,
            Currency = currency,
            Amount = amount,
            Cvv = cvv
        };

    [Fact]
    public void GivenValidPaymentRequest_WhenValidated_ThenReturnsNoErrors()
    {
        // Given
        var request = CreateValidRequest();

        // When
        var errors = _validator.Validate(request);

        // Then
        Assert.Empty(errors);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("1234567890123")]        // 13 chars (too short)
    [InlineData("12345678901234567890")] // 20 chars (too long)
    [InlineData("222240534324887a")]     // non-numeric
    public void GivenInvalidCardNumber_WhenValidated_ThenReturnsCardNumberError(string cardNumber)
    {
        // Given
        var request = CreateValidRequest(cardNumber: cardNumber);

        // When
        var errors = _validator.Validate(request);

        // Then
        Assert.True(errors.ContainsKey(nameof(PostPaymentRequest.CardNumber)));
    }

    [Theory]
    [InlineData("12345678901234")]      // 14 chars (min boundary)
    [InlineData("1234567890123456789")] // 19 chars (max boundary)
    public void GivenBoundaryLengthCardNumber_WhenValidated_ThenReturnsNoErrors(string cardNumber)
    {
        // Given
        var request = CreateValidRequest(cardNumber: cardNumber);

        // When
        var errors = _validator.Validate(request);

        // Then
        Assert.Empty(errors);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(13)]
    [InlineData(-1)]
    public void GivenInvalidExpiryMonth_WhenValidated_ThenReturnsExpiryMonthError(int month)
    {
        // Given
        var request = CreateValidRequest(expiryMonth: month, expiryYear: 2027);

        // When
        var errors = _validator.Validate(request);

        // Then
        Assert.True(errors.ContainsKey(nameof(PostPaymentRequest.ExpiryMonth)));
    }

    [Theory]
    [InlineData(10, 2026)] // Past month in current year (FixedNow is 2026-11)
    [InlineData(11, 2026)] // Current month (not strictly in the future)
    [InlineData(12, 2025)] // Past year
    public void GivenNonFutureExpiryDate_WhenValidated_ThenReturnsExpiryYearError(int month, int year)
    {
        // Given
        var request = CreateValidRequest(expiryMonth: month, expiryYear: year);

        // When
        var errors = _validator.Validate(request);

        // Then
        Assert.True(errors.ContainsKey(nameof(PostPaymentRequest.ExpiryYear)));
    }

    [Theory]
    [InlineData("GBP")]
    [InlineData("USD")]
    [InlineData("EUR")]
    public void GivenSupportedCurrency_WhenValidated_ThenReturnsNoErrors(string currency)
    {
        // Given
        var request = CreateValidRequest(currency: currency);

        // When
        var errors = _validator.Validate(request);

        // Then
        Assert.Empty(errors);
    }

    [Theory]
    [InlineData("")]
    [InlineData("GB")]
    [InlineData("GBPP")]
    [InlineData("gbp")]
    [InlineData("JPY")]
    public void GivenInvalidOrUnsupportedCurrency_WhenValidated_ThenReturnsCurrencyError(string currency)
    {
        // Given
        var request = CreateValidRequest(currency: currency);

        // When
        var errors = _validator.Validate(request);

        // Then
        Assert.True(errors.ContainsKey(nameof(PostPaymentRequest.Currency)));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-50)]
    public void GivenNonPositiveAmount_WhenValidated_ThenReturnsAmountError(int amount)
    {
        // Given
        var request = CreateValidRequest(amount: amount);

        // When
        var errors = _validator.Validate(request);

        // Then
        Assert.True(errors.ContainsKey(nameof(PostPaymentRequest.Amount)));
    }

    [Theory]
    [InlineData("")]
    [InlineData("12")]
    [InlineData("12345")]
    [InlineData("12a")]
    public void GivenInvalidCvv_WhenValidated_ThenReturnsCvvError(string cvv)
    {
        // Given
        var request = CreateValidRequest(cvv: cvv);

        // When
        var errors = _validator.Validate(request);

        // Then
        Assert.True(errors.ContainsKey(nameof(PostPaymentRequest.Cvv)));
    }

    [Theory]
    [InlineData("042")]  // 3 chars with leading zero
    [InlineData("1234")] // 4 chars (Amex)
    public void GivenValidCvv_WhenValidated_ThenReturnsNoErrors(string cvv)
    {
        // Given
        var request = CreateValidRequest(cvv: cvv);

        // When
        var errors = _validator.Validate(request);

        // Then
        Assert.Empty(errors);
    }
}