using PaymentGateway.Api.Models.Responses;

namespace PaymentGateway.Api.Services;

public interface IPaymentsRepository
{
    ValueTask AddAsync(PostPaymentResponse payment, CancellationToken cancellationToken = default);
    ValueTask<PostPaymentResponse?> GetAsync(Guid id, CancellationToken cancellationToken = default);
}