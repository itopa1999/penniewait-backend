using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Hangfire;
using Hangfire.PostgreSql;
using PennieWait.Application.Interfaces.Caching;
using PennieWait.Application.Interfaces.Payment;
using PennieWait.Application.Interfaces.Persistence;
using PennieWait.Application.Interfaces.Security;
using PennieWait.Application.Interfaces.Service;
using PennieWait.Infrastructure.Authentication.Jwt;
using PennieWait.Infrastructure.Caching;
using PennieWait.Infrastructure.Identity;
using PennieWait.Infrastructure.Notification.Email;
using PennieWait.Infrastructure.Payment;
using PennieWait.Infrastructure.Payment.Flutterwave;
using PennieWait.Infrastructure.Payment.Monnify;
using PennieWait.Infrastructure.Payment.Paystack;
using PennieWait.Infrastructure.Persistence;
using PennieWait.Infrastructure.Security;
using PennieWait.Infrastructure.Service;
using StackExchange.Redis;
using PennieWait.Infrastructure.ExternalAPI;
using PennieWait.Application.ExternalAPI;
using PennieWait.Infrastructure.Persistence.Seeding;
using PennieWait.Application.Interfaces.Admin;
using PennieWait.Infrastructure.AdminServices;

namespace PennieWait.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        services.AddIdentityServices(configuration);
        services.AddJwtAuthentication(configuration);
        services.AddPaymentServices(configuration);

        var postgresConnectionString = configuration.GetConnectionString("Postgres")
            ?? throw new InvalidOperationException("Postgres connection string is missing.");

        services.AddHangfire(configuration => configuration
            .SetDataCompatibilityLevel(CompatibilityLevel.Version_180)
            .UseSimpleAssemblyNameTypeSerializer()
            .UseRecommendedSerializerSettings()
            .UsePostgreSqlStorage(
                options => options.UseNpgsqlConnection(postgresConnectionString),
                new PostgreSqlStorageOptions()));

        services.AddHangfireServer();

        var hmacKey = configuration["Security:HmacKey"]
            ?? throw new InvalidOperationException("HMAC Key is missing.");
        
        // Redis
        var redisConnectionString = configuration["Redis:URL"]
            ?? throw new InvalidOperationException(
                "Redis connection string is missing.");

        var redisOptions = ConfigurationOptions.Parse(
            redisConnectionString);

        redisOptions.AbortOnConnectFail = false;
        redisOptions.ConnectTimeout = 1000;
        redisOptions.SyncTimeout = 1000;
        redisOptions.AsyncTimeout = 1000;
        redisOptions.ConnectRetry = 1;
        redisOptions.ClientName = "PENNIEWAIT-API";

        services.AddSingleton<IConnectionMultiplexer>(
            _ => ConnectionMultiplexer.Connect(redisOptions));
        services.AddScoped<ICacheService, RedisCacheService>();

        services.AddHttpContextAccessor();

        services.AddScoped<IUnitOfWork, UnitOfWork>();
        services.AddScoped<IOtpService, OtpService>();
        services.AddScoped<ITransactionPinAttemptStore, RedisTransactionPinAttemptStore>();
        services.AddScoped<ITransactionPinService, TransactionPinService>();
        services.AddScoped<ISchedulePreviewService, SchedulePreviewService>();
        services.AddScoped<IWalletRuleService, WalletRuleService>();
        services.AddScoped<IWalletRuleValidator, WalletRuleValidator>();
        services.AddScoped<IPaystackService, PaystackService>();
        services.AddScoped<IMonnifyService, MonnifyService>();
        services.AddScoped<IFlutterwaveService, FlutterwaveService>();
        services.AddScoped<IFeatureFlagService, FeatureFlagService>();
        services.AddScoped<IBankService, BankService>();
        services.AddScoped<IRenewalService, RenewalService>();
        services.AddScoped<IPinChallenge, PinChallengeService>();
        services.AddScoped<ISavingsCircleService, SavingsCircleService>();
        services.AddNotificationServices(configuration);
        services.AddSingleton<TemplateRenderer>();
        services.AddSingleton(new SensitiveIdentifierHasher(hmacKey));


        // ADMIN DEPENDENCY INJECTION
        services.AddScoped<IAdminIdentityService, AdminIdentityService>();

        services.Configure<ExternalApiSettings>(
            configuration.GetSection(ExternalApiSettings.SectionName));

        services.AddHttpClient<IExternalApiClient, ExternalApiClient>();
        services.AddScoped<ICurrentUserService, CurrentUserService>();

        services.AddScoped<DatabaseSeeder>();

        return services;
    }
}