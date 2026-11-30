using PaymentGateway.Api.Clients;
using PaymentGateway.Api.Models;

namespace PaymentGateway.Api.Tests.Fakes;

public sealed class FakeAcquiringBankClient : IAcquiringBankClient
{
    private readonly Func<AcquiringBankPaymentRequest, Task<AcquiringBankResult>> _behavior;

    public int CallCount { get; private set; }

    public FakeAcquiringBankClient(AcquiringBankResult result)
        : this(_ => Task.FromResult(result))
    {
    }

    public FakeAcquiringBankClient(Exception exception)
        : this(_ => Task.FromException<AcquiringBankResult>(exception))
    {
    }

    public FakeAcquiringBankClient(Func<AcquiringBankPaymentRequest, Task<AcquiringBankResult>> behavior)
    {
        _behavior = behavior;
    }

    public Task<AcquiringBankResult> ProcessPaymentAsync(
        AcquiringBankPaymentRequest request,
        CancellationToken cancellationToken = default)
    {
        CallCount++;
        return _behavior(request);
    }
}