namespace PennieWait.Application.Interfaces.Security;

public interface ITotpService
{
    string GenerateSecret();

    string GenerateOtpAuthUri(
        string userPublicId,
        string secret);

    bool VerifyCode(
        string secret,
        string code);
}