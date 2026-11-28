using System.ComponentModel.DataAnnotations;
using PennieWait.Domain.Enums;
namespace PennieWait.Api.Configurations;

public sealed class EncryptedPinRequest
{
    [Required]
    [MaxLength(684)]
    public string Pin { get; init; } = string.Empty;
    
    [Required]
    public PinChallengeType PinChallengeType { get; init; }
}

public sealed class ChangeEncryptedPinRequest
{
    [Required]
    [MaxLength(684)]
    public string CurrentPin { get; init; } = string.Empty;

    [Required]
    [MaxLength(684)]
    public string NewPin { get; init; } = string.Empty;
}
