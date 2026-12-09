using HospitalManagement.Domain.Entities;
using HospitalManagement.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;

namespace HospitalManagement.Tests;

public class HospitalDbContextProviderTests
{
    [Fact]
    public void PostgreSql_UsesApplicationGeneratedConcurrencyTokens()
    {
        var options = new DbContextOptionsBuilder<HospitalDbContext>()
            .UseNpgsql("Host=localhost;Database=HMS;Username=postgres")
            .Options;

        using var context = new HospitalDbContext(options);

        AssertRowVersionMetadata(context, ValueGenerated.Never);
    }

    [Fact]
    public void SqlServer_UsesDatabaseGeneratedRowVersions()
    {
        var options = new DbContextOptionsBuilder<HospitalDbContext>()
            .UseSqlServer("Server=localhost;Database=HMS;TrustServerCertificate=True")
            .Options;

        using var context = new HospitalDbContext(options);

        AssertRowVersionMetadata(context, ValueGenerated.OnAddOrUpdate);
    }

    private static void AssertRowVersionMetadata(HospitalDbContext context, ValueGenerated expectedGeneration)
    {
        foreach (var entityType in new[] { typeof(User), typeof(Patient) })
        {
            var property = context.Model.FindEntityType(entityType)!
                .FindProperty(nameof(User.RowVersion));

            Assert.NotNull(property);
            Assert.True(property!.IsConcurrencyToken);
            Assert.Equal(expectedGeneration, property.ValueGenerated);
        }
    }
}
