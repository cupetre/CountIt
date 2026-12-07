using System.Text.Json;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using Pantry.Api.Claude;
using Pantry.Api.Common;
using Pantry.Api.Data;
using Pantry.Api.Receipts;
using Pantry.Api.Tracking;

namespace Pantry.Api.Recipes;

public record RecipeRequest(
    string? Title, int? Servings, int? Minutes, List<string>? Ingredients, List<string>? Steps, string? SourceUrl)
{
    public Dictionary<string, string[]> Errors()
    {
        var errors = new Dictionary<string, string[]>();
        if (Title?.Trim().Length is not (> 0 and <= 200)) errors["title"] = ["Give the recipe a name."];
        if (Servings is not (>= 1 and <= 100)) errors["servings"] = ["Enter how many people it serves."];
        if (Minutes is < 0 or > 10_000) errors["minutes"] = ["That time can't be right."];
        if (Lines(Ingredients).Count is not (> 0 and <= 200)) errors["ingredients"] = ["Add at least one ingredient."];
        if (Lines(Steps).Count > 200) errors["steps"] = ["That's too many steps."];
        return errors;
    }

    public void ApplyTo(Recipe recipe)
    {
        (recipe.Title, recipe.Servings, recipe.Minutes) = (Title!.Trim(), Servings!.Value, Minutes);
        (recipe.Ingredients, recipe.Steps) = (Lines(Ingredients), Lines(Steps));
        // Shown as a link later, so it has to be a web address.
        recipe.SourceUrl = RecipeEndpoints.WebAddress(SourceUrl)?.ToString();
    }

    private static List<string> Lines(List<string>? lines) =>
        (lines ?? []).Select(l => l.Trim()).Where(l => l.Length > 0).ToList();
}

public record RecipeSummary(Guid Id, string Title, int? Minutes, MacroTotals PerServing, int AtHome, int IngredientCount);

public record RecipeResponse(
    Guid Id, string Title, int Servings, int? Minutes, IReadOnlyList<IngredientResponse> Ingredients,
    IReadOnlyList<string> Steps, string? SourceUrl, MacroTotals PerServing);

public record ReadLinkRequest(string? Url);
public record ReadTextRequest(string? Text);

public static class RecipeEndpoints
{
    private static readonly string[] VideoSites = ["tiktok.com", "instagram.com", "facebook.com", "youtube.com", "youtu.be"];

    public static void AddRecipes(this WebApplicationBuilder builder)
    {
        builder.Services.AddHttpClient<PageFetcher>(PageFetcher.Configure).ConfigurePrimaryHttpMessageHandler(PageFetcher.CreateHandler);
        builder.Services.AddScoped<RecipeMatcher>();
        builder.Services.AddScoped<RecipeAi>();
    }

    public static void MapRecipes(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/recipes").WithTags("Recipes").RequireAuthorization();
        group.MapGet("/", List);
        group.MapGet("/{id:guid}", Get);
        group.MapPost("/", Create);
        group.MapPut("/{id:guid}", Update);
        group.MapDelete("/{id:guid}", async (Guid id, CurrentUser user, PantryDbContext db, CancellationToken ct) =>
        {
            await db.Recipes.Where(r => r.Id == id && r.UserId == user.Id).ExecuteDeleteAsync(ct);
            return TypedResults.NoContent();
        });
        group.MapPost("/read-link", ReadLink);
        group.MapPost("/read-text", async Task<Results<Ok<RecipeDraft>, ProblemHttpResult>> (
            ReadTextRequest request, RecipeAi ai, ClaudeAllowance allowance, CurrentUser user, ILoggerFactory logs, CancellationToken ct) =>
        {
            if (request.Text?.Length is not (> 0 and <= 20_000)) return Unreadable("Paste the recipe text first.");
            // With today's AI readings used up, the free reader does what it can.
            var draft = ai.Available && await allowance.TryUseAsync(user.Id, ct) ? await WithAiAsync(ai, request.Text, logs, ct) : null;
            return TypedResults.Ok(draft ?? RecipeReader.FromText(request.Text));
        });
        group.MapPost("/read-photo", ReadPhoto).DisableAntiforgery();
    }

    public static Uri? WebAddress(string? text) =>
        Uri.TryCreate(text?.Trim(), UriKind.Absolute, out var url) && url.Scheme is "http" or "https" ? url : null;

    private static ProblemHttpResult Unreadable(string message) =>
        TypedResults.Problem(message, statusCode: StatusCodes.Status422UnprocessableEntity);

    private static async Task<Ok<List<RecipeSummary>>> List(
        CurrentUser user, PantryDbContext db, RecipeMatcher matcher, CancellationToken ct)
    {
        var summaries = new List<RecipeSummary>();
        foreach (var r in await db.Recipes.AsNoTracking().Where(r => r.UserId == user.Id).OrderByDescending(r => r.Id).ToListAsync(ct))
        {
            var (ingredients, perServing) = await matcher.MatchAsync(r, ct);
            summaries.Add(new(r.Id, r.Title, r.Minutes, perServing, ingredients.Count(i => i.AtHome is not null), ingredients.Count));
        }
        return TypedResults.Ok(summaries);
    }

    private static async Task<Results<Ok<RecipeResponse>, NotFound>> Get(
        Guid id, CurrentUser user, PantryDbContext db, RecipeMatcher matcher, CancellationToken ct)
    {
        var r = await db.Recipes.AsNoTracking().SingleOrDefaultAsync(r => r.Id == id && r.UserId == user.Id, ct);
        if (r is null) return TypedResults.NotFound();
        var (ingredients, perServing) = await matcher.MatchAsync(r, ct);
        return TypedResults.Ok(new RecipeResponse(r.Id, r.Title, r.Servings, r.Minutes, ingredients, r.Steps, r.SourceUrl, perServing));
    }

    private static async Task<Results<Created, ValidationProblem>> Create(
        RecipeRequest request, CurrentUser user, PantryDbContext db, CancellationToken ct)
    {
        if (request.Errors() is { Count: > 0 } errors) return TypedResults.ValidationProblem(errors);
        var recipe = new Recipe { UserId = user.Id, Title = "", Ingredients = [], Steps = [] };
        request.ApplyTo(recipe);
        db.Recipes.Add(recipe);
        await db.SaveChangesAsync(ct);
        return TypedResults.Created($"/api/recipes/{recipe.Id}");
    }

    private static async Task<Results<NoContent, NotFound, ValidationProblem>> Update(
        Guid id, RecipeRequest request, CurrentUser user, PantryDbContext db, CancellationToken ct)
    {
        if (request.Errors() is { Count: > 0 } errors) return TypedResults.ValidationProblem(errors);
        var recipe = await db.Recipes.SingleOrDefaultAsync(r => r.Id == id && r.UserId == user.Id, ct);
        if (recipe is null) return TypedResults.NotFound();
        request.ApplyTo(recipe);
        await db.SaveChangesAsync(ct);
        return TypedResults.NoContent();
    }

    private static async Task<Results<Ok<RecipeDraft>, ProblemHttpResult>> ReadLink(
        ReadLinkRequest request, PageFetcher pages, RecipeAi ai, ClaudeAllowance allowance, CurrentUser user,
        ILoggerFactory logs, CancellationToken ct)
    {
        if (WebAddress(request.Url) is not { } url) return Unreadable("That isn't a web link. It should start with https://.");
        if (VideoSites.Any(s => url.Host == s || url.Host.EndsWith("." + s)))
            return Unreadable("Video apps don't share their recipes by link. Copy the caption and paste it as text, or upload a screenshot.");
        try
        {
            // Recipe sites publish their recipes as data, which is free and exact. Other pages go to Claude as text.
            var html = await pages.GetAsync(url, ct);
            if (RecipeReader.FromHtml(html) is { Ingredients.Count: > 0 } published)
                return TypedResults.Ok(published with { SourceUrl = url.ToString() });
            if (ai.Available && !await allowance.TryUseAsync(user.Id, ct))
                return Unreadable(ClaudeAllowance.UsedUp(allowance.DailyLimit) + " Copy the recipe's text and paste it instead.");
            var draft = ai.Available ? await WithAiAsync(ai, RecipeReader.PageText(html), logs, ct) : null;
            return draft is not null
                ? TypedResults.Ok(draft with { SourceUrl = url.ToString() })
                : Unreadable(ai.Available
                    ? "There's no recipe on that page."
                    : "That page doesn't share its recipe in a readable way. Copy the text and paste it instead.");
        }
        catch (Exception e) when (e is HttpRequestException or InvalidOperationException
                                      || (e is TaskCanceledException && !ct.IsCancellationRequested))
        {
            return Unreadable("That page couldn't be opened. Copy the recipe's text and paste it instead.");
        }
    }

    /// <summary>Claude's reading, or null without a key, when it is down, or when it found no recipe.</summary>
    private static async Task<RecipeDraft?> WithAiAsync(RecipeAi ai, string text, ILoggerFactory logs, CancellationToken ct)
    {
        if (!ai.Available) return null;
        try
        {
            return await ai.ReadTextAsync(text, ct);
        }
        catch (Exception e) when (e is ClaudeUnavailableException or ClaudeRequestException or JsonException)
        {
            logs.CreateLogger("Recipes").LogWarning(e, "Claude could not read a recipe, so the free reader is used");
            return null;
        }
    }

    private static async Task<Results<Ok<RecipeDraft>, ProblemHttpResult>> ReadPhoto(
        IFormFile file, RecipeAi reader, ClaudeAllowance allowance, CurrentUser user, CancellationToken ct)
    {
        if (file.Length > 15 * 1024 * 1024) return Unreadable("The file is larger than 15 MB.");
        if (!file.ContentType.StartsWith("image/") && file.ContentType != "application/pdf") return Unreadable("Upload a picture or a PDF.");
        if (reader.Available && !await allowance.TryUseAsync(user.Id, ct))
            return Unreadable(ClaudeAllowance.UsedUp(allowance.DailyLimit) + " Paste the recipe's text instead.");
        using var buffer = new MemoryStream();
        await file.CopyToAsync(buffer, ct);
        try
        {
            return await reader.ReadPictureAsync(buffer.ToArray(), file.ContentType, ct) is { } draft
                ? TypedResults.Ok(draft)
                : Unreadable("There's no recipe in that picture.");
        }
        catch (Exception e) when (e is ClaudeRequestException or UnreadableImageException)
        {
            return Unreadable(e.Message);
        }
        catch (Exception e) when (e is ClaudeUnavailableException or JsonException)
        {
            return Unreadable("The picture couldn't be read right now. Try again in a minute.");
        }
    }
}
