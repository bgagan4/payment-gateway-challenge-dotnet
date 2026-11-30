using PaymentGateway.Api.Models.Requests;

namespace PaymentGateway.Api.Services;

public class PostPaymentRequestValidator : IPostPaymentRequestValidator
{
    private static readonly HashSet<string> SupportedCurrencies = new(StringComparer.Ordinal)
    {
        "GBP",
        "USD",
        "EUR"
    };

    private readonly TimeProvider _timeProvider;

    public PostPaymentRequestValidator(TimeProvider timeProvider)
    {
        _timeProvider = timeProvider;
    }

    public IDictionary<string, string[]> Validate(PostPaymentRequest request)
    {
        var errors = new Dictionary<string, List<string>>();

        ValidateCardNumber(request.CardNumber, errors);
        ValidateExpiryDate(request.ExpiryMonth, request.ExpiryYear, errors);
        ValidateCurrency(request.Currency, errors);
        ValidateAmount(request.Amount, errors);
        ValidateCvv(request.Cvv, errors);

        return errors.ToDictionary(kvp => kvp.Key, kvp => kvp.Value.ToArray());
    }

    private static void ValidateCardNumber(string? cardNumber, Dictionary<string, List<string>> errors)
    {
        if (string.IsNullOrWhiteSpace(cardNumber))
        {
            AddError(errors, nameof(PostPaymentRequest.CardNumber), "Card number is required.");
            return;
        }

        if (cardNumber.Length is < 14 or > 19)
        {
            AddError(errors, nameof(PostPaymentRequest.CardNumber), "Card number must be between 14 and 19 characters long.");
        }

        if (!cardNumber.All(char.IsAsciiDigit))
        {
            AddError(errors, nameof(PostPaymentRequest.CardNumber), "Card number must only contain numeric characters.");
        }
    }

    private void ValidateExpiryDate(int expiryMonth, int expiryYear, Dictionary<string, List<string>> errors)
    {
        if (expiryMonth is < 1 or > 12)
        {
            AddError(errors, nameof(PostPaymentRequest.ExpiryMonth), "Expiry month must be between 1 and 12.");
        }

        if (expiryYear <= 0)
        {
            AddError(errors, nameof(PostPaymentRequest.ExpiryYear), "Expiry year is required and must be a valid year.");
            return;
        }

        if (expiryMonth is < 1 or > 12)
        {
            return;
        }

        var now = _timeProvider.GetUtcNow();
        var isInFuture = expiryYear > now.Year || (expiryYear == now.Year && expiryMonth > now.Month);

        if (!isInFuture)
        {
            AddError(errors, nameof(PostPaymentRequest.ExpiryYear), "Expiry month and year must be in the future.");
        }
    }

    private static void ValidateCurrency(string? currency, Dictionary<string, List<string>> errors)
    {
        if (string.IsNullOrWhiteSpace(currency))
        {
            AddError(errors, nameof(PostPaymentRequest.Currency), "Currency is required.");
            return;
        }

        if (currency.Length != 3)
        {
            AddError(errors, nameof(PostPaymentRequest.Currency), "Currency must be a 3-character ISO code.");
            return;
        }

        if (!SupportedCurrencies.Contains(currency))
        {
            AddError(errors, nameof(PostPaymentRequest.Currency), $"Currency '{currency}' is not supported. Supported currencies: {string.Join(", ", SupportedCurrencies)}.");
        }
    }

    private static void ValidateAmount(int amount, Dictionary<string, List<string>> errors)
    {
        if (amount <= 0)
        {
            AddError(errors, nameof(PostPaymentRequest.Amount), "Amount must be greater than zero.");
        }
    }

    private static void ValidateCvv(string? cvv, Dictionary<string, List<string>> errors)
    {
        if (string.IsNullOrWhiteSpace(cvv))
        {
            AddError(errors, nameof(PostPaymentRequest.Cvv), "CVV is required.");
            return;
        }

        if (cvv.Length is < 3 or > 4)
        {
            AddError(errors, nameof(PostPaymentRequest.Cvv), "CVV must be 3 or 4 characters long.");
        }

        if (!cvv.All(char.IsAsciiDigit))
        {
            AddError(errors, nameof(PostPaymentRequest.Cvv), "CVV must only contain numeric characters.");
        }
    }

    private static void AddError(Dictionary<string, List<string>> errors, string key, string message)
    {
        if (!errors.TryGetValue(key, out var list))
        {
            list = [];
            errors[key] = list;
        }

        list.Add(message);
    }
}