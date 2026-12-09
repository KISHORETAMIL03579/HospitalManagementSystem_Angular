using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.Extensions.Configuration;

namespace HospitalManagement.Infrastructure.Persistence;

public class HospitalDbContextFactory : IDesignTimeDbContextFactory<HospitalDbContext>
{
    public HospitalDbContext CreateDbContext(string[] args)
    {
        var optionsBuilder = new DbContextOptionsBuilder<HospitalDbContext>();
        var configurationBuilder = new ConfigurationBuilder();
        var appSettingsPath = FindApiAppSettings();
        if (appSettingsPath is not null)
        {
            configurationBuilder
                .SetBasePath(Path.GetDirectoryName(appSettingsPath)!)
                .AddJsonFile(Path.GetFileName(appSettingsPath));
        }

        var configuration = configurationBuilder
            .AddEnvironmentVariables()
            .Build();
        var database = DatabaseProviderResolver.ResolveConfigured(configuration);

        if (database.Provider == DatabaseProviderKind.PostgreSql)
        {
            optionsBuilder.UseNpgsql(
                database.ConnectionString,
                npgsql => npgsql.MigrationsAssembly("HospitalManagement.PostgreSqlMigrations"));
        }
        else
        {
            optionsBuilder.UseSqlServer(
                database.ConnectionString,
                sqlServer => sqlServer.MigrationsAssembly("HospitalManagement.Infrastructure"));
        }

        return new HospitalDbContext(optionsBuilder.Options);
    }

    private static string? FindApiAppSettings()
    {
        DirectoryInfo? directory = new(Directory.GetCurrentDirectory());
        while (directory is not null)
        {
            var candidates = new[]
            {
                Path.Combine(directory.FullName, "backend", "HospitalManagement.Api", "appsettings.json"),
                Path.Combine(directory.FullName, "HospitalManagement.Api", "appsettings.json")
            };

            var appSettingsPath = candidates.FirstOrDefault(File.Exists);
            if (appSettingsPath is not null)
            {
                return appSettingsPath;
            }

            directory = directory.Parent;
        }

        return null;
    }
}

