using System.Diagnostics.Metrics;

using PaymentGateway.Api.Models;

namespace PaymentGateway.Api.Observability;

public sealed class PaymentMetrics(IMeterFactory meterFactory) : IPaymentMetrics
{
    private readonly Counter<long> _paymentsProcessedCounter =
        meterFactory.Create("PaymentGateway.Api").CreateCounter<long>(
            "payments.processed",
            description: "Total number of payments processed by outcome and currency.");

    public void RecordOutcome(PaymentStatus status, string currency)
    {
        _paymentsProcessedCounter.Add(
            1,
            new KeyValuePair<string, object?>("status", status.ToString()),
            new KeyValuePair<string, object?>("currency", currency));
    }
}