using Microsoft.Extensions.Options;
using PennieWait.Application.ExternalAPI;
using PennieWait.Application.Interfaces.Payment;
using PennieWait.Infrastructure.ExternalAPI;
using PennieWait.Infrastructure.Payment.Paystack;
namespace PennieWait.Infrastructure.Payment.Paystack;

public sealed partial class PaystackService(
    IOptions<PaystackSettings> options,
    IExternalApiClient externalApiClient,
    IOptions<ExternalApiSettings> externalApiSettings) 
    : IPaystackService
{
    private readonly PaystackSettings _settings = options.Value;
    private readonly IExternalApiClient _externalApiClient = externalApiClient;
    private readonly ExternalApiSettings _externalApiSettings = externalApiSettings.Value;
}
