using System.Globalization;
using Pantry.Api.Common;
using Pantry.Api.Products;

namespace Pantry.Api.Receipts;

/// <summary>A receipt line as Claude reads it.</summary>
public record RawLine(
    string RawText, decimal Count, decimal? PackAmount, string? PackUnit, decimal? WeightKg, decimal? UnitPrice,
    decimal LineTotal, bool IsFood, string GuessNameLocal, string GuessNameEn, FoodCategory Category,
    decimal? GramsPerPiece, Nutrition? EstPer100, double Confidence);

public record RawReceipt(string Store, DateTimeOffset PurchasedAt, decimal Total, IReadOnlyList<RawLine> Lines);

public static class ReceiptNormalizer
{
    public static ParsedReceipt Normalize(RawReceipt raw)
    {
        var lines = new List<ParsedLine>();
        foreach (var line in raw.Lines)
        {
            if (line.LineTotal < 0)
            {
                // A discount belongs to the line above it.
                if (lines.Count > 0) lines[^1] = lines[^1] with { LineTotal = lines[^1].LineTotal + line.LineTotal };
                continue;
            }
            var (quantity, unit) = QuantityOf(line);
            lines.Add(new ParsedLine(line.RawText.Trim(), quantity, unit, line.LineTotal, line.IsFood,
                line.GuessNameLocal, line.GuessNameEn, line.Category, line.GramsPerPiece, line.EstPer100, line.Confidence));
        }

        // A product scanned twice is printed twice. One line is easier to review.
        lines = lines.GroupBy(l => l.RawText).Select(same => same.Count() == 1 ? same.First() : same.First() with
        {
            Quantity = same.Sum(l => l.Quantity), LineTotal = same.Sum(l => l.LineTotal), Confidence = same.Min(l => l.Confidence),
        }).ToList();

        // Whole minutes, so two photos of one receipt compare as equal.
        var utc = raw.PurchasedAt.ToUniversalTime();
        return new ParsedReceipt(
            CultureInfo.InvariantCulture.TextInfo.ToTitleCase(raw.Store.Trim().ToLowerInvariant()),
            utc.AddTicks(-(utc.Ticks % TimeSpan.TicksPerMinute)), raw.Total, lines);
    }

    private static (decimal, Unit) QuantityOf(RawLine line)
    {
        var count = line.Count > 0 ? line.Count : 1;
        if (line.WeightKg is > 0) return (line.WeightKg.Value * 1000, Unit.G);
        if (line.PackAmount is not > 0) return (count, Unit.Pcs);

        var amount = count * line.PackAmount.Value;
        return line.PackUnit switch
        {
            "kg" => (amount * 1000, Unit.G),
            "g" => (amount, Unit.G),
            "l" => (amount * 1000, Unit.Ml),
            "ml" => (amount, Unit.Ml),
            "pcs" => (amount, Unit.Pcs),
            _ => (count, Unit.Pcs),
        };
    }
}
