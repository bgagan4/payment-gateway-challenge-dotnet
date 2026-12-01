using PaymentGateway.Api.Models;

namespace PaymentGateway.Api.Observability;

public interface IPaymentMetrics
{
    void RecordOutcome(PaymentStatus status, string currency);
}