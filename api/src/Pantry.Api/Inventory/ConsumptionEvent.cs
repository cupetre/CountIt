using Pantry.Api.Common;

namespace Pantry.Api.Inventory;

public enum ConsumptionKind { Eaten, Cooked, Wasted }

public class ConsumptionEvent
{
    public Guid Id { get; init; } = Guid.CreateVersion7();
    public Guid UserId { get; init; }
    public Guid? InventoryItemId { get; init; }
    public Guid ProductId { get; init; }

    /// <summary>What was really used, even if the inventory thought there was less.</summary>
    public decimal Quantity { get; init; }

    /// <summary>How much really came out of the inventory, which is less when you ate more than was left. Undo gives this back.</summary>
    public decimal QuantityTaken { get; init; }

    public Unit Unit { get; init; }
    public ConsumptionKind Kind { get; init; }
    public DateTimeOffset At { get; init; }
    public DateOnly LocalDate { get; init; }
    public Guid? MealId { get; init; }
}
