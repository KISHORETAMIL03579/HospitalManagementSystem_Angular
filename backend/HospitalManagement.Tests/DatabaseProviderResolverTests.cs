using HospitalManagement.Infrastructure.Persistence;
using Microsoft.Extensions.Configuration;

namespace HospitalManagement.Tests;

public class DatabaseProviderResolverTests
{
    [Fact]
    public void ResolveConfigured_PrefersPostgreSqlWhenBothProvidersAreConfiguredForAuto()
    {
        var configuration = CreateConfiguration(new Dictionary<string, string?>
        {
            ["DatabaseProvider"] = "Auto",
            ["ConnectionStrings:PostgreSqlConnection"] = "Host=postgres;Database=HMS;Username=postgres",
            ["ConnectionStrings:SqlServerConnection"] = "Server=sqlserver;Database=HMS;Trusted_Connection=True"
        });

        var selection = DatabaseProviderResolver.ResolveConfigured(configuration);

        Assert.Equal(DatabaseProviderKind.PostgreSql, selection.Provider);
        Assert.Equal("Host=postgres;Database=HMS;Username=postgres", selection.ConnectionString);
    }

    [Fact]
    public void ResolveConfigured_UsesSqlServerWhenItIsTheOnlyConfiguredProvider()
    {
        const string connectionString = "Server=sqlserver;Database=HMS;Trusted_Connection=True";
        var configuration = CreateConfiguration(new Dictionary<string, string?>
        {
            ["ConnectionStrings:SqlServerConnection"] = connectionString
        });

        var selection = DatabaseProviderResolver.ResolveConfigured(configuration);

        Assert.Equal(DatabaseProviderKind.SqlServer, selection.Provider);
        Assert.Equal(connectionString, selection.ConnectionString);
    }

    [Fact]
    public void ResolveConfigured_RespectsExplicitSqlServerSelection()
    {
        const string connectionString = "Server=sqlserver;Database=HMS;Trusted_Connection=True";
        var configuration = CreateConfiguration(new Dictionary<string, string?>
        {
            ["DatabaseProvider"] = "SqlServer",
            ["ConnectionStrings:PostgreSqlConnection"] = "Host=postgres;Database=HMS;Username=postgres",
            ["ConnectionStrings:SqlServerConnection"] = connectionString
        });

        var selection = DatabaseProviderResolver.ResolveConfigured(configuration);

        Assert.Equal(DatabaseProviderKind.SqlServer, selection.Provider);
        Assert.Equal(connectionString, selection.ConnectionString);
    }

    [Fact]
    public void ResolveConfigured_AcceptsSmssAsSqlServerAlias()
    {
        const string connectionString = "Server=sqlserver;Database=HMS;Trusted_Connection=True";
        var configuration = CreateConfiguration(new Dictionary<string, string?>
        {
            ["DatabaseProvider"] = "SMSS",
            ["ConnectionStrings:SqlServerConnection"] = connectionString
        });

        var selection = DatabaseProviderResolver.ResolveConfigured(configuration);

        Assert.Equal(DatabaseProviderKind.SqlServer, selection.Provider);
        Assert.Equal(connectionString, selection.ConnectionString);
    }

    private static IConfiguration CreateConfiguration(IDictionary<string, string?> settings) =>
        new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
}
