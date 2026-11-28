using Microsoft.Extensions.Options;
using PennieWait.Application.ExternalAPI;
using PennieWait.Application.Interfaces.Payment;
using PennieWait.Infrastructure.ExternalAPI;
using PennieWait.Infrastructure.Payment.Flutterwave;
namespace PennieWait.Infrastructure.Payment.Flutterwave;

public sealed partial class FlutterwaveService(
    IOptions<FlutterwaveSettings> options,
    IExternalApiClient externalApiClient,
    IOptions<ExternalApiSettings> externalApiSettings)
    : IFlutterwaveService
{
    private readonly FlutterwaveSettings _settings = options.Value;
    private readonly IExternalApiClient _externalApiClient = externalApiClient;
    private readonly ExternalApiSettings _externalApiSettings =
        externalApiSettings.Value;

}