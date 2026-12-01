namespace PennieWait.Api.Security;

public interface IPinDecryptionService
{
    string Decrypt(string encryptedPin);
}
