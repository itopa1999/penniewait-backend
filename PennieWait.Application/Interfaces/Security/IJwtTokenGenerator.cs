
namespace PennieWait.Application.Interfaces.Security
{
    public interface IJwtTokenGenerator
    {
        int AccessTokenExpiryMinutes { get; }

        string GenerateToken(
            long userId,
            string userPublicId,
            string firstName,
            string otherNames,
            string lastName,
            string email,
            string phoneNumber,
            decimal balance,
            string fullName,
            IList<string> roles);
    }
}