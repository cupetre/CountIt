namespace Pantry.Api.Products;

/// <summary>Remembers which product a store's receipt text means.</summary>
public class ProductAlias
{
    public Guid Id { get; init; } = Guid.CreateVersion7();
    public Guid UserId { get; init; }
    public required string Store { get; init; }
    public required string RawFolded { get; init; }
    public Guid ProductId { get; set; }
}
