namespace Pantry.Api.Recipes;

public class Recipe
{
    public Guid Id { get; init; } = Guid.CreateVersion7();
    public Guid UserId { get; init; }
    public required string Title { get; set; }
    public int Servings { get; set; }
    public int? Minutes { get; set; }

    /// <summary>As written, one per line. Amounts and foods are worked out when shown, so better matching helps old recipes.</summary>
    public required List<string> Ingredients { get; set; }

    public required List<string> Steps { get; set; }
    public string? SourceUrl { get; set; }
}
