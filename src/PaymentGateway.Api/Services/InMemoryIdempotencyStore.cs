using System.Collections.Concurrent;

using PaymentGateway.Api.Models.Responses;

namespace PaymentGateway.Api.Services;

// In production: replace with Redis (SET NX + TTL) backed by a durable DB Pending row.
public sealed class InMemoryIdempotencyStore : IIdempotencyStore
{
    private readonly ConcurrentDictionary<string, PostPaymentResponse> _responses = new(StringComparer.Ordinal);

    public ValueTask<PostPaymentResponse?> GetAsync(string key, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return ValueTask.FromResult(_responses.GetValueOrDefault(key));
    }

    public ValueTask SaveAsync(string key, PostPaymentResponse payment, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        _responses.TryAdd(key, payment);
        return ValueTask.CompletedTask;
    }
}