namespace PaymentGateway.Api.Models;

public sealed record AcquiringBankPaymentRequest(
    string CardNumber,
    int ExpiryMonth,
    int ExpiryYear,
    string Currency,
    int Amount,
    string Cvv);

public sealed record AcquiringBankResult(bool Authorized, string? AuthorizationCode);