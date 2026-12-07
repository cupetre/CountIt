using Pantry.Api.Common;
using Pantry.Api.Products;
using Pantry.Api.Receipts;

namespace Pantry.Api.Tests.Receipts;

public class ReceiptNormalizerTests
{
    private static RawLine Line(string raw = "X", decimal count = 1, decimal? pack = null, string? packUnit = null,
        decimal? weightKg = null, decimal total = 1, bool isFood = true) =>
        new(raw, count, pack, packUnit, weightKg, null, total, isFood, raw, raw, FoodCategory.Other, null, null, 1);

    private static ParsedReceipt Normalize(params RawLine[] lines) =>
        ReceiptNormalizer.Normalize(new RawReceipt(" LIDL ", new(2026, 12, 2, 18, 4, 31, TimeSpan.FromHours(1)), 9, lines));

    private static (decimal, Unit) QuantityOf(RawLine line)
    {
        var parsed = Normalize(line).Lines.Single();
        return (parsed.Quantity, parsed.Unit);
    }

    [Fact]
    public void Weighed_line_becomes_grams() => Assert.Equal((534m, Unit.G), QuantityOf(Line(weightKg: 0.534m)));

    [Theory]
    [InlineData(2, 1, "l", 2000, Unit.Ml)]
    [InlineData(1, 330, "ml", 330, Unit.Ml)]
    [InlineData(2, 400, "g", 800, Unit.G)]
    [InlineData(1, 1.5, "kg", 1500, Unit.G)]
    [InlineData(2, 10, "pcs", 20, Unit.Pcs)]
    public void Packed_line_multiplies_by_count(decimal count, decimal pack, string packUnit, decimal expected, Unit unit) =>
        Assert.Equal((expected, unit), QuantityOf(Line(count: count, pack: pack, packUnit: packUnit)));

    [Fact]
    public void Counted_line_stays_pieces() => Assert.Equal((2m, Unit.Pcs), QuantityOf(Line(count: 2)));

    [Fact]
    public void Discount_line_reduces_previous_and_is_removed()
    {
        var line = Assert.Single(Normalize(Line("SKYR", total: 1.99m), Line("POPUST", total: -0.40m)).Lines);
        Assert.Equal(("SKYR", 1.59m), (line.RawText, line.LineTotal));
    }

    [Fact]
    public void Same_product_on_two_lines_becomes_one()
    {
        var line = Assert.Single(Normalize(Line("SKYR S SAD", total: 0.69m), Line("SKYR S SAD", total: 0.69m)).Lines);
        Assert.Equal((2m, 1.38m), (line.Quantity, line.LineTotal));
    }

    [Fact]
    public void Discount_with_nothing_above_is_dropped() =>
        Assert.Equal(1m, Assert.Single(Normalize(Line(total: -1), Line(total: 1)).Lines).LineTotal);

    [Fact]
    public void Non_food_lines_are_kept_but_flagged() =>
        Assert.False(Assert.Single(Normalize(Line("VREČKA", isFood: false)).Lines).IsFood);

    [Fact]
    public void Store_and_time_are_made_comparable()
    {
        // Two photos of one receipt may disagree on seconds and capitals.
        var receipt = Normalize(Line());
        Assert.Equal("Lidl", receipt.Store);
        Assert.Equal(new DateTimeOffset(2026, 12, 2, 17, 4, 0, TimeSpan.Zero), receipt.PurchasedAt);
        Assert.Equal(TimeSpan.Zero, receipt.PurchasedAt.Offset);
    }
}
