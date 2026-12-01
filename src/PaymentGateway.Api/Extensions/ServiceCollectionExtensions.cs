using PaymentGateway.Api.Clients;
using PaymentGateway.Api.Observability;
using PaymentGateway.Api.Services;

namespace PaymentGateway.Api.Extensions;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddPaymentGatewayServices(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton<IPostPaymentRequestValidator, PostPaymentRequestValidator>();
        services.AddSingleton<IPaymentsRepository, PaymentsRepository>();
        services.AddSingleton<IIdempotencyStore, InMemoryIdempotencyStore>();
        services.AddSingleton<IPaymentMetrics, PaymentMetrics>();
        services.AddScoped<IPaymentService, PaymentService>();

        var bankBaseUrl = configuration["BankSimulator:BaseUrl"] ?? "http://localhost:8080";
        services.AddHttpClient<IAcquiringBankClient, AcquiringBankClient>(client =>
        {
            client.BaseAddress = new Uri(bankBaseUrl);
            client.Timeout = TimeSpan.FromSeconds(5);
        });

        return services;
    }
}