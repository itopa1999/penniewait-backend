using System.ComponentModel.DataAnnotations.Schema;
using PennieWait.Domain.Common;
using PennieWait.Domain.ValueObjects;
namespace PennieWait.Domain.Entities;

[Table("ledger_entries")]
public class LedgerEntry : BaseEntity
{
    public long? WalletId { get; set; }

    public long TransactionId { get; set; }

    public Money Amount { get; set; }

    public bool IsCredit { get; set; }
}