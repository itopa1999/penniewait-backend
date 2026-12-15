
using System.ComponentModel.DataAnnotations.Schema;
using PennieWait.Domain.Common;
using PennieWait.Domain.Enums;

namespace PennieWait.Domain.Entities;

[Table("two_factor_auth")]
public sealed class TwoFactorAuth : BaseEntity
{
    public string UserPublicId { get; set; } = string.Empty;
    public MethodType Method { get; set; } = MethodType.TOTP;

    public string SecretKeyEncrypted { get; set; } = string.Empty;
    public string ChallengeKey { get; set; } = string.Empty;
    public DateTimeOffset? VerifiedAt { get; set; }

    public DateTimeOffset? ChallengeExpiresAt { get; set; }

    public bool IsEnabled { get; set; }

    public DateTimeOffset? EnabledAt { get; set; }

    public DateTimeOffset? LastVerifiedAt { get; set; }
}

