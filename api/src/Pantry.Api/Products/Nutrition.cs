namespace Pantry.Api.Products;

/// <summary>Values per 100 g or 100 ml.</summary>
public record Nutrition(
    decimal Kcal, decimal ProteinG, decimal CarbsG, decimal FatG, decimal? FiberG, decimal? SugarG, decimal? SaltG);
