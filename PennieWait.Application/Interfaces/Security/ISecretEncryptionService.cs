namespace PennieWait.Application.Interfaces.Security;

public interface ISecretEncryptionService
{
    string Encrypt(string plainText);
    string Decrypt(string encryptedText);
}