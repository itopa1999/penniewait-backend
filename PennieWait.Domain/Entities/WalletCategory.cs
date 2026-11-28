

using System.ComponentModel.DataAnnotations.Schema;
using PennieWait.Domain.Common;
using PennieWait.Domain.Enums;
namespace PennieWait.Domain.Entities;


[Table("wallet_categories")]
public class WalletCategory : BaseEntity
{
    public string Name { get; set; } = string.Empty;
    public string? Icon { get; set; }
    public WalletType WalletType { get; set; }
}