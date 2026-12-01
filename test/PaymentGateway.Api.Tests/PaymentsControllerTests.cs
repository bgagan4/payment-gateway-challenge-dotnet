using System.Net;
using System.Net.Http.Json;

using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

using PaymentGateway.Api.Clients;
using PaymentGateway.Api.Exceptions;
using PaymentGateway.Api.Models;
using PaymentGateway.Api.Models.Requests;
using PaymentGateway.Api.Models.Responses;
using PaymentGateway.Api.Services;
using PaymentGateway.Api.Tests.Fakes;

namespace PaymentGateway.Api.Tests;

public class PaymentsControllerTests
{
    private static readonly DateTimeOffset FixedNow = new(2026, 11, 15, 12, 0, 0, TimeSpan.Zero);

    private static HttpClient CreateClient(FakeAcquiringBankClient? bankClient = null, IPaymentsRepository? repository = null)
    {
        var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<TimeProvider>();
                services.AddSingleton<TimeProvider>(new FakeTimeProvider(FixedNow));

                if (bankClient is not null)
                {
                    services.RemoveAll<IAcquiringBankClient>();
                    services.AddSingleton<IAcquiringBankClient>(bankClient);
                }

                if (repository is not null)
                {
                    services.RemoveAll<IPaymentsRepository>();
                    services.AddSingleton(repository);
                }
            });
        });

        return factory.CreateClient();
    }

    private static PostPaymentRequest CreateValidRequest() => new()
    {
        CardNumber = "2222405343248877",
        ExpiryMonth = 12,
        ExpiryYear = 2026,
        Currency = "GBP",
        Amount = 1050,
        Cvv = "042"
    };

    [Fact]
    public async Task GivenValidRequestAndBankAuthorizes_WhenPostAndGetCalled_ThenReturns201AndPersistsMaskedDetails()
    {
        // Given
        var bankClient = new FakeAcquiringBankClient(new AcquiringBankResult(true, "auth-123"));
        var client = CreateClient(bankClient);

        // When
        var postResponse = await client.PostAsJsonAsync("/api/payments", CreateValidRequest());
        var created = await postResponse.Content.ReadFromJsonAsync<PostPaymentResponse>();

        // Then
        Assert.Equal(HttpStatusCode.Created, postResponse.StatusCode);
        Assert.NotNull(created);
        Assert.NotNull(postResponse.Headers.Location);
        Assert.Equal(PaymentStatus.Authorized, created.Status);
        Assert.Equal("8877", created.CardNumberLastFour);

        // When
        var getResponse = await client.GetAsync($"/api/payments/{created.Id}");
        var fetched = await getResponse.Content.ReadFromJsonAsync<GetPaymentResponse>();

        // Then
        Assert.Equal(HttpStatusCode.OK, getResponse.StatusCode);
        Assert.NotNull(fetched);
        Assert.Equal(created.Id, fetched.Id);
        Assert.Equal(PaymentStatus.Authorized, fetched.Status);
        Assert.Equal("8877", fetched.CardNumberLastFour);
        Assert.Equal(1050, fetched.Amount);
        Assert.Equal("GBP", fetched.Currency);
    }

    [Fact]
    public async Task GivenValidRequestAndBankDeclines_WhenPostCalled_ThenReturns200WithDeclinedStatus()
    {
        // Given
        var bankClient = new FakeAcquiringBankClient(new AcquiringBankResult(false, null));
        var client = CreateClient(bankClient);

        // When
        var postResponse = await client.PostAsJsonAsync("/api/payments", CreateValidRequest());
        var created = await postResponse.Content.ReadFromJsonAsync<PostPaymentResponse>();

        // Then
        Assert.Equal(HttpStatusCode.Created, postResponse.StatusCode);
        Assert.NotNull(created);
        Assert.Equal(PaymentStatus.Declined, created.Status);
    }

    [Fact]
    public async Task GivenInvalidRequest_WhenPostCalled_ThenReturns400ValidationProblemWithoutCallingBank()
    {
        // Given
        var bankClient = new FakeAcquiringBankClient(new AcquiringBankResult(true, "auth-123"));
        var client = CreateClient(bankClient);
        var invalid = new PostPaymentRequest
        {
            CardNumber = "123",
            ExpiryMonth = 13,
            ExpiryYear = 2020,
            Currency = "JPY",
            Amount = 0,
            Cvv = "1"
        };

        // When
        var response = await client.PostAsJsonAsync("/api/payments", invalid);
        var problem = await response.Content.ReadFromJsonAsync<ValidationProblemDetails>();

        // Then
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.NotNull(problem);
        Assert.NotEmpty(problem.Errors);
        Assert.Equal(0, bankClient.CallCount);
    }

    [Fact]
    public async Task GivenBankUnavailable_WhenPostCalled_ThenReturns502BadGateway()
    {
        // Given
        var bankClient = new FakeAcquiringBankClient(new AcquiringBankUnavailableException("503"));
        var client = CreateClient(bankClient);

        // When
        var response = await client.PostAsJsonAsync("/api/payments", CreateValidRequest());

        // Then
        Assert.Equal(HttpStatusCode.BadGateway, response.StatusCode);
    }

    [Fact]
    public async Task GivenUnexpectedException_WhenPostCalled_ThenReturns500ProblemDetailsWithoutLeakingStackTrace()
    {
        // Given
        var bankClient = new FakeAcquiringBankClient(new InvalidOperationException("Sensitive internal DB detail"));
        var client = CreateClient(bankClient);

        // When
        var response = await client.PostAsJsonAsync("/api/payments", CreateValidRequest());
        var body = await response.Content.ReadAsStringAsync();

        // Then
        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.DoesNotContain("Sensitive internal DB detail", body);
        Assert.Contains("An unexpected error occurred", body);
    }

    [Fact]
    public async Task GivenUnknownPaymentId_WhenGetCalled_ThenReturns404NotFound()
    {
        // Given
        var client = CreateClient();

        // When
        var response = await client.GetAsync($"/api/payments/{Guid.NewGuid()}");

        // Then
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task GivenHealthyApi_WhenHealthEndpointCalled_ThenReturns200Healthy()
    {
        // Given
        var client = CreateClient();

        // When
        var response = await client.GetAsync("/health");
        var body = await response.Content.ReadAsStringAsync();

        // Then
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("Healthy", body);
    }

    [Fact]
    public async Task GivenRequestWithoutCorrelationId_WhenCalled_ThenGeneratesAndReturnsCorrelationIdHeader()
    {
        // Given
        var client = CreateClient();

        // When
        var response = await client.GetAsync("/health");

        // Then
        Assert.True(response.Headers.TryGetValues("X-Correlation-ID", out var values));
        Assert.False(string.IsNullOrWhiteSpace(values.FirstOrDefault()));
    }

    [Fact]
    public async Task GivenCustomCorrelationIdHeader_WhenCalled_ThenEchoesSameCorrelationIdHeader()
    {
        // Given
        var client = CreateClient();
        var request = new HttpRequestMessage(HttpMethod.Get, "/health");
        request.Headers.Add("X-Correlation-ID", "merchant-trace-999");

        // When
        var response = await client.SendAsync(request);

        // Then
        Assert.True(response.Headers.TryGetValues("X-Correlation-ID", out var values));
        Assert.Equal("merchant-trace-999", values.Single());
    }

    [Fact]
    public async Task GivenW3CTraceParentHeader_WhenCalled_ThenUsesTraceIdAsCorrelationId()
    {
        // Given
        const string expectedTraceId = "4bf92f3577b34da6a3ce929d0e0e4736";
        var client = CreateClient();
        var request = new HttpRequestMessage(HttpMethod.Get, "/health");
        request.Headers.Add("traceparent", $"00-{expectedTraceId}-00f067aa0ba902b7-01");

        // When
        var response = await client.SendAsync(request);

        // Then
        Assert.True(response.Headers.TryGetValues("X-Correlation-ID", out var values));
        Assert.Equal(expectedTraceId, values.Single());
    }

    [Fact]
    public async Task GivenValidPayment_WhenPostAndGetCalled_ThenRawJsonNeverExposesFullCardNumberOrCvv()
    {
        // Given
        var bankClient = new FakeAcquiringBankClient(new AcquiringBankResult(true, "auth-123"));
        var client = CreateClient(bankClient);
        var validRequest = CreateValidRequest();

        // When
        var postResponse = await client.PostAsJsonAsync("/api/payments", validRequest);
        var postJson = await postResponse.Content.ReadAsStringAsync();
        var created = System.Text.Json.JsonSerializer.Deserialize<PostPaymentResponse>(
            postJson,
            new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web));

        var getResponse = await client.GetAsync($"/api/payments/{created!.Id}");
        var getJson = await getResponse.Content.ReadAsStringAsync();

        // Then
        Assert.DoesNotContain(validRequest.CardNumber, postJson);
        Assert.DoesNotContain("\"cvv\"", postJson, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("\"cardNumber\":", postJson, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(validRequest.CardNumber, getJson);
        Assert.DoesNotContain("\"cvv\"", getJson, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("\"cardNumber\":", getJson, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("8877", getJson);
    }

    [Fact]
    public async Task GivenEmptyJsonPayload_WhenPostCalled_ThenReturns400ValidationProblemWithoutCallingBank()
    {
        // Given
        var bankClient = new FakeAcquiringBankClient(new AcquiringBankResult(true, "auth-123"));
        var client = CreateClient(bankClient);
        using var content = new StringContent("{}", System.Text.Encoding.UTF8, "application/json");

        // When
        var response = await client.PostAsync("/api/payments", content);
        var problem = await response.Content.ReadFromJsonAsync<ValidationProblemDetails>();

        // Then
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.NotNull(problem);
        Assert.NotEmpty(problem.Errors);
        Assert.Equal(0, bankClient.CallCount);
    }

    [Fact]
    public async Task GivenMalformedJsonPayload_WhenPostCalled_ThenReturns400BadRequestWithoutCallingBank()
    {
        // Given
        var bankClient = new FakeAcquiringBankClient(new AcquiringBankResult(true, "auth-123"));
        var client = CreateClient(bankClient);
        using var content = new StringContent("""{ "amount": "not-a-number" }""", System.Text.Encoding.UTF8, "application/json");

        // When
        var response = await client.PostAsync("/api/payments", content);

        // Then
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(0, bankClient.CallCount);
    }

    [Fact]
    public async Task GivenSameIdempotencyKey_WhenPostCalledTwice_ThenSecondReturns200WithSamePaymentWithoutCallingBank()
    {
        // Given
        var bankClient = new FakeAcquiringBankClient(new AcquiringBankResult(true, "auth-123"));
        var client = CreateClient(bankClient);
        const string key = "merchant-idem-001";

        using var firstReq = new HttpRequestMessage(HttpMethod.Post, "/api/payments")
        {
            Content = JsonContent.Create(CreateValidRequest())
        };
        firstReq.Headers.Add("Idempotency-Key", key);

        using var secondReq = new HttpRequestMessage(HttpMethod.Post, "/api/payments")
        {
            Content = JsonContent.Create(CreateValidRequest())
        };
        secondReq.Headers.Add("Idempotency-Key", key);

        // When
        var firstResp = await client.SendAsync(firstReq);
        var secondResp = await client.SendAsync(secondReq);
        var firstBody = await firstResp.Content.ReadFromJsonAsync<PostPaymentResponse>();
        var secondBody = await secondResp.Content.ReadFromJsonAsync<PostPaymentResponse>();

        // Then
        Assert.Equal(HttpStatusCode.Created, firstResp.StatusCode);
        Assert.Equal(HttpStatusCode.OK, secondResp.StatusCode);
        Assert.Equal(firstBody!.Id, secondBody!.Id);
        Assert.Equal(1, bankClient.CallCount);
    }
}