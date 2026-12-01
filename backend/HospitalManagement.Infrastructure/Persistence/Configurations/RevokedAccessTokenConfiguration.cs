using HospitalManagement.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HospitalManagement.Infrastructure.Persistence.Configurations;

public class RevokedAccessTokenConfiguration : IEntityTypeConfiguration<RevokedAccessToken>
{
    public void Configure(EntityTypeBuilder<RevokedAccessToken> builder)
    {
        builder.ToTable("RevokedAccessTokens");

        builder.HasKey(x => x.RevokedAccessTokenId);

        builder.Property(x => x.Jti)
            .IsRequired()
            .HasMaxLength(64);

        builder.HasIndex(x => x.Jti)
            .IsUnique();

        builder.HasIndex(x => x.ExpiresAtUtc);
    }
}
