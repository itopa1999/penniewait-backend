using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using PennieWait.Application.ExternalAPI;
using PennieWait.Application.Interfaces.Notification;
using PennieWait.Shared.Logging;
namespace PennieWait.Infrastructure.Notification.SMS;

public sealed class SmsService : ISmsService
{
    private static readonly TimeSpan ExternalServiceTimeout = TimeSpan.FromSeconds(15);

    private readonly IExternalApiClient _externalApiClient;
    private readonly TermiiSettings _settings;
    private readonly ILogger<SmsService> _logger;

    public SmsService(
        IExternalApiClient externalApiClient,
        IOptions<TermiiSettings> settings,
        ILogger<SmsService> logger)
    {
        _externalApiClient = externalApiClient;
        _settings = settings.Value;
        _logger = logger;
    }

    public async Task SendOtpAsync(
        string phoneNumber,
        string otp,
        string purpose,
        CancellationToken cancellationToken = default)
    {
        using var op = OperationLogger.Start(
            _logger,
            "TermiiSendOtp",
            ("Phone", phoneNumber),
            ("Purpose", string.IsNullOrWhiteSpace(purpose) ? "(none)" : purpose));

        if (string.IsNullOrWhiteSpace(phoneNumber))
        {
            op.Warning("Phone number is empty — skipping SMS.");
            return;
        }

        if (string.IsNullOrWhiteSpace(_settings.ApiKey))
        {
            op.Error("Termii API key is not configured.");
            throw new InvalidOperationException(
                "Termii API key is missing. Configure TermiiSettings:ApiKey.");
        }

        var normalized = NormalizePhoneNumber(phoneNumber);

        if (normalized is null)
        {
            op.Warning($"Phone number '{phoneNumber}' is not a valid Nigerian number — skipping SMS.");
            return;
        }

        var message = BuildMessage(otp, purpose);

        var payload = new TermiiSendRequest
        {
            To = normalized,
            From = _settings.SenderId,
            Sms = message,
            Type = "plain",
            Channel = "dnd",
            ApiKey = _settings.ApiKey,
        };

        var endpoint = $"{_settings.BaseUrl.TrimEnd('/')}/api/sms/send";
        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(ExternalServiceTimeout);

        var result = await _externalApiClient.PostAsync<TermiiSendRequest, TermiiSendResponse>(
            endpoint,
            payload,
            headers: null,
            timeoutCts.Token);


        if (result is null || string.IsNullOrWhiteSpace(result.MessageId))
        {
            op.Error($"Termii returned an invalid response: MessageId is missing.");
            throw new InvalidOperationException(
                "Termii SMS send failed: invalid response from provider.");
        }

        if (!string.IsNullOrWhiteSpace(result.Message)
            && !result.Message.Contains("Success", StringComparison.OrdinalIgnoreCase))
        {
            op.Error($"Termii rejected the send: {result.Message}");
            throw new InvalidOperationException(
                $"Termii SMS send rejected: {result.Message}");
        }

        op.Success(
            $"SMS sent to {normalized}. " +
            $"MessageId: {result.MessageId}");
    }

    private static string BuildMessage(string otp, string purpose)
    {
        var purposeLabel = string.IsNullOrWhiteSpace(purpose)
            ? "verification"
            : purpose switch
            {
                "AccountVerification" => "account verification",
                "PasswordReset" => "password reset",
                "TransactionPin" => "transaction PIN",
                _ => "verification",
            };

        return $"Your PENNIEWAIT {purposeLabel} code is {otp}.";
    }

    private static string? NormalizePhoneNumber(string phone)
    {
        var digits = new string(phone.Where(char.IsDigit).ToArray());

        if (digits.StartsWith("234") && digits.Length == 13)
        {
            return digits;
        }

        if (digits.StartsWith('0') && digits.Length == 11)
        {
            return "234" + digits[1..];
        }

        if (!digits.StartsWith('0') && digits.Length == 10)
        {
            return "234" + digits;
        }

        return null;
    }

    private sealed class TermiiSendRequest
    {
        [JsonPropertyName("to")]
        public string To { get; set; } = string.Empty;

        [JsonPropertyName("from")]
        public string From { get; set; } = string.Empty;

        [JsonPropertyName("sms")]
        public string Sms { get; set; } = string.Empty;

        [JsonPropertyName("type")]
        public string Type { get; set; } = "plain";

        [JsonPropertyName("channel")]
        public string Channel { get; set; } = "generic";

        [JsonPropertyName("api_key")]
        public string ApiKey { get; set; } = string.Empty;
    }

    private sealed class TermiiSendResponse
    {
        [JsonPropertyName("code")]
        public string? Code { get; set; }

        [JsonPropertyName("message_id")]
        public string? MessageId { get; set; }

        [JsonPropertyName("message")]
        public string? Message { get; set; }

        [JsonPropertyName("balance")]
        public decimal? Balance { get; set; }
    }
}