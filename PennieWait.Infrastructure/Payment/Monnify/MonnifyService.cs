using Microsoft.Extensions.Options;
using PennieWait.Application.ExternalAPI;
using PennieWait.Application.Interfaces.Payment;
using PennieWait.Infrastructure.ExternalAPI;
using PennieWait.Infrastructure.Payment.Monnify;
namespace PennieWait.Infrastructure.Payment.Monnify;

public sealed partial class MonnifyService(
    IOptions<MonnifySettings> options,
    IExternalApiClient externalApiClient,
    IOptions<ExternalApiSettings> externalApiSettings)
    : IMonnifyService
{
    private readonly MonnifySettings _settings = options.Value;
    private readonly IExternalApiClient _externalApiClient = externalApiClient;
    private readonly ExternalApiSettings _externalApiSettings = externalApiSettings.Value;
}
