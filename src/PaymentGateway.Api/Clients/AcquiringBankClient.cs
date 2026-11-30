using System.Text.Json;

using PaymentGateway.Api.Exceptions;
using PaymentGateway.Api.Models;

namespace PaymentGateway.Api.Clients;

// Anti-Corruption Layer isolating the bank simulator's snake_case contract from our public API.
// In production: wrap with Polly Circuit Breaker + Bulkhead (and bounded retries only with idempotency).
public class AcquiringBankClient(HttpClient httpClient, ILogger<AcquiringBankClient> logger) : IAcquiringBankClient
{
    public async Task<AcquiringBankResult> ProcessPaymentAsync(
        AcquiringBankPaymentRequest request,
        CancellationToken cancellationToken = default)
    {
        var payload = new BankSimulatorRequest(
            request.CardNumber,
            $"{request.ExpiryMonth:D2}/{request.ExpiryYear}",
            request.Currency,
            request.Amount,
            request.Cvv);

        HttpResponseMessage response;
        try
        {
            response = await httpClient.PostAsJsonAsync("/payments", payload, cancellationToken);
        }
        catch (HttpRequestException ex)
        {
            logger.LogError(ex, "Failed to reach acquiring bank while processing payment.");
            throw new AcquiringBankUnavailableException("Acquiring bank is unreachable.", ex);
        }
        catch (TaskCanceledException ex) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogError(ex, "Acquiring bank request timed out.");
            throw new AcquiringBankUnavailableException("Acquiring bank request timed out.", ex);
        }

        if ((int)response.StatusCode >= 500)
        {
            logger.LogWarning("Acquiring bank returned upstream error status code {StatusCode}.", (int)response.StatusCode);
            throw new AcquiringBankUnavailableException(
                $"Acquiring bank returned status code {(int)response.StatusCode}.");
        }

        if (!response.IsSuccessStatusCode)
        {
            logger.LogError("Acquiring bank rejected gateway request with status code {StatusCode}.", (int)response.StatusCode);
            throw new AcquiringBankRejectedException(
                $"Acquiring bank rejected request with status code {(int)response.StatusCode}.");
        }

        BankSimulatorResponse? bankResponse;
        try
        {
            bankResponse = await response.Content.ReadFromJsonAsync<BankSimulatorResponse>(cancellationToken);
        }
        catch (JsonException ex)
        {
            logger.LogError(ex, "Acquiring bank returned malformed JSON.");
            throw new AcquiringBankRejectedException("Acquiring bank returned malformed JSON.", ex);
        }

        if (bankResponse is null)
        {
            logger.LogError("Acquiring bank returned an empty response body.");
            throw new AcquiringBankRejectedException("Acquiring bank returned an empty response.");
        }

        return new AcquiringBankResult(bankResponse.Authorized, bankResponse.AuthorizationCode);
    }
}