using HospitalManagement.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HospitalManagement.Infrastructure.Persistence.Configurations;

public class RotatedRefreshTokenConfiguration : IEntityTypeConfiguration<RotatedRefreshToken>
{
    public void Configure(EntityTypeBuilder<RotatedRefreshToken> builder)
    {
        builder.ToTable("RotatedRefreshTokens");

        builder.HasKey(x => x.RotatedRefreshTokenId);

        builder.Property(x => x.TokenHash)
            .IsRequired()
            .HasMaxLength(64);

        builder.Property(x => x.SessionId)
            .HasMaxLength(64);

        builder.HasIndex(x => x.TokenHash)
            .IsUnique();

        builder.HasIndex(x => x.UserId);
        builder.HasIndex(x => x.ExpiresAtUtc);
    }
}
