using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Npgsql;

namespace HospitalManagement.Infrastructure.Persistence;

public enum DatabaseProviderKind
{
    PostgreSql,
    SqlServer
}

public sealed record DatabaseProviderSelection(
    DatabaseProviderKind Provider,
    string ConnectionString,
    string? PostgreSqlFailure = null);

public static class DatabaseProviderResolver
{
    public static async Task<DatabaseProviderSelection> ResolveAsync(
        IConfiguration configuration,
        CancellationToken cancellationToken = default)
    {
        var (postgresConnection, sqlServerConnection) = GetConnectionStrings(configuration);
        var requestedProvider = configuration["DatabaseProvider"];

        if (!string.IsNullOrWhiteSpace(requestedProvider) &&
            !string.Equals(requestedProvider, "Auto", StringComparison.OrdinalIgnoreCase))
        {
            if (!TryParseProvider(requestedProvider, out var provider))
            {
                throw new InvalidOperationException(
                    "DatabaseProvider must be Auto, PostgreSql, or SqlServer.");
            }

            var connectionString = GetConnectionString(provider, postgresConnection, sqlServerConnection);
            if (connectionString is null)
            {
                throw new InvalidOperationException(
                    $"A connection string must be configured for the selected {provider} database provider.");
            }

            try
            {
                await OpenConnectionAsync(provider, connectionString, cancellationToken);
            }
            catch (Exception ex) when (IsConnectionFailure(provider, ex))
            {
                throw new InvalidOperationException(
                    $"Could not connect to the explicitly selected {provider} database: {ex.Message}",
                    ex);
            }

            return new DatabaseProviderSelection(provider, connectionString);
        }

        string? postgresFailure = null;
        if (postgresConnection is not null)
        {
            try
            {
                await OpenConnectionAsync(DatabaseProviderKind.PostgreSql, postgresConnection, cancellationToken);
                return new DatabaseProviderSelection(DatabaseProviderKind.PostgreSql, postgresConnection);
            }
            catch (Exception ex) when (IsConnectionFailure(DatabaseProviderKind.PostgreSql, ex))
            {
                postgresFailure = ex.Message;
            }
        }

        if (sqlServerConnection is not null)
        {
            try
            {
                await OpenConnectionAsync(DatabaseProviderKind.SqlServer, sqlServerConnection, cancellationToken);
                return new DatabaseProviderSelection(
                    DatabaseProviderKind.SqlServer,
                    sqlServerConnection,
                    postgresFailure);
            }
            catch (Exception ex) when (IsConnectionFailure(DatabaseProviderKind.SqlServer, ex))
            {
                throw new InvalidOperationException(
                    $"Could not connect to any configured database. PostgreSQL: {postgresFailure ?? "not configured"}; SQL Server: {ex.Message}",
                    ex);
            }
        }

        throw new InvalidOperationException(
            $"Could not connect to PostgreSQL and no SQL Server connection is configured. PostgreSQL: {postgresFailure ?? "not configured"}");
    }

    public static DatabaseProviderSelection ResolveConfigured(IConfiguration configuration)
    {
        var (postgresConnection, sqlServerConnection) = GetConnectionStrings(configuration);
        var requestedProvider = configuration["DatabaseProvider"];

        if (!string.IsNullOrWhiteSpace(requestedProvider) &&
            !string.Equals(requestedProvider, "Auto", StringComparison.OrdinalIgnoreCase))
        {
            if (!TryParseProvider(requestedProvider, out var provider))
            {
                throw new InvalidOperationException(
                    "DatabaseProvider must be Auto, PostgreSql, or SqlServer.");
            }

            var connectionString = GetConnectionString(provider, postgresConnection, sqlServerConnection)
                ?? throw new InvalidOperationException(
                    $"A connection string must be configured for the selected {provider} database provider.");

            return new DatabaseProviderSelection(provider, connectionString);
        }

        if (postgresConnection is not null)
        {
            return new DatabaseProviderSelection(DatabaseProviderKind.PostgreSql, postgresConnection);
        }

        if (sqlServerConnection is not null)
        {
            return new DatabaseProviderSelection(DatabaseProviderKind.SqlServer, sqlServerConnection);
        }

        throw new InvalidOperationException("No PostgreSQL or SQL Server connection string is configured.");
    }

    private static (string? PostgreSql, string? SqlServer) GetConnectionStrings(IConfiguration configuration)
    {
        return (
            Normalize(configuration.GetConnectionString("PostgreSqlConnection")),
            Normalize(configuration.GetConnectionString("SqlServerConnection")));
    }

    private static string? GetConnectionString(
        DatabaseProviderKind provider,
        string? postgresConnection,
        string? sqlServerConnection) =>
        provider == DatabaseProviderKind.PostgreSql ? postgresConnection : sqlServerConnection;

    private static string? Normalize(string? connectionString) =>
        string.IsNullOrWhiteSpace(connectionString) ? null : connectionString;

    private static async Task OpenConnectionAsync(
        DatabaseProviderKind provider,
        string connectionString,
        CancellationToken cancellationToken)
    {
        if (provider == DatabaseProviderKind.PostgreSql)
        {
            await using var connection = new NpgsqlConnection(CreatePostgreSqlProbeConnectionString(connectionString));
            await connection.OpenAsync(cancellationToken);
            return;
        }

        await using var sqlConnection = new SqlConnection(CreateSqlServerProbeConnectionString(connectionString));
        await sqlConnection.OpenAsync(cancellationToken);
    }

    private static bool IsConnectionFailure(DatabaseProviderKind provider, Exception exception) =>
        exception is TimeoutException or ArgumentException or FormatException or PlatformNotSupportedException ||
        provider == DatabaseProviderKind.PostgreSql && exception is NpgsqlException ||
        provider == DatabaseProviderKind.SqlServer && exception is SqlException;

    private static bool TryParseProvider(string? value, out DatabaseProviderKind provider)
    {
        switch (value?.Trim().ToUpperInvariant())
        {
            case "POSTGRESQL":
            case "POSTGRES":
                provider = DatabaseProviderKind.PostgreSql;
                return true;
            case "SQLSERVER":
            case "MSSQL":
            case "SMSS":
                provider = DatabaseProviderKind.SqlServer;
                return true;
            default:
                provider = default;
                return false;
        }
    }

    private static string CreatePostgreSqlProbeConnectionString(string connectionString)
    {
        var builder = new NpgsqlConnectionStringBuilder(connectionString)
        {
            Timeout = 3
        };
        return builder.ConnectionString;
    }

    private static string CreateSqlServerProbeConnectionString(string connectionString)
    {
        var builder = new SqlConnectionStringBuilder(connectionString)
        {
            ConnectTimeout = 3
        };
        return builder.ConnectionString;
    }
}
