using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml;

namespace Pantry.Api.Recipes;

/// <summary>A recipe that was read from somewhere but not saved yet.</summary>
public record RecipeDraft(
    string Title, int Servings, int? Minutes, List<string> Ingredients, List<string> Steps, string? SourceUrl = null);

public static partial class RecipeReader
{
    /// <summary>Recipe sites publish their recipes as schema.org data for search engines. Null when a page has none.</summary>
    public static RecipeDraft? FromHtml(string html)
    {
        foreach (Match script in JsonScripts().Matches(html))
        {
            try
            {
                // Some sites leave raw line breaks inside texts, which JSON doesn't allow.
                using var json = JsonDocument.Parse(ControlCharacters().Replace(script.Groups[1].Value, " "));
                if (Find(json.RootElement) is { } recipe) return Map(recipe);
            }
            catch (JsonException)
            {
                // A broken block on the page. The next one may hold the recipe.
            }
        }
        return null;
    }

    /// <summary>Sorts a copied caption or message into title, ingredients and steps.</summary>
    public static RecipeDraft FromText(string text)
    {
        string title = "";
        List<string> ingredients = [], steps = [];
        List<string>? section = null;
        foreach (var raw in Emoji().Replace(text, "").Split('\n'))
        {
            var line = Hashtags().Replace(raw, "").Trim();
            if (line.Length == 0) continue;
            if (IngredientsHeading().IsMatch(line)) section = ingredients;
            else if (StepsHeading().IsMatch(line)) section = steps;
            else if (title.Length == 0) title = line;
            else
            {
                var isStep = section == steps || (section is null && (Numbering().IsMatch(line) || Ingredient.Parse(line).Quantity is null));
                if (isStep) steps.Add(Numbering().Replace(line, ""));
                else ingredients.Add(line.TrimStart('-', '–', '•', '*', '·', ' '));
            }
        }
        return new(title, 1, null, ingredients, steps);
    }

    /// <summary>The readable text of a web page, without scripts, menus and footers. Shortened, to keep reading it cheap.</summary>
    public static string PageText(string html)
    {
        var text = Hidden().Replace(html, " ");
        text = LineEnds().Replace(BlockEnds().Replace(text, "\n"), "\n");
        text = WebUtility.HtmlDecode(Tags().Replace(text, " "));
        var lines = text.Split('\n').Select(l => Spaces().Replace(l, " ").Trim()).Where(l => l.Length > 0);
        var joined = string.Join('\n', lines);
        return joined.Length > 30_000 ? joined[..30_000] : joined;
    }

    private static JsonElement? Find(JsonElement e)
    {
        if (e.ValueKind == JsonValueKind.Array)
            return e.EnumerateArray().Select(Find).FirstOrDefault(found => found is not null);
        if (e.ValueKind != JsonValueKind.Object) return null;
        if (e.TryGetProperty("@type", out var type) && Texts(type).Contains("Recipe")) return e;
        return e.EnumerateObject().Select(p => Find(p.Value)).FirstOrDefault(found => found is not null);
    }

    private static RecipeDraft Map(JsonElement r)
    {
        IEnumerable<string> Of(string name) => r.TryGetProperty(name, out var value) ? Texts(value) : [];
        var servings = Of("recipeYield").Select(y => Digits().Match(y)).FirstOrDefault(m => m.Success)?.Value;
        return new(
            Of("name").Select(Plain).FirstOrDefault() ?? "", int.TryParse(servings, out var s) ? Math.Clamp(s, 1, 100) : 1,
            Minutes(Of("totalTime").FirstOrDefault()), Of("recipeIngredient").Select(Plain).Where(i => i.Length > 0).ToList(),
            Of("recipeInstructions").SelectMany(t => LineEnds().Replace(t, "\n").Split('\n')).Select(Plain).Where(t => t.Length > 0).ToList());
    }

    /// <summary>All texts in a value, which can be one text, a list, or steps inside sections.</summary>
    private static IEnumerable<string> Texts(JsonElement e) => e.ValueKind switch
    {
        JsonValueKind.String => [e.GetString()!],
        JsonValueKind.Number => [e.ToString()],
        JsonValueKind.Array => e.EnumerateArray().SelectMany(Texts),
        JsonValueKind.Object when e.TryGetProperty("itemListElement", out var items) => Texts(items),
        JsonValueKind.Object when e.TryGetProperty("text", out var text) => Texts(text),
        _ => [],
    };

    private static string Plain(string html) => Spaces().Replace(WebUtility.HtmlDecode(Tags().Replace(html, " ")), " ").Trim();

    private static int? Minutes(string? duration)
    {
        try
        {
            return duration is null ? null : (int)XmlConvert.ToTimeSpan(duration).TotalMinutes is > 0 and var m ? m : null;
        }
        catch (Exception e) when (e is FormatException or OverflowException)
        {
            return null;
        }
    }

    [GeneratedRegex(@"<script[^>]*ld\+json[^>]*>(.*?)</script>", RegexOptions.Singleline | RegexOptions.IgnoreCase)]
    private static partial Regex JsonScripts();

    [GeneratedRegex(@"[\x00-\x1F]")]
    private static partial Regex ControlCharacters();

    [GeneratedRegex(@"<br\s*/?>|</p>|</li>", RegexOptions.IgnoreCase)]
    private static partial Regex LineEnds();

    [GeneratedRegex(@"<(script|style|noscript|svg|nav|header|footer|aside|form|iframe)\b.*?</\1>", RegexOptions.Singleline | RegexOptions.IgnoreCase)]
    private static partial Regex Hidden();

    [GeneratedRegex(@"</(h[1-6]|div|section|article|ul|ol|tr)>", RegexOptions.IgnoreCase)]
    private static partial Regex BlockEnds();

    [GeneratedRegex("<[^>]+>")]
    private static partial Regex Tags();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();

    [GeneratedRegex(@"\d+")]
    private static partial Regex Digits();

    [GeneratedRegex(@"[\p{Cs}️‍]")]
    private static partial Regex Emoji();

    [GeneratedRegex(@"#\w+")]
    private static partial Regex Hashtags();

    [GeneratedRegex(@"^\d+[.)]\s+")]
    private static partial Regex Numbering();

    [GeneratedRegex(@"^(ingredients|sestavine|sastojci|состојки)\W*$", RegexOptions.IgnoreCase)]
    private static partial Regex IngredientsHeading();

    [GeneratedRegex(@"^(method|instructions|directions|steps|preparation|priprava|postopek|priprema|подготовка)\W*$", RegexOptions.IgnoreCase)]
    private static partial Regex StepsHeading();
}
