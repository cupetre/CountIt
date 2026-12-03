using System.Globalization;
using System.Text.RegularExpressions;
using Pantry.Api.Common;
using Pantry.Api.Products;

namespace Pantry.Api.Recipes;

/// <summary>One line of a recipe, such as "10 dag moke". The amount is null for "salt to taste".</summary>
public partial record Ingredient(decimal? Quantity, Unit? Unit, string Name)
{
    private const string Number = @"\d+\s+\d/\d|\d+/\d|\d*[¼½¾⅓⅔⅛]|\d+(?:[.,]\d+)?";

    private static readonly (Regex Word, decimal Factor, Unit Unit)[] Units =
    [
        (Word("kg"), 1000, Common.Unit.G), (Word("dag|dkg"), 10, Common.Unit.G), (Word(@"g|gr|gram\w*"), 1, Common.Unit.G),
        (Word("oz|ounces?"), 28, Common.Unit.G), (Word("lbs?|pounds?"), 454, Common.Unit.G),
        (Word("ml"), 1, Common.Unit.Ml), (Word("cl"), 10, Common.Unit.Ml), (Word("dl"), 100, Common.Unit.Ml),
        (Word(@"l|lit\w*"), 1000, Common.Unit.Ml), (Word(@"tsps?|teaspoons?|[žz]li[čc]k\w*"), 5, Common.Unit.Ml),
        (Word(@"tbsps?|tablespoons?|[žz]lic\w*"), 15, Common.Unit.Ml), (Word(@"cups?|skodelic\w*"), 240, Common.Unit.Ml),
    ];

    // Words that say how a food is prepared, not what it is. Slovenian ones are stems.
    private static readonly HashSet<string> Preparation =
    [
        "FRESH", "FRESHLY", "FINELY", "ROUGHLY", "THINLY", "CHOPPED", "SLICED", "DICED", "MINCED", "CRUSHED", "GRATED", "PEELED",
        "CUT", "LARGE", "SMALL", "MEDIUM", "SKINLESS", "BONELESS", "RIPE", "RAW", "COOKED", "COLD", "WARM", "MELTED", "SOFTENED",
        "UNSALTED", "EXTRA", "VIRGIN", "ORGANIC", "PLAIN", "CANS", "CAN", "TIN", "TINS",
        "CLOVE", "CLOVES", "CASTER", "BASMATI", "JASMINE",
    ];

    private static readonly string[] PreparationStems =
        ["VELIK", "MAJHN", "SREDNJ", "SVEZ", "NARIBAN", "NASEKLJAN", "SESEKLJAN", "NAREZAN", "OLUPLJEN", "STOPLJEN", "STROK"];

    private static readonly Dictionary<string, string> Synonyms = new()
    {
        ["PENNE"] = "PASTA", ["SPAGHETTI"] = "PASTA", ["SPAGETI"] = "PASTA", ["MACARONI"] = "PASTA", ["MAKARONI"] = "PASTA",
        ["FUSILLI"] = "PASTA", ["TAGLIATELLE"] = "PASTA", ["LINGUINE"] = "PASTA", ["RIGATONI"] = "PASTA",
        ["YOGHURT"] = "YOGURT", ["COURGETTE"] = "ZUCCHINI", ["AUBERGINE"] = "EGGPLANT", ["PRAWNS"] = "SHRIMP", ["MINCE"] = "GROUND",
        ["CESNA"] = "CESEN",
    };

    // Cheeses that would be something else without the word.
    private static readonly HashSet<string> KeepCheese = ["CREAM", "COTTAGE", "SWISS", "KREMNI", "ZRNATI"];

    private static readonly HashSet<string> Endings =
    [
        "", "A", "E", "I", "O", "U", "Y", "S", "ES", "IES", "IH", "IM", "EM", "OM", "EGA", "EMU", "JA", "JU", "JE", "AMI", "IMI",
    ];

    public static Ingredient Parse(string line)
    {
        var text = Aside().Replace(Bullet().Replace(line, ""), " ").Trim();
        var amount = Amount().Match(text);
        if (!amount.Success) return new(null, null, Clean(text));

        var quantity = ToDecimal(amount.Groups["a"].Value);
        if (amount.Groups["b"].Success) quantity *= ToDecimal(amount.Groups["b"].Value); // 2 x 400 g
        var rest = text[amount.Length..].TrimStart();
        Unit? unit = Common.Unit.Pcs;
        if (Pinch().Match(rest) is { Success: true } pinch) (quantity, rest) = (0, rest[pinch.Length..]);
        else
            foreach (var (word, factor, u) in Units)
                if (word.Match(rest) is { Success: true } m)
                {
                    (quantity, unit, rest) = (quantity * factor, u, rest[m.Length..]);
                    break;
                }
        return quantity > 0 ? new(decimal.Round(quantity, 1), unit, Clean(rest)) : new(null, null, Clean(rest));
    }

    /// <summary>Whether this ingredient is that food. Strict on purpose: "rice vinegar" is not rice.</summary>
    public bool Is(string food)
    {
        var (mine, theirs) = (Words(Name), Words(food));
        return mine.Count > 0 && mine.Count == theirs.Count && mine.All(m => theirs.Any(t => SameWord(m, t)))
               && theirs.All(t => mine.Any(m => SameWord(m, t)));
    }

    /// <summary>Whether a product's name mentions all these words, as "Alpsko mleko 3,5%" mentions "mleko".</summary>
    public static bool Mentions(string productName, IReadOnlyCollection<string> words)
    {
        var product = Words(productName);
        return words.Count > 0 && words.All(w => product.Any(p => SameWord(w, p)));
    }

    /// <summary>The words that say what a food is, with common other names replaced.</summary>
    public static List<string> Words(string name)
    {
        var words = FoodNames.Words(name)
            .Where(w => !Preparation.Contains(w) && !PreparationStems.Any(w.StartsWith))
            .Select(w => Synonyms.GetValueOrDefault(w, w)).ToList();
        if (words.Count > 1 && !words.Any(KeepCheese.Contains)) words.RemoveAll(w => w is "CHEESE" or "SIR");
        return words;
    }

    /// <summary>Same word apart from its ending: breast and breasts, moka and moke, jogurt and jogurta.</summary>
    private static bool SameWord(string a, string b)
    {
        var common = a.Zip(b).TakeWhile(p => p.First == p.Second).Count();
        return common >= 3 && Endings.Contains(a[common..]) && Endings.Contains(b[common..]);
    }

    private static string Clean(string name) => Filler().Replace(Purpose().Replace(name, ""), "").Trim(' ', '.', ':', '-');

    private static decimal ToDecimal(string text)
    {
        var total = 0m;
        foreach (var part in text.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            var digits = part.TrimEnd('¼', '½', '¾', '⅓', '⅔', '⅛');
            total += part[^1] switch { '¼' => 0.25m, '½' => 0.5m, '¾' => 0.75m, '⅓' => 0.333m, '⅔' => 0.667m, '⅛' => 0.125m, _ => 0 };
            if (digits.Split('/') is [var top, var bottom]) total += decimal.Parse(top) / Math.Max(1, decimal.Parse(bottom));
            else if (digits.Length > 0) total += decimal.Parse(digits.Replace(',', '.'), CultureInfo.InvariantCulture);
        }
        return Math.Min(total, 100_000);
    }

    private static Regex Word(string pattern) => new($@"^(?:{pattern})\b\.?", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    [GeneratedRegex($@"^(?<a>{Number})(?:\s*[-–]\s*(?:{Number}))?(?:\s*[x×]\s*(?<b>{Number}))?")]
    private static partial Regex Amount();

    [GeneratedRegex(@"^[\s\-–•*·▪]+")]
    private static partial Regex Bullet();

    [GeneratedRegex(@"\([^)]*\)")]
    private static partial Regex Aside();

    [GeneratedRegex(@"^(pinch\w*|dash|[šs][čc]ep\w*)\b", RegexOptions.IgnoreCase)]
    private static partial Regex Pinch();

    [GeneratedRegex(@"(,|;|\s(za|po|for|to|or|ali)\s).*$", RegexOptions.IgnoreCase)]
    private static partial Regex Purpose();

    [GeneratedRegex(@"^\s*((of|cans?|tins?)\s+)+", RegexOptions.IgnoreCase)]
    private static partial Regex Filler();
}
