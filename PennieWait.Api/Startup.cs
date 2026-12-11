using System.Net;
using System.Text.Json;
using System.Text.Json.Serialization;
using Hangfire;
using PennieWait.Api.Configurations;
using PennieWait.Api.Middlewares;
using PennieWait.Api.Security;
using PennieWait.Shared.Common;
using Microsoft.AspNetCore.Mvc;
using Microsoft.OpenApi;
using PennieWait.Application;
using PennieWait.Infrastructure;
using PennieWait.Infrastructure.Jobs;
using PennieWait.Api.RateLimiting;
using PennieWait.Api.HealthChecks;
using PennieWait.Application.Helpers;
using PennieWait.Shared.Common.Results;
using PennieWait.Infrastructure.Jobs.CircleJob;
using PennieWait.Infrastructure.Jobs.ScheduleJob;
using PennieWait.Infrastructure.Jobs.TruteesJob;
using Asp.Versioning;
using System.Reflection;
namespace PennieWait.Api;

public class Startup(IConfiguration configuration, IWebHostEnvironment environment)
{
    private readonly IConfiguration _configuration = configuration;
    private readonly IWebHostEnvironment _environment = environment;


    // Register services
    public void ConfigureServices(IServiceCollection services)
    {
        // Controllers
        services.AddControllers(options =>
            {
                options.Filters.Add<ApiVersionResultFilter>();
            })
            .AddJsonOptions(options =>
            {
                options.JsonSerializerOptions.PropertyNameCaseInsensitive = true;
                options.JsonSerializerOptions.Converters.Add(
                    new FriendlyEnumJsonConverterFactory());
                options.JsonSerializerOptions.Converters.Add(
                    new NigeriaDateTimeOffsetJsonConverter());
            });

        services.AddHealthChecks()
            .AddCheck<BackendReadinessHealthCheck>(
                "backend-readiness",
                tags: ["ready"]);

        // CQRS (MediatR)
        services.AddMediatR(cfg =>
        {
            cfg.RegisterServicesFromAssembly(
                typeof(AssemblyReference).Assembly
            );
            cfg.AddOpenBehavior(
                typeof(Application.Behaviors.RequestValidationBehavior<,>));
        });

        // Model Behaviour setting

        services.Configure<ApiBehaviorOptions>(options =>
        {
            options.InvalidModelStateResponseFactory = context =>
            {
                var modelErrors = context.ModelState.Values
                    .SelectMany(x => x.Errors)
                    .ToArray();

                var jsonErrors = modelErrors
                    .Where(x => FindJsonException(x.Exception) is not null)
                    .Select(x => FindJsonException(x.Exception)!.Message)
                    .Where(x => !string.IsNullOrWhiteSpace(x));

                var errors = modelErrors
                    .Where(x => FindJsonException(x.Exception) is null)
                    .Select(x => string.IsNullOrWhiteSpace(x.ErrorMessage)
                        ? x.Exception?.Message
                        : x.ErrorMessage)
                    .Where(x => !string.IsNullOrWhiteSpace(x));

                var errorMessages = jsonErrors.Any()
                    ? jsonErrors
                    : errors;

                var result = new BaseResult(
                    statusCode: HttpStatusCode.BadRequest,
                    message: string.Join(" | ", errorMessages)
                );

                return new ObjectResult(result)
                {
                    StatusCode = 400
                };
            };
        });

        var origins = (_configuration["Cors:AllowedOrigins"] ?? "")
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        services.AddCors(options =>
        {
            options.AddPolicy("AllowSpecificOrigin",
                policy =>
                {
                    policy.WithOrigins(origins)
                        .AllowAnyHeader()
                        .AllowAnyMethod()
                        .AllowCredentials();
                });

            options.AddPolicy("AllowAllDev",
                policy =>
                {
                    policy.AllowAnyOrigin()
                        .AllowAnyMethod()
                        .AllowAnyHeader();
                });
        });


        services.AddAppRateLimiting();

        services.AddApiVersioning(options =>
        {
            options.DefaultApiVersion = new ApiVersion(1, 0);
            options.AssumeDefaultVersionWhenUnspecified = true;
            options.ReportApiVersions = true; 
        })
        .AddMvc()
        .AddApiExplorer(options =>
        {
            options.GroupNameFormat = "'v'VVV";
            options.SubstituteApiVersionInUrl = true;
        });

        // Swagger
        services.AddEndpointsApiExplorer();

        services.AddSwaggerGen(options =>
        {
            options.SwaggerDoc("v1", new OpenApiInfo
            {
                Title = "PennieWait API",
                Version = "v1",
                Description = "PennieWait Fintech Platform API",

                Contact = new OpenApiContact
                {
                    Name = "PennieWait Engineering Team",
                    Email = "engineering@penniewait.com"
                },

                License = new OpenApiLicense
                {
                    Name = "Internal Use"
                }
            });
            if (_environment.IsDevelopment())
            {
                options.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
                {
                    Name = "Authorization",
                    Type = SecuritySchemeType.Http,
                    Scheme = "bearer",
                    BearerFormat = "JWT",
                    In = ParameterLocation.Header,
                    Description = "Enter JWT Token. Example: eyJhbGciOiJIUzI1NiIs..."
                });

                options.AddSecurityDefinition("X-Platform", new OpenApiSecurityScheme
                {
                    Name = "X-Platform",
                    Type = SecuritySchemeType.ApiKey,
                    In = ParameterLocation.Header,
                    Description = "Required platform identifier. Allowed values: Web, Mobile, Swagger"
                });

                options.AddSecurityRequirement(document => new OpenApiSecurityRequirement
                {
                    [new OpenApiSecuritySchemeReference("Bearer", document)] = [],
                    [new OpenApiSecuritySchemeReference("X-Platform", document)] = []
                });
            }


            options.SwaggerDoc("v2", new OpenApiInfo
            {
                Title = "PennieWait API",
                Version = "v2",
                Description = "PennieWait Fintech Platform API V2"
            });


            options.SwaggerDoc("v3", new OpenApiInfo
            {
                Title = "PennieWait API",
                Version = "v3",
                Description = "PennieWait Fintech Platform API V3"
            });

            options.SwaggerDoc("admin", new OpenApiInfo
            {
                Title       = "PennieWait API - Admin",
                Version     = "admin",
                Description = "PennieWait Fintech Platform — Admin endpoints"
            });

            options.CustomSchemaIds(type =>
            {
                var fullName = type.FullName ?? type.Name;
                return fullName
                    .Replace("+", "_")
                    .Replace("`", "_")
                    .Replace("[", "_")
                    .Replace("]", "")
                    .Replace(",", "_")
                    .Replace(" ", "_");
            });

            var xmlFilename = $"{Assembly.GetExecutingAssembly().GetName().Name}.xml";
            var xmlPath = Path.Combine(AppContext.BaseDirectory, xmlFilename);
            options.IncludeXmlComments(xmlPath);

        });


        // Later add:
        services.AddScoped<IPinDecryptionService, RsaPinDecryptionService>();
        services.AddInfrastructure(_configuration);
        services.Configure<SwaggerSettings>(
            _configuration.GetSection(SwaggerSettings.SectionName));
        services.Configure<HangfireSettings>(
            _configuration.GetSection(HangfireSettings.SectionName));
        services.Configure<TrusteeOptions>(
            _configuration.GetSection(TrusteeOptions.SectionName));
        services.Configure<CircleOptions>(
            _configuration.GetSection(CircleOptions.SectionName));

        services.AddDataProtection();
    }



    // Configure middleware pipeline
    public void Configure(WebApplication app)
    {
        var recurringJobManager = app.Services
            .GetRequiredService<IRecurringJobManager>();

        // recurringJobManager.AddOrUpdate<ProcessScheduledReleasesJob>(
        //     "process-scheduled-releases",
        //     job => job.ExecuteAsync(CancellationToken.None),
        //     Cron.MinuteInterval(1));

        // recurringJobManager.AddOrUpdate<ProcessPayoutsJob>(
        //     "process-releases-payouts",
        //     job => job.ExecuteAsync(CancellationToken.None),
        //     Cron.MinuteInterval(1));

        // recurringJobManager.AddOrUpdate<ProcessPendingProcessingTransactions>(
        //     "process-pending-processing-transactions",
        //     job => job.ExecuteAsync(CancellationToken.None),
        //     Cron.MinuteInterval(1));

        // recurringJobManager.AddOrUpdate<ExpirePendingTrusteesJob>(
        //     "expire-pending-trustees",
        //     job => job.ExecuteAsync(CancellationToken.None),
        //     Cron.HourInterval(2));

        // recurringJobManager.AddOrUpdate<ExpireReleaseRequestsJob>(
        //     "expire-release-requests",
        //     job => job.ExecuteAsync(CancellationToken.None),
        //     Cron.MinuteInterval(1));

        // recurringJobManager.AddOrUpdate<CirclePayoutJob>(
        //     "process-circle-payouts",
        //     job => job.ProcessDuePayoutsAsync(CancellationToken.None),
        //     Cron.MinuteInterval(1));

        // ─────────────────────────────────────────────────────────────
        // 1. Exception handler FIRST — catches exceptions from every
        //    middleware registered below it.
        // ─────────────────────────────────────────────────────────────
        app.UseMiddleware<ExceptionHandlingMiddleware>();

        app.UseCors("AllowSpecificOrigin");

        
        app.UseMiddleware<PlatformValidationMiddleware>();

        // ─────────────────────────────────────────────────────────────
        // 2. HTTPS redirect early in prod — before any content is served.
        // ─────────────────────────────────────────────────────────────
        if (!app.Environment.IsDevelopment())
        {
            app.UseHttpsRedirection();
        }

        // ─────────────────────────────────────────────────────────────
        // 3. CORS — must run before endpoints it protects.
        // ─────────────────────────────────────────────────────────────
        

        // ─────────────────────────────────────────────────────────────
        // 4. Swagger — gated by basic auth via SwaggerAuthMiddleware.
        // ─────────────────────────────────────────────────────────────
        app.UseMiddleware<SwaggerAuthMiddleware>();

        app.UseSwagger();

        app.UseSwaggerUI(options =>
        {
            options.DisplayRequestDuration();

            options.EnablePersistAuthorization();

            options.SwaggerEndpoint(
                "/swagger/v1/swagger.json",
                "PennieWait API v1");


            options.SwaggerEndpoint(
                "/swagger/v2/swagger.json",
                "PennieWait API v2");


            options.SwaggerEndpoint(
                "/swagger/v3/swagger.json",
                "PennieWait API v3");

            options.SwaggerEndpoint(
                "/swagger/admin/swagger.json",
                "PennieWait API Admin");


            options.DocumentTitle =
                "PennieWait API Documentation";
        });
        

        // ─────────────────────────────────────────────────────────────
        // 5. Auth pipeline — MUST run before Hangfire dashboard so the
        //    User is populated from the JWT cookie when the role filter
        //    inside HangfireDashboardAuthorizationFilter checks it.
        // ─────────────────────────────────────────────────────────────
        app.UseAuthentication();

        app.UseAuthorization();

        app.UseRateLimiter();

        // ─────────────────────────────────────────────────────────────
        // 6. Hangfire — basic-auth gate, then dashboard with the
        //    JWT role filter (SuperAdmin).
        // ─────────────────────────────────────────────────────────────
        app.UseMiddleware<HangfireAuthMiddleware>();

        app.UseHangfireDashboard("/hangfire"); // new DashboardOptions
        // {
        //     Authorization = new[]
        //     {
        //         new HangfireDashboardAuthorizationFilter()
        //     },
        //     // Optional: make the dashboard read-only in production
        //     // (no Requeue / Delete / Trigger buttons — safer for fintech)
        //     // IsReadOnlyFunc = _ => !app.Environment.IsDevelopment()
        // });

        // ─────────────────────────────────────────────────────────────
        // 7. Static files and controllers.
        // ─────────────────────────────────────────────────────────────
        app.UseStaticFiles();

        app.MapHealthChecks("/health/live");

        app.MapHealthChecks("/health/ready", new Microsoft.AspNetCore.Diagnostics.HealthChecks.HealthCheckOptions
        {
            Predicate = check => check.Tags.Contains("ready")
        });

        app.MapControllers();
    }

    private static JsonException? FindJsonException(Exception? exception)
    {
        for (var current = exception; current is not null; current = current.InnerException)
        {
            if (current is JsonException jsonException)
                return jsonException;
        }

        return null;
    }

    private sealed class NigeriaDateTimeOffsetJsonConverter : JsonConverter<DateTimeOffset>
    {
        private static readonly TimeSpan NigeriaOffset = TimeSpan.FromHours(1);

        public override DateTimeOffset Read(
            ref Utf8JsonReader reader,
            Type typeToConvert,
            JsonSerializerOptions options)
            => reader.GetDateTimeOffset();

        public override void Write(
            Utf8JsonWriter writer,
            DateTimeOffset value,
            JsonSerializerOptions options)
            => writer.WriteStringValue(value.ToOffset(NigeriaOffset));
    }

    private sealed class FriendlyEnumJsonConverterFactory : JsonConverterFactory
    {
        public override bool CanConvert(Type typeToConvert)
            => typeToConvert.IsEnum;

        public override JsonConverter CreateConverter(
            Type typeToConvert,
            JsonSerializerOptions options)
        {
            var enumConverter = new JsonStringEnumConverter(
                    JsonNamingPolicy.CamelCase,
                    allowIntegerValues: false)
                .CreateConverter(typeToConvert, options);

            var converterType = typeof(FriendlyEnumJsonConverter<>)
                .MakeGenericType(typeToConvert);

            return (JsonConverter)Activator.CreateInstance(converterType, enumConverter)!;
        }
    }

    private sealed class FriendlyEnumJsonConverter<TEnum> : JsonConverter<TEnum>
        where TEnum : struct, Enum
    {
        private readonly JsonConverter<TEnum> _innerConverter;

        public FriendlyEnumJsonConverter(JsonConverter<TEnum> innerConverter)
        {
            _innerConverter = innerConverter;
        }

        public override TEnum Read(
            ref Utf8JsonReader reader,
            Type typeToConvert,
            JsonSerializerOptions options)
        {
            try
            {
                return _innerConverter.Read(ref reader, typeToConvert, options);
            }
            catch (JsonException exception)
            {
                var validValues = Enum.GetNames(typeof(TEnum))
                    .Select(JsonNamingPolicy.CamelCase.ConvertName);
                var enumName = JsonNamingPolicy.CamelCase.ConvertName(typeof(TEnum).Name);

                throw new JsonException(
                    $"Invalid value for {enumName}.",
                    exception);
            }
        }

        public override void Write(
            Utf8JsonWriter writer,
            TEnum value,
            JsonSerializerOptions options)
            => _innerConverter.Write(writer, value, options);
    }
}