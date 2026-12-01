using PaymentGateway.Api.Models.Responses;

namespace PaymentGateway.Api.Services;

public interface IIdempotencyStore
{
    ValueTask<PostPaymentResponse?> GetAsync(string key, CancellationToken cancellationToken = default);
    ValueTask SaveAsync(string key, PostPaymentResponse payment, CancellationToken cancellationToken = default);
}