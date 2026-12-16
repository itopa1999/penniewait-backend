
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PennieWait.Domain.Entities;

namespace PennieWait.Infrastructure.Persistence.Configurations;

public sealed class TwoFactorAuthConfiguration
    : IEntityTypeConfiguration<TwoFactorAuth>
{
    public void Configure(EntityTypeBuilder<TwoFactorAuth> builder)
    {
        builder.HasKey(x => x.Id);

        builder.Property(x => x.UserPublicId)
            .HasMaxLength(100)
            .IsRequired();

        builder.Property(x => x.Method)
            .HasConversion<int>()
            .IsRequired();

        builder.Property(x => x.SecretKeyEncrypted)
            .IsRequired();

        builder.Property(x => x.ChallengeKey)
            .HasMaxLength(256)
            .IsRequired(false);
        builder.Property(x => x.VerifiedAt);

        builder.Property(x => x.ChallengeExpiresAt);

        builder.Property(x => x.IsEnabled)
            .HasDefaultValue(false)
            .IsRequired();

        builder.Property(x => x.EnabledAt);

        builder.Property(x => x.LastVerifiedAt);

        builder.HasIndex(x => new { x.UserPublicId, x.Method })
            .IsUnique();
    }
}
