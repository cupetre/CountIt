using Pantry.Api.Common;
using Pantry.Api.Products;

namespace Pantry.Api.Inventory;

public enum ExpirySource { Estimate, Label }

public enum InventoryStatus { Active, Finished, Wasted }

/// <summary>Something you physically have. What it is lives in Product.</summary>
public class InventoryItem
{
    public Guid Id { get; init; } = Guid.CreateVersion7();
    public Guid UserId { get; init; }
    public Guid ProductId { get; init; }
    public Product Product { get; init; } = null!;
    public Guid? ReceiptLineId { get; init; }
    public decimal QuantityInitial { get; init; }
    public decimal QuantityLeft { get; set; }
    public Unit Unit { get; init; }
    public StorageLocation Location { get; set; }
    public DateOnly PurchasedOn { get; init; }
    public DateOnly? OpenedOn { get; set; }
    public DateOnly ExpiresOn { get; set; }
    public ExpirySource ExpirySource { get; set; }
    public InventoryStatus Status { get; set; }
    public decimal? Price { get; init; }

    /// <summary>Changes on every save, so two taps at once can't both use the same food.</summary>
    public uint Version { get; private set; }
}
