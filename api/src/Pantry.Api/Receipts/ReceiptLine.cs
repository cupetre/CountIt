using Pantry.Api.Common;
using Pantry.Api.Inventory;
using Pantry.Api.Products;

namespace Pantry.Api.Receipts;

public class ReceiptLine
{
    public Guid Id { get; init; } = Guid.CreateVersion7();
    public Guid ReceiptId { get; init; }
    public int Index { get; init; }
    public required string RawText { get; init; }
    public decimal Quantity { get; set; }
    public Unit Unit { get; set; }
    public decimal LineTotal { get; init; }
    public bool IsFood { get; set; }
    public FoodCategory Category { get; init; }
    public double Confidence { get; init; }
    public Guid? ProductId { get; set; }
    public Product? Product { get; init; }
    public MatchSource? MatchSource { get; set; }
    public bool Confirmed { get; set; }
    public StorageLocation Location { get; set; }
    public DateOnly? LabelExpiry { get; set; }
}
