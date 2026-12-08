using Pantry.Api.Common;

namespace Pantry.Api.Tracking;

public enum MealType { Breakfast, Lunch, Dinner, Snack }

/// <summary>Something you ate. The nutrition is copied in, so correcting a food later doesn't rewrite your history.</summary>
public class FoodEntry
{
    public Guid Id { get; init; } = Guid.CreateVersion7();
    public Guid UserId { get; init; }
    public DateOnly LocalDate { get; init; }
    public MealType MealType { get; set; }
    public DateTimeOffset LoggedAt { get; init; }
    public required string Name { get; init; }
    public Guid? ProductId { get; init; }

    /// <summary>Set when the food came out of the inventory. Removing the entry puts it back.</summary>
    public Guid? ConsumptionEventId { get; init; }

    /// <summary>A whole meal from the shared meals. Quantity is then in portions.</summary>
    public bool WholeMeal { get; init; }

    /// <summary>The meal it came from, while that meal still exists.</summary>
    public Guid? MealId { get; init; }

    public decimal Quantity { get; set; }
    public Unit Unit { get; init; }
    public required MacroTotals Macros { get; set; }

    public static MealType MealAt(TimeOnly localTime) => localTime.Hour switch
    {
        >= 4 and < 11 => MealType.Breakfast,
        >= 11 and < 15 => MealType.Lunch,
        >= 17 and < 22 => MealType.Dinner,
        _ => MealType.Snack,
    };
}

public record TemplateItem(Guid? ProductId, string Name, decimal Quantity, Unit Unit);

public enum FavoriteKind { Meal, Food }

/// <summary>
/// A favorite, logged again with one tap: a whole meal saved from the log, or one food with your usual amount.
/// </summary>
public class MealTemplate
{
    public Guid Id { get; init; } = Guid.CreateVersion7();
    public Guid UserId { get; init; }
    public FavoriteKind Kind { get; init; }

    /// <summary>A shared meal: its name, ingredients and nutrition come from there, so corrections show up here too.</summary>
    public Guid? MealId { get; init; }

    public required string Name { get; set; }
    public required List<TemplateItem> Items { get; set; }
}
