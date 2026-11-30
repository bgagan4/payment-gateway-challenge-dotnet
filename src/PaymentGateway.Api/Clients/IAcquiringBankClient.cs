using PaymentGateway.Api.Models;

namespace PaymentGateway.Api.Clients;

public interface IAcquiringBankClient
{
    Task<AcquiringBankResult> ProcessPaymentAsync(
        AcquiringBankPaymentRequest request,
        CancellationToken cancellationToken = default);
}