using PaymentGateway.Api.Models;
using PaymentGateway.Api.Models.Responses;
using PaymentGateway.Api.Services;

namespace PaymentGateway.Api.Tests;

public class PaymentsRepositoryTests
{
    [Fact]
    public async Task GivenConcurrentRequests_WhenAddAndGetCalled_ThenStoresAndRetrievesAllPaymentsSafely()
    {
        // Given
        var repository = new PaymentsRepository();
        const int paymentCount = 100;
        var payments = Enumerable.Range(0, paymentCount)
            .Select(i => new PostPaymentResponse
            {
                Id = Guid.NewGuid(),
                Status = PaymentStatus.Authorized,
                CardNumberLastFour = "8877",
                ExpiryMonth = 12,
                ExpiryYear = 2027,
                Currency = "GBP",
                Amount = 100 + i
            })
            .ToList();

        // When
        await Task.WhenAll(payments.Select(p => Task.Run(async () => await repository.AddAsync(p))));
        var retrieved = await Task.WhenAll(payments.Select(p => Task.Run(async () => await repository.GetAsync(p.Id))));

        // Then
        Assert.All(retrieved, item => Assert.NotNull(item));
        Assert.Equal(paymentCount, retrieved.DistinctBy(p => p!.Id).Count());
    }
}