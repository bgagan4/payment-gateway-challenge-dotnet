using System.Collections.Concurrent;

using PaymentGateway.Api.Models.Responses;

namespace PaymentGateway.Api.Services;

// Thread-safe in-memory store via lock striping; ValueTask avoids heap allocations on sync completions
// while keeping the async + CancellationToken contract ready for PostgreSQL/SQL + Transactional Outbox in prod.
public class PaymentsRepository : IPaymentsRepository
{
    private readonly ConcurrentDictionary<Guid, PostPaymentResponse> _payments = new();

    public ValueTask AddAsync(PostPaymentResponse payment, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        _payments[payment.Id] = payment;
        return ValueTask.CompletedTask;
    }

    public ValueTask<PostPaymentResponse?> GetAsync(Guid id, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return ValueTask.FromResult(_payments.GetValueOrDefault(id));
    }
}