using PaymentGateway.Api.Clients;
using PaymentGateway.Api.Models;
using PaymentGateway.Api.Models.Requests;
using PaymentGateway.Api.Models.Responses;

namespace PaymentGateway.Api.Services;

public class PaymentService(
    IPostPaymentRequestValidator validator,
    IAcquiringBankClient acquiringBankClient,
    IPaymentsRepository paymentsRepository,
    ILogger<PaymentService> logger) : IPaymentService
{
    // Kept PostPaymentRequest directly to avoid 1-to-1 DTO mapping boilerplate in this 2-endpoint API;
    // in a multi-transport system (e.g., REST + gRPC/SQS), map to an internal ProcessPaymentCommand at the boundary.
    // In production: enforce Idempotency-Key (Redis SET NX + DB constraint) before calling the acquiring bank.
    public async Task<ProcessPaymentResult> ProcessPaymentAsync(
        PostPaymentRequest request,
        CancellationToken cancellationToken = default)
    {
        var errors = validator.Validate(request);
        if (errors.Count > 0)
        {
            logger.LogWarning(
                "Payment request rejected due to validation errors on fields: {InvalidFields}.",
                string.Join(", ", errors.Keys));
            return new ProcessPaymentResult(false, null, errors);
        }

        var bankRequest = new AcquiringBankPaymentRequest(
            request.CardNumber,
            request.ExpiryMonth,
            request.ExpiryYear,
            request.Currency,
            request.Amount,
            request.Cvv);

        var bankResult = await acquiringBankClient.ProcessPaymentAsync(bankRequest, cancellationToken);

        var payment = new PostPaymentResponse
        {
            Id = Guid.NewGuid(),
            Status = bankResult.Authorized ? PaymentStatus.Authorized : PaymentStatus.Declined,
            CardNumberLastFour = request.CardNumber[^4..],
            ExpiryMonth = request.ExpiryMonth,
            ExpiryYear = request.ExpiryYear,
            Currency = request.Currency,
            Amount = request.Amount
        };

        // Beware of production dragons: if DB persistence fails *after* bank authorization, you risk double-charging on retry.
        // In production: persist a Pending record *before* calling the bank, then update to Authorized/Declined
        // (backed by Idempotency-Key, reconciliation jobs, or a compensating Void reversal on failure).
        await paymentsRepository.AddAsync(payment, cancellationToken);

        logger.LogInformation(
            "Processed payment {PaymentId} with status {Status} for {Amount} {Currency} (card ending {CardLastFour}).",
            payment.Id,
            payment.Status,
            payment.Amount,
            payment.Currency,
            payment.CardNumberLastFour);

        return new ProcessPaymentResult(true, payment, null);
    }

    public async Task<GetPaymentResponse?> GetPaymentAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var payment = await paymentsRepository.GetAsync(id, cancellationToken);
        if (payment is null)
        {
            logger.LogWarning("Payment {PaymentId} was not found.", id);
            return null;
        }

        logger.LogInformation("Retrieved payment {PaymentId} with status {Status}.", payment.Id, payment.Status);

        return new GetPaymentResponse
        {
            Id = payment.Id,
            Status = payment.Status,
            CardNumberLastFour = payment.CardNumberLastFour,
            ExpiryMonth = payment.ExpiryMonth,
            ExpiryYear = payment.ExpiryYear,
            Currency = payment.Currency,
            Amount = payment.Amount
        };
    }
}