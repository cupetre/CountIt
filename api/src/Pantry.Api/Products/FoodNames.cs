using System.Text.RegularExpressions;
using Pantry.Api.Common;

namespace Pantry.Api.Products;

public static partial class FoodNames
{
    /// <summary>
    /// Whether a search hit is about the food we asked for. The first word of the guess says what it is
    /// ("skyr plain"), so a hit that only shares "plain" doesn't count. Word endings may differ.
    /// </summary>
    public static bool SameFood(string guess, string found)
    {
        var main = Words(guess).FirstOrDefault();
        return main is not null && Words(found).Any(w => Alike(main, w));
    }

    /// <summary>Looser check for names in the shop's own language, where the first word can be a brand.</summary>
    public static bool ShareAWord(string guess, string found)
    {
        var words = Words(found).ToList();
        return Words(guess).Any(g => words.Any(w => Alike(g, w)));
    }

    private static bool Alike(string a, string b)
    {
        var common = a.Zip(b).TakeWhile(p => p.First == p.Second).Count();
        return common >= 4 || common == Math.Min(a.Length, b.Length);
    }

    private static IEnumerable<string> Words(string text) =>
        NotLetters().Split(TextNormalizer.Fold(text)).Where(w => w.Length >= 3);

    [GeneratedRegex(@"\P{L}+")]
    private static partial Regex NotLetters();
}
