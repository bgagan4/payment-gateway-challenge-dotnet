namespace PaymentGateway.Api.Exceptions;

public sealed class AcquiringBankRejectedException(string message, Exception? innerException = null)
    : Exception(message, innerException);