namespace PaymentGateway.Api.Exceptions;

public sealed class AcquiringBankUnavailableException(string message, Exception? innerException = null)
    : Exception(message, innerException);