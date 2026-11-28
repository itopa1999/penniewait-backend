using System.ComponentModel.DataAnnotations.Schema;
using PennieWait.Domain.Common;
using PennieWait.Domain.Enums;
using PennieWait.Domain.ValueObjects;
namespace PennieWait.Domain.Entities;

[Table("transactions")]
public class Transaction : BaseEntity
{
    public string UserPublicId { get; set; } = string.Empty;
    public long? WalletId { get; set; }

    public string? Title { get; set; }

    public PaymentProvider? Provider { get; set; }

    public Money Amount { get; set; }

    public TransactionType Type { get; set; }

    public TransactionStatus Status { get; set; }

    public string? FailureReason { get; set; } = string.Empty;

    public string? Reference { get; set; }

    public DateTimeOffset? CompletedAt { get; set; }
}