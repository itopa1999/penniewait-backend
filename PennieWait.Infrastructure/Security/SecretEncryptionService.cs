
using Microsoft.AspNetCore.DataProtection;
using PennieWait.Application.Interfaces.Security;

namespace PennieWait.Infrastructure.Security;

public sealed class SecretEncryptionService : ISecretEncryptionService
{
    private readonly IDataProtector _protector;

    public SecretEncryptionService(IDataProtectionProvider provider)
    {
        _protector = provider.CreateProtector(
            "PennieWait.TwoFactorAuth.TotpSecret.v1");
    }

    public string Encrypt(string plainText)
        => _protector.Protect(plainText);

    public string Decrypt(string encryptedText)
        => _protector.Unprotect(encryptedText);
}