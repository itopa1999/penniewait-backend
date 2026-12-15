using OtpNet;
using PennieWait.Application.Interfaces.Security;

namespace PennieWait.Infrastructure.Security;

public sealed class TotpService : ITotpService
{
    private const string Issuer = "PennieWait";

    public string GenerateSecret()
    {
        var secretBytes = KeyGeneration.GenerateRandomKey(20);

        return Base32Encoding.ToString(secretBytes);
    }

    public string GenerateOtpAuthUri(
        string userPublicId,
        string secret)
    {
        var issuer = Uri.EscapeDataString(Issuer);
        var account = Uri.EscapeDataString(userPublicId);

        return
            $"otpauth://totp/{issuer}:{account}" +
            $"?secret={secret}" +
            $"&issuer={issuer}" +
            "&algorithm=SHA1" +
            "&digits=6" +
            "&period=30";
    }

    public bool VerifyCode(
        string secret,
        string code)
    {
        if (string.IsNullOrWhiteSpace(code) ||
            code.Length != 6 ||
            !code.All(char.IsDigit))
        {
            return false;
        }

        var secretBytes = Base32Encoding.ToBytes(secret);

        var totp = new Totp(secretBytes);

        return totp.VerifyTotp(
            code,
            out _,
            new VerificationWindow(previous: 1, future: 1));
    }
}