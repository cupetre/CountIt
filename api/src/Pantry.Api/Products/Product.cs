using Pantry.Api.Common;

namespace Pantry.Api.Products;

public enum NutritionSource { OpenFoodFacts, Usda, Estimate, Manual }

/// <summary>What something is. What you physically have is an InventoryItem.</summary>
public class Product
{
    public Guid Id { get; init; } = Guid.CreateVersion7();

    /// <summary>
    /// Who added it. Null for products from Open Food Facts and USDA. Every product is shared:
    /// everyone sees it, and anyone can correct it.
    /// </summary>
    public Guid? UserId { get; init; }

    /// <summary>Who corrected it last. A corrected product is never overwritten by a catalogue update.</summary>
    public Guid? EditedBy { get; private set; }

    public DateTimeOffset? EditedAt { get; private set; }

    public void MarkEdited(Guid userId, DateTimeOffset at) => (EditedBy, EditedAt) = (userId, at);

    public required string Name { get; set; }
    /// <summary>The Slovenian name of a plain food, so both languages find it.</summary>
    public string? LocalName { get; set; }

    public string? Brand { get; set; }
    public string? Barcode { get; set; }
    public FoodCategory Category { get; set; }

    /// <summary>Null when nobody has told us yet, which is not the same as zero.</summary>
    public Nutrition? Per100 { get; set; }

    public char? NutriScore { get; set; }
    public int? Nova { get; set; }
    public NutritionSource Source { get; set; }
    public string? ExternalId { get; init; }
    public decimal? GramsPerPiece { get; set; }

    /// <summary>What one package holds, so a scanned product fills in the amount.</summary>
    public decimal? PackAmount { get; set; }

    public Unit? PackUnit { get; set; }

    /// <summary>Name and brand without capitals and accents, each word after a space. Kept by the database.</summary>
    public string SearchText { get; private set; } = "";
}
