using Microsoft.EntityFrameworkCore;
using PennieWait.Domain.Entities;
using PennieWait.Domain.Enums;
using PennieWait.Infrastructure.Persistence;

namespace PennieWait.Tests.BankAccountTest;

internal static class DomainUserTestHelper
{
    public static User Ensure(
        ApplicationDbContext context,
        string publicId,
        UserAccountStatus status = UserAccountStatus.Active,
        string? email = null,
        string? firstName = null)
    {
        var users = context.Set<User>();
        var user = users.IgnoreQueryFilters().FirstOrDefault(x => x.PublicId == publicId);

        if (user is null)
        {
            user = new User
            {
                PublicId = publicId,
                Email = email ?? $"{publicId}@penniewait.test",
                FirstName = firstName ?? "Test",
                LastName = "User",
                PhoneNumber = "08031234567",
            };
            users.Add(user);
        }

        user.IsDeleted = false;
        user.AccountStatus = status;
        context.SaveChanges();
        return user;
    }

    public static void MarkMissing(ApplicationDbContext context, string publicId)
    {
        var user = context.Set<User>()
            .IgnoreQueryFilters()
            .FirstOrDefault(x => x.PublicId == publicId);

        if (user is not null)
        {
            user.IsDeleted = true;
            context.SaveChanges();
        }
    }
}
