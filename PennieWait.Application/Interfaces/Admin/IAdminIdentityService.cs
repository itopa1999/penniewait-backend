using PennieWait.Domain.Enums;
namespace PennieWait.Application.Interfaces.Admin;

public interface IAdminIdentityService
{
    Task<(IReadOnlyList<AdminUserListDto> Items, int TotalCount)> GetFilteredUsersAsync(
        string? search = null,
        OnboardingStage? onboardingStage = null,
        UserAccountStatus? accountStatus = null,
        int page = 1,
        int pageSize = 20,
        CancellationToken cancellationToken = default);


    Task<UserDetailsDto?> GetByPublicIdAsync(
        string publicId,
        CancellationToken cancellationToken = default);
}