using PaymentGateway.Api.Models.Requests;

namespace PaymentGateway.Api.Services;

public interface IPostPaymentRequestValidator
{
    IDictionary<string, string[]> Validate(PostPaymentRequest request);
}