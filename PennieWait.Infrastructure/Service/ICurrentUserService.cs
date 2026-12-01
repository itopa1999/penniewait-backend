namespace PennieWait.Infrastructure.Service;

public interface ICurrentUserService
{
    long? UserId { get; }
}