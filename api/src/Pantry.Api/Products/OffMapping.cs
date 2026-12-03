using System.Globalization;
using System.Text.RegularExpressions;
using Pantry.Api.Common;

namespace Pantry.Api.Products;

public record OffProduct(
    string Code, string Name, string? Brand, Nutrition? Per100, char? NutriScore, int? Nova,
    FoodCategory? Category = null, decimal? PackAmount = null, Unit? PackUnit = null);

public static partial class OffMapping
{
    /// <summary>Builds a product from its fields, which have the same names in the API and the bulk file.</summary>
    public static OffProduct? Map(Func<string, string?> field)
    {
        string? Text(string name) => field(name)?.Trim() is { Length: > 0 } s ? s : null;
        decimal? Number(string name, decimal max) =>
            decimal.TryParse(field(name), NumberStyles.Float, CultureInfo.InvariantCulture, out var d) && d >= 0 && d <= max
                ? decimal.Round(d, 2)
                : null;
        decimal? Grams(string name) => Number(name + "_100g", 100);

        if (Text("product_name") is not { } label || Barcodes.Normalize(Text("code")) is not { } code) return null;

        var nutrition = Number("energy-kcal_100g", 950) is { } kcal
            ? new Nutrition(kcal, Grams("proteins") ?? 0, Grams("carbohydrates") ?? 0, Grams("fat") ?? 0,
                Grams("fiber"), Grams("sugars"), Grams("salt"))
            : null;
        var size = Number("product_quantity", 100_000) is > 0 and var q ? decimal.Round(q, 1) : (decimal?)null;
        var grade = Text("nutriscore_grade");
        return new OffProduct(code, label.Length > 200 ? label[..200] : label, Text("brands"), nutrition,
            grade is { Length: 1 } && "abcde".Contains(grade) ? char.ToUpperInvariant(grade[0]) : null,
            (int?)Number("nova_group", 4), OffCategories.Map((Text("categories_tags") ?? "").Split(',')),
            size, size is null ? null : Litres().IsMatch(Text("quantity") ?? "") ? Unit.Ml : Unit.G);
    }

    [GeneratedRegex(@"\d\s*(ml|cl|dl|l|lit\w*)\b", RegexOptions.IgnoreCase)]
    private static partial Regex Litres();
}

public static class Barcodes
{
    /// <summary>Digits only, as 8 or 13 digits, so a 12-digit American code equals its 13-digit form. Null if it isn't one.</summary>
    public static string? Normalize(string? raw)
    {
        var code = raw?.Trim();
        if (code is not { Length: > 0 and <= 14 } || !code.All(char.IsAsciiDigit)) return null;
        code = code.TrimStart('0');
        return code.Length == 0 ? null : code.PadLeft(code.Length <= 8 ? 8 : 13, '0');
    }
}
