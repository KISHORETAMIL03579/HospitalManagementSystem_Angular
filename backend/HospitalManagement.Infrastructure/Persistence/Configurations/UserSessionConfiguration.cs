using HospitalManagement.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace HospitalManagement.Infrastructure.Persistence.Configurations;

public class UserSessionConfiguration : IEntityTypeConfiguration<UserSession>
{
    public void Configure(EntityTypeBuilder<UserSession> builder)
    {
        builder.ToTable("UserSessions");

        builder.HasKey(x => x.UserSessionId);

        builder.Property(x => x.SessionId)
            .IsRequired()
            .HasMaxLength(64);

        builder.HasIndex(x => x.SessionId)
            .IsUnique();

        builder.Property(x => x.RefreshTokenHash)
            .IsRequired()
            .HasMaxLength(64);

        builder.HasIndex(x => x.RefreshTokenHash);
        builder.HasIndex(x => x.UserId);
        builder.HasIndex(x => x.ExpiresAtUtc);
    }
}
