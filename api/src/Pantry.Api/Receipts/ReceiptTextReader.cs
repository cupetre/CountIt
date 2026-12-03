using System.Globalization;
using System.Text.RegularExpressions;
using Pantry.Api.Common;
using Pantry.Api.Products;

namespace Pantry.Api.Receipts;

/// <summary>
/// Reads the text of a receipt without AI. The prices have to add up to the printed total, so a badly read photo is
/// refused instead of half right. Lines have no English name, which tells ProductResolver they come from here.
/// </summary>
public static partial class ReceiptTextReader
{
    private static readonly TimeZoneInfo Ljubljana = TimeZoneInfo.FindSystemTimeZoneById("Europe/Ljubljana");

    private static readonly string[] Stores =
        ["Lidl", "Interspar", "Eurospar", "Spar", "Mercator", "Hofer", "Tuš", "Jager", "Leclerc", "Kaufland", "Konzum", "Aldi", "dm"];

    private static readonly string[] NotFood = ["VRECK", "VREC", "EMBALAZ", "KAVCIJ"];

    // First match wins, by how a word on the receipt starts. "=" means the whole word.
    private static readonly (FoodCategory Category, string[] Words)[] Kinds =
    [
        (FoodCategory.FrozenFood, ["ZAMRZ", "ZMRZ", "SLADOLED"]),
        (FoodCategory.Canned, ["TUNA", "SARDIN", "KONZERV", "PELAT", "PASTET"]),
        (FoodCategory.Poultry, ["PISC", "PURAN"]),
        (FoodCategory.Fish, ["LOSOS", "POSTRV", "BRANCIN", "ORADA", "OSLIC", "RIBE=", "KOZIC", "LIGNJ"]),
        (FoodCategory.Meat, ["MESO", "MESA", "MLET", "GOVE", "SVINJ", "TELE", "KLOB", "SALAM", "SUNK", "SLANIN", "HRENOV", "PRSUT"]),
        (FoodCategory.Cheese, ["SIR=", "SIRA=", "MOZZ", "MOCAR", "GAVD", "GOUDA", "EDAM", "FETA", "PARMEZ"]),
        (FoodCategory.Eggs, ["JAJC"]),
        (FoodCategory.Dairy, ["JOG", "SKYR", "MLEK", "SMETAN", "SKUT", "KEFIR", "PUDING", "MASLO", "PINJEN"]),
        (FoodCategory.Bread, ["KRUH", "ZEML", "TORTILJ", "BAGET", "STRUC", "TOAST", "ROGLJ", "BUREK"]),
        (FoodCategory.LeafyVeg, ["SOLAT", "SPINAC", "RUKOL", "LEDENK", "BLITV", "RADIC"]),
        (FoodCategory.OtherVeg, ["ZELJ", "ZELENJ", "PAPRIK", "KUMAR", "PARADIZ", "KOREN", "CEBUL", "CESEN", "KROMP", "BUCK", "BROKOL",
            "CVETAC", "SAMPIN", "POR="]),
        (FoodCategory.Fruit, ["BANAN", "JABOLK", "POMAR", "LIMON", "MANDAR", "GROZD", "JAGOD", "HRUSK", "KIVI", "AVOKAD", "BRESK", "MANGO"]),
        (FoodCategory.DryGoods, ["RIZ", "TESTEN", "SPAG", "MOKA", "KOSMIC", "LECA", "FIZOL", "SLADKOR", "ORES", "ORESC", "MANDLJ", "MUSLI"]),
        (FoodCategory.Snacks, ["COKOL", "CIPS", "KEKS", "PISKOT", "BOMBON", "NAPOLIT", "VAFEL"]),
        (FoodCategory.Drinks, ["SOK=", "VODA", "PIVO", "COLA", "VINO", "KAVA", "CAJ=", "NAPIT"]),
        (FoodCategory.Condiments, ["CURRY", "ZACIM", "KECAP", "GORCIC", "MAJON", "OLJ", "KIS=", "OMAK", "MED=", "MARMEL", "SOL="]),
    ];

    private sealed record Item(string Name, decimal Count, decimal? Kg, decimal Total);

    public static ParsedReceipt? Read(string text, DateTimeOffset? uploadedAt = null)
    {
        var items = new List<Item>();
        foreach (var raw in text.Split('\n'))
        {
            var line = raw.Trim();
            if (TotalLine().Match(line) is { Success: true } end)
            {
                var total = Number(end.Groups[1].Value);
                if (items.Count > 0 && total > 0 && items.Sum(i => i.Total) == total)
                    return new(StoreOf(text), TimeOf(text) ?? uploadedAt ?? DateTimeOffset.UnixEpoch, total, Lines(items));
                continue; // A subtotal, or something was misread.
            }
            if (ItemLine().Match(line) is not { Success: true } m) continue;

            var price = Number(m.Groups["total"].Value);
            if (price < 0)
            {
                if (items.Count > 0) items[^1] = items[^1] with { Total = items[^1].Total + price };
                continue;
            }
            items.Add(new(m.Groups["name"].Value.Trim(),
                m.Groups["qty"].Success ? Math.Max(1, Number(m.Groups["qty"].Value)) : 1,
                m.Groups["kg"].Success ? Number(m.Groups["kg"].Value) : null, price));
        }
        return null;
    }

    public static FoodCategory CategoryOf(string name)
    {
        var words = FoodNames.Words(name).ToList();
        foreach (var (category, starts) in Kinds)
            if (starts.Any(s => s[^1] == '=' ? words.Contains(s[..^1]) : words.Any(w => w.StartsWith(s)))) return category;
        return FoodCategory.Other;
    }

    private static List<ParsedLine> Lines(List<Item> items) => items.GroupBy(i => i.Name).Select(same =>
    {
        var (name, count, category) = (same.Key, same.Sum(i => i.Count), CategoryOf(same.Key));
        var (quantity, unit, certain) = same.All(i => i.Kg is not null)
            ? (same.Sum(i => i.Kg!.Value) * 1000, Unit.G, true)
            : SizeOf(name, count, category);
        var isFood = !FoodNames.Words(name).Any(w => NotFood.Any(w.StartsWith));
        return new ParsedLine(name, quantity, unit, same.Sum(i => i.Total), isFood, name[..1] + name[1..].ToLowerInvariant(), "",
            category, null, null, certain ? 0.9 : 0.5);
    }).ToList();

    private static (decimal, Unit, bool Certain) SizeOf(string name, decimal count, FoodCategory category)
    {
        if (Size().Match(name) is { Success: true } m)
        {
            var amount = Number(m.Groups[1].Value) * count;
            return m.Groups[2].Value.ToUpperInvariant() switch
            {
                "KG" => (amount * 1000, Unit.G, true),
                "DAG" => (amount * 10, Unit.G, true),
                "G" => (amount, Unit.G, true),
                "L" => (amount * 1000, Unit.Ml, true),
                "DL" => (amount * 100, Unit.Ml, true),
                _ => (amount, Unit.Ml, true),
            };
        }
        // Not printed, so the usual size. The review screen asks about these.
        if (category == FoodCategory.Eggs) return (count * 10, Unit.Pcs, false);
        if (FoodNames.Words(name).Any(w => w.StartsWith("MLEK"))) return (count * 1000, Unit.Ml, false);
        return (count, Unit.Pcs, true);
    }

    private static string StoreOf(string text) =>
        Stores.FirstOrDefault(s => Regex.IsMatch(text, $@"\b{s}\b", RegexOptions.IgnoreCase))
        ?? text.Split('\n').Select(l => l.Trim()).First(l => l.Length > 2);

    private static DateTimeOffset? TimeOf(string text)
    {
        foreach (Match m in Date().Matches(text))
        {
            int Part(int i) => int.Parse(m.Groups[i].Value);
            var year = Part(3) < 100 ? 2000 + Part(3) : Part(3);
            try
            {
                var local = new DateTime(year, Part(2), Part(1), Part(4), Part(5), 0);
                return new DateTimeOffset(local, Ljubljana.GetUtcOffset(local)).ToUniversalTime();
            }
            catch (ArgumentOutOfRangeException)
            {
                // Digits that look like a date but aren't one.
            }
        }
        return null;
    }

    private static decimal Number(string text) => decimal.Parse(text.Replace(',', '.'), CultureInfo.InvariantCulture);

    [GeneratedRegex(@"^(?<name>.*?\p{L}.*?)\s+(?:(?:(?<qty>\d{1,3})\s*[xX×]|(?<kg>\d{1,3}[.,]\d{1,3})\s*kg)\s*(?:[xX×]\s*)?)?(?:\d+[.,]\d{2}(?:\s*EUR/kg)?\s+)?(?<total>-?\d{1,5}[.,]\d{2})\s*[A-Z]?$")]
    private static partial Regex ItemLine();

    [GeneratedRegex(@"^(?:za pla[cč]ilo|skupaj|znesek|total|ukupno|za platiti)\b.*?(\d{1,5}[.,]\d{2})\s*(?:EUR|€)?$", RegexOptions.IgnoreCase)]
    private static partial Regex TotalLine();

    [GeneratedRegex(@"\b(\d{1,4}(?:[.,]\d{1,3})?)\s?(KG|DAG|G|ML|DL|L)\b", RegexOptions.IgnoreCase)]
    private static partial Regex Size();

    [GeneratedRegex(@"\b(\d{1,2})\.\s?(\d{1,2})\.\s?(\d{4}|\d{2})\D{1,30}?(\d{1,2}):(\d{2})")]
    private static partial Regex Date();
}
