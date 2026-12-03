using System.Text.RegularExpressions;
using Pantry.Api.Common;

namespace Pantry.Api.Products;

public static partial class FoodNames
{
    /// <summary>
    /// Whether a USDA food is the one we asked for. The first word of the guess says what it is ("milk whole"),
    /// and USDA puts that at the start too: "Milk, whole", or after a group as in "Fish, salmon". So
    /// "Cheese, mozzarella, whole milk" doesn't count as milk. Word endings may differ.
    /// </summary>
    public static bool SameFood(string guess, string found)
    {
        var main = Words(guess).FirstOrDefault();
        return main is not null && found.Split(',').Take(2).Any(part => Words(part).Take(1).Any(w => Alike(main, w)));
    }

    /// <summary>Looser check for names in the shop's own language, where the first word can be a brand.</summary>
    public static bool ShareAWord(string guess, string found)
    {
        var words = Words(found).ToList();
        return Words(guess).Any(g => words.Any(w => Alike(g, w)));
    }

    /// <summary>
    /// Whether a plain food is what a receipt line means: the guess has all its words, and starts with one of them.
    /// So "Milk" fits "milk whole" but not "almond milk".
    /// </summary>
    public static bool Fits(string plainFood, string guess)
    {
        var name = Words(plainFood).ToList();
        var guessed = Words(guess).ToList();
        return name.Count > 0 && guessed.Count > 0
                              && name.All(n => guessed.Any(g => Alike(n, g))) && name.Any(n => Alike(n, guessed[0]));
    }

    private static bool Alike(string a, string b)
    {
        var common = a.Zip(b).TakeWhile(p => p.First == p.Second).Count();
        return common >= 4 || common == Math.Min(a.Length, b.Length);
    }

    public static IEnumerable<string> Words(string text) =>
        NotLetters().Split(TextNormalizer.Fold(text)).Where(w => w.Length >= 3);

    [GeneratedRegex(@"\P{L}+")]
    private static partial Regex NotLetters();
}
