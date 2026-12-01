using PaymentGateway.Api.Models.Requests;
using PaymentGateway.Api.Models.Responses;

namespace PaymentGateway.Api.Services;

public interface IPaymentService
{
    Task<ProcessPaymentResult> ProcessPaymentAsync(
        PostPaymentRequest request,
        string? idempotencyKey = null,
        CancellationToken cancellationToken = default);

    Task<GetPaymentResponse?> GetPaymentAsync(Guid id, CancellationToken cancellationToken = default);
}

// Uses the Result pattern for expected validation failures (avoiding exception overhead for 400s).
// Returns PostPaymentResponse directly to avoid 1-to-1 domain-to-DTO mapping boilerplate in a 2-endpoint API;
// in a larger service, return an internal Payment domain model and map at the controller boundary.
public sealed record ProcessPaymentResult(
    bool IsValid,
    PostPaymentResponse? Payment,
    IDictionary<string, string[]>? ValidationErrors,
    bool IsIdempotentReplay = false);