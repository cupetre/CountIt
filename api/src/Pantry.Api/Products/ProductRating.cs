namespace Pantry.Api.Products;

public class ProductRating
{
    public Guid UserId { get; init; }
    public Guid ProductId { get; init; }
    public int Rating { get; set; }
}
