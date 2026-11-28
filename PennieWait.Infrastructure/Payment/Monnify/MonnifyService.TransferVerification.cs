using System.Text.Json.Serialization;
using PennieWait.Application.Interfaces.Payment;
using PennieWait.Domain.Entities;
using PennieWait.Domain.Enums;
using PennieWait.Domain.ValueObjects;
using PennieWait.Infrastructure.Payment.Monnify;
namespace PennieWait.Infrastructure.Payment.Monnify;

public sealed partial class MonnifyService
{
    public async Task<TransferResult> VerifyTransferAsync(
        string reference,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(reference))
        {
            return Failed(reference, "Reference is required.");
        }

        var token = await AuthenticateAsync(cancellationToken);
        if (string.IsNullOrWhiteSpace(token))
        {
            return Failed(reference, "Unable to authenticate with Monnify.");
        }

        var response =
            await _externalApiClient.GetAsync<MonnifyTransferResponse>(
                $"{_settings.BaseUrl.TrimEnd('/')}/api/v2/disbursements/single/summary" +
                $"?reference={Uri.EscapeDataString(reference)}",
                Bearer(token),
                cancellationToken);

        return ToTransferResult(
            response,
            reference,
            expectedAmount: null,
            "Unable to verify Monnify transfer.");
    }
}