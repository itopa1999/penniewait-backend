using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Configuration;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using PennieWait.Application.Interfaces.Caching;
using PennieWait.Application.Interfaces.Payment;
using PennieWait.Domain.Entities;
using PennieWait.Infrastructure.Identity;
using PennieWait.Infrastructure.Persistence;
using PennieWait.Infrastructure.Persistence.Seeding;
using PennieWait.Shared.Constants;

namespace PennieWait.Tests.Admin;

public sealed class DatabaseSeederTests : BaseTest
{
    private readonly Mock<IBankService> _bankService = new();
    private readonly Mock<ICacheService> _cacheService = new();

    private (
        DatabaseSeeder Seeder,
        UserManager<ApplicationUser> UserManager,
        RoleManager<IdentityRole<long>> RoleManager)
        BuildSeeder()
    {
        var services = new ServiceCollection();

        services.AddScoped<ApplicationDbContext>(_ => Context);

        services
            .AddIdentityCore<ApplicationUser>(options =>
            {
                options.Password.RequiredLength = 1;
                options.Password.RequireDigit = false;
                options.Password.RequireLowercase = false;
                options.Password.RequireUppercase = false;
                options.Password.RequireNonAlphanumeric = false;
                options.User.RequireUniqueEmail = false;
                options.Lockout.AllowedForNewUsers = false;
            })
            .AddRoles<IdentityRole<long>>()
            .AddEntityFrameworkStores<ApplicationDbContext>();

        var provider = services.BuildServiceProvider();
        var scope = provider.CreateScope();

        var userManager = scope.ServiceProvider
            .GetRequiredService<UserManager<ApplicationUser>>();

        var roleManager = scope.ServiceProvider
            .GetRequiredService<RoleManager<IdentityRole<long>>>();

        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Seed:SuperAdmin:Email"] = "admin@penniewait.com",
                ["Seed:SuperAdmin:FirstName"] = "PennieWait",
                ["Seed:SuperAdmin:LastName"] = "Admin",
                ["Seed:SuperAdmin:Password"] = "AdminPass123!",
                ["Seed:SuperAdmin:PhoneNumber"] = "+234800000001",
            })
            .Build();
        var environment = Mock.Of<IHostEnvironment>(x =>
            x.EnvironmentName == Environments.Development);

        var seeder = new DatabaseSeeder(
            Context,
            userManager,
            roleManager,
            configuration,
            environment,
            _bankService.Object,
            _cacheService.Object,
            NullLogger<DatabaseSeeder>.Instance);

        return (seeder, userManager, roleManager);
    }

    private void SetupBankRefreshInsertsBanks(
        string name = "Seeded Bank",
        string code = "001")
    {
        _bankService
            .Setup(x => x.RefreshBanksAsync(It.IsAny<CancellationToken>()))
            .Returns(async (CancellationToken ct) =>
            {
                Context.Banks.Add(new Bank
                {
                    Name = name,
                    Code = code,
                    IsActive = true,
                });
                await Context.SaveChangesAsync(ct);
            });
    }

    // ─── Full SeedAsync ───────────────────────────────

    [Fact]
    public async Task SeedAsync_OnFreshDatabase_SeedsEverything()
    {
        var (seeder, userManager, _) = BuildSeeder();
        SetupBankRefreshInsertsBanks();

        await seeder.SeedAsync();

        Assert.True(await Context.WalletCategories.AnyAsync());
        Assert.True(await Context.FeatureFlags.AnyAsync());
        Assert.True(await Context.WalletTemplates.AnyAsync());
        Assert.True(await Context.Banks.AnyAsync());

        var admin = await userManager.FindByEmailAsync("admin@penniewait.com");
        Assert.NotNull(admin);

        _bankService.Verify(
            x => x.RefreshBanksAsync(It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task SeedAsync_IsIdempotent_WhenCalledTwice()
    {
        var (seeder, _, _) = BuildSeeder();
        SetupBankRefreshInsertsBanks();

        await seeder.SeedAsync();

        var categoriesAfterFirst = await Context.WalletCategories.CountAsync();
        var flagsAfterFirst = await Context.FeatureFlags.CountAsync();
        var templatesAfterFirst = await Context.WalletTemplates.CountAsync();
        var banksAfterFirst = await Context.Banks.CountAsync();

        await seeder.SeedAsync();

        Assert.Equal(categoriesAfterFirst, await Context.WalletCategories.CountAsync());
        Assert.Equal(flagsAfterFirst, await Context.FeatureFlags.CountAsync());
        Assert.Equal(templatesAfterFirst, await Context.WalletTemplates.CountAsync());
        Assert.Equal(banksAfterFirst, await Context.Banks.CountAsync());

        // Second pass sees banks already present → does not refresh.
        _bankService.Verify(
            x => x.RefreshBanksAsync(It.IsAny<CancellationToken>()),
            Times.Once);
    }

    // ─── Wallet categories ────────────────────────────

    [Fact]
    public async Task SeedAsync_InsertsDefaultWalletCategories()
    {
        var (seeder, _, _) = BuildSeeder();

        await seeder.SeedAsync();

        var expected = DefaultWalletCategories.Create().Count;
        Assert.Equal(expected, await Context.WalletCategories.CountAsync());
    }

    // ─── Feature flags ────────────────────────────────

    [Fact]
    public async Task SeedAsync_InsertsDefaultFeatureFlags()
    {
        var (seeder, _, _) = BuildSeeder();

        await seeder.SeedAsync();

        var expected = DefaultFeatureFlags.Create().Count;
        Assert.Equal(expected, await Context.FeatureFlags.CountAsync());
    }

    // ─── Wallet templates ─────────────────────────────

    [Fact]
    public async Task SeedAsync_InsertsDefaultWalletTemplates()
    {
        var (seeder, _, _) = BuildSeeder();

        await seeder.SeedAsync();

        var expected = DefaultWalletTemplates.Create().Count;
        Assert.Equal(expected, await Context.WalletTemplates.CountAsync());
    }

    // ─── Admin user ───────────────────────────────────

    [Fact]
    public async Task SeedAsync_CreatesAdminWithExpectedIdentity()
    {
        var (seeder, userManager, _) = BuildSeeder();

        await seeder.SeedAsync();

        var admin = await userManager.FindByEmailAsync("admin@penniewait.com");

        Assert.NotNull(admin);
        Assert.Equal("admin@penniewait.com", admin!.Email);
        var details = await Context.UserDetails.SingleAsync(x => x.UserId == admin.Id);
        Assert.Equal("AD000001", details.PublicId);
        Assert.Equal("PennieWait", details.FirstName);
        Assert.Equal("Admin", details.LastName);
    }

    [Fact]
    public async Task SeedAsync_AdminHasBothSuperAdminAndAdminRoles()
    {
        var (seeder, userManager, _) = BuildSeeder();

        await seeder.SeedAsync();

        var admin = await userManager.FindByEmailAsync("admin@penniewait.com");
        var roles = await userManager.GetRolesAsync(admin!);

        Assert.Contains(Roles.SuperAdmin, roles);
        Assert.Contains(Roles.Admin, roles);
    }

    [Fact]
    public async Task SeedAsync_AdminHasConfiguredPassword()
    {
        var (seeder, userManager, _) = BuildSeeder();

        await seeder.SeedAsync();

        var admin = await userManager.FindByEmailAsync("admin@penniewait.com");

        Assert.True(await userManager.CheckPasswordAsync(admin!, "AdminPass123!"));
    }

    [Fact]
    public async Task SeedAsync_AdminIsEmailAndPhoneVerified()
    {
        var (seeder, userManager, _) = BuildSeeder();

        await seeder.SeedAsync();

        var admin = await userManager.FindByEmailAsync("admin@penniewait.com");

        Assert.True(admin!.EmailConfirmed);
        Assert.True(admin.PhoneNumberConfirmed);
    }

    [Fact]
    public async Task SeedAsync_AdminStartsWithZeroBalance()
    {
        var (seeder, userManager, _) = BuildSeeder();

        await seeder.SeedAsync();

        var admin = await userManager.FindByEmailAsync("admin@penniewait.com");

        var details = await Context.UserDetails.SingleAsync(x => x.UserId == admin!.Id);
        Assert.Equal(0m, details.Balance.ToDecimal());
    }

    [Fact]
    public async Task SeedAsync_WhenAdminAlreadyExists_DoesNotDuplicate()
    {
        var (seeder, userManager, _) = BuildSeeder();

        await seeder.SeedAsync();
        var firstAdmin = await userManager.FindByEmailAsync("admin@penniewait.com");

        await seeder.SeedAsync();

        var usersWithEmail = await Context.UserDetails
            .Where(u => u.Email == "admin@penniewait.com")
            .ToListAsync();

        Assert.Single(usersWithEmail);
        Assert.Equal(firstAdmin!.Id, usersWithEmail[0].UserId);
    }

    [Fact]
    public async Task SeedAsync_EnsuresAllRolesExist()
    {
        var (seeder, _, roleManager) = BuildSeeder();

        await seeder.SeedAsync();

        Assert.True(await roleManager.RoleExistsAsync(Roles.SuperAdmin));
        Assert.True(await roleManager.RoleExistsAsync(Roles.Admin));
        Assert.True(await roleManager.RoleExistsAsync(Roles.Customer));
        Assert.True(await roleManager.RoleExistsAsync(Roles.SupportAgent));
    }

    [Fact]
    public async Task SeedAsync_WhenAdminExists_StillEnsuresRolesExist()
    {
        var (seeder, _, roleManager) = BuildSeeder();

        await seeder.SeedAsync();
        await seeder.SeedAsync();

        Assert.True(await roleManager.RoleExistsAsync(Roles.SuperAdmin));
        Assert.True(await roleManager.RoleExistsAsync(Roles.Admin));
    }

    // ─── Banks ────────────────────────────────────────

    [Fact]
    public async Task SeedAsync_WithNoBanks_CallsRefresh()
    {
        var (seeder, _, _) = BuildSeeder();
        SetupBankRefreshInsertsBanks();

        await seeder.SeedAsync();

        _bankService.Verify(
            x => x.RefreshBanksAsync(It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task SeedAsync_WithExistingBanks_SkipsRefresh()
    {
        var (seeder, _, _) = BuildSeeder();

        Context.Banks.Add(new Bank
        {
            Name = "Test Bank",
            Code = "999",
            IsActive = true,
        });
        await Context.SaveChangesAsync();

        await seeder.SeedAsync();

        _bankService.Verify(
            x => x.RefreshBanksAsync(It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task SeedAsync_WhenBankRefreshThrows_DoesNotRethrow()
    {
        var (seeder, _, _) = BuildSeeder();

        _bankService
            .Setup(x => x.RefreshBanksAsync(It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("Simulated bank API failure"));

        await seeder.SeedAsync();
    }

    [Fact]
    public async Task SeedAsync_WhenBankRefreshThrows_StillSeedsEverythingElse()
    {
        var (seeder, userManager, _) = BuildSeeder();

        _bankService
            .Setup(x => x.RefreshBanksAsync(It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("Simulated bank API failure"));

        await seeder.SeedAsync();

        Assert.True(await Context.WalletCategories.AnyAsync());
        Assert.True(await Context.FeatureFlags.AnyAsync());
        Assert.True(await Context.WalletTemplates.AnyAsync());

        var admin = await userManager.FindByEmailAsync("admin@penniewait.com");
        Assert.NotNull(admin);
    }

    [Fact]
    public async Task SeedAsync_WhenBankRefreshReturnsNoBanks_DoesNotThrow()
    {
        var (seeder, _, _) = BuildSeeder();

        // Mock does nothing — mimics the real service returning early on empty provider response.
        await seeder.SeedAsync();

        Assert.False(await Context.Banks.AnyAsync());
    }
}
