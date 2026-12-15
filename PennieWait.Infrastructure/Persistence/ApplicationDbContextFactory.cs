
using DotNetEnv;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using PennieWait.Infrastructure.Service;

namespace PennieWait.Infrastructure.Persistence;

public sealed class ApplicationDbContextFactory
    : IDesignTimeDbContextFactory<ApplicationDbContext>
{
    public ApplicationDbContext CreateDbContext(string[] args)
    {
        var currentDirectory = Directory.GetCurrentDirectory();

        var projectRoot = Path.GetFullPath(
            Path.Combine(currentDirectory, ".."));

        var envPath = Path.Combine(projectRoot, ".env.dev");

        if (File.Exists(envPath))
        {
            Env.Load(envPath);
        }

        var connectionString =
            Environment.GetEnvironmentVariable(
                "ConnectionStrings__Postgres");

        connectionString ??=
            "Host=localhost;Database=BlueMarina_DesignTime;Username=postgres;Password=design_time";

        var optionsBuilder =
            new DbContextOptionsBuilder<ApplicationDbContext>();

        optionsBuilder.UseNpgsql(connectionString);

        return new ApplicationDbContext(
            optionsBuilder.Options,
            new DesignTimeCurrentUserService());
    }


    private sealed class DesignTimeCurrentUserService : ICurrentUserService
    {
        public long? UserId => null;
    }
}
