using PennieWait.Domain.Entities;
using PennieWait.Domain.ValueObjects;
namespace PennieWait.Application.Interfaces.Service;

public interface IWalletRuleService
{
    Task<NextWalletRelease?> GetNextReleaseAsync(
        WalletRule rule,
        DateTimeOffset after,
        CancellationToken cancellationToken = default);
}

public sealed class NextWalletRelease
{
    public DateTimeOffset ScheduledFor { get; init; }

    public Money Amount { get; init; }
}
