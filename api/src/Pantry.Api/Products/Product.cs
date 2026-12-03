namespace Pantry.Api.Products;

public enum NutritionSource { OpenFoodFacts, Usda, Estimate, Manual }

/// <summary>What something is. What you physically have is an InventoryItem.</summary>
public class Product
{
    public Guid Id { get; init; } = Guid.CreateVersion7();

    /// <summary>Null for products shared by everyone, which come from Open Food Facts and USDA.</summary>
    public Guid? UserId { get; init; }

    public required string Name { get; set; }
    public string? Brand { get; set; }
    public string? Barcode { get; set; }
    public FoodCategory Category { get; set; }
    public required Nutrition Per100 { get; set; }
    public char? NutriScore { get; set; }
    public int? Nova { get; set; }
    public NutritionSource Source { get; init; }
    public string? ExternalId { get; init; }
    public decimal? GramsPerPiece { get; set; }
}
