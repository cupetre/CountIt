using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using Pantry.Api.Common;
using Pantry.Api.Data;

namespace Pantry.Api.Feedback;

public record FeedbackRequest(FeedbackKind Kind, string? Text, string? Page);
public record FeedbackResponse(Guid Id, FeedbackKind Kind, string Text, string? Page, string From, DateTimeOffset SentAt, bool Done);
public record FeedbackDoneRequest(bool Done);

public static class FeedbackEndpoints
{
    public const int MaxLength = 4000;

    public static void MapFeedback(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/feedback").WithTags("Feedback").RequireAuthorization();

        group.MapPost("", async Task<Results<Created, ValidationProblem>> (
            FeedbackRequest request, CurrentUser user, PantryDbContext db, IClock clock, CancellationToken ct) =>
        {
            var text = request.Text?.Trim() ?? "";
            if (text.Length is 0 or > MaxLength)
                return TypedResults.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["text"] = [text.Length == 0 ? "Write what happened or what you'd like." : $"Keep it under {MaxLength} characters."],
                });
            var page = request.Page?.Trim() is { Length: > 0 } p ? p[..Math.Min(p.Length, 200)] : null;
            var note = new FeedbackNote { UserId = user.Id, Kind = request.Kind, Text = text, Page = page, SentAt = clock.UtcNow };
            db.Feedback.Add(note);
            await db.SaveChangesAsync(ct);
            return TypedResults.Created($"/api/feedback/{note.Id}");
        });

        var owner = group.MapGroup("").AddEndpointFilter(async (ctx, next) =>
        {
            var services = ctx.HttpContext.RequestServices;
            var id = services.GetRequiredService<CurrentUser>().Id;
            return await services.GetRequiredService<PantryDbContext>().Users.AnyAsync(u => u.Id == id && u.IsOwner)
                ? await next(ctx)
                : TypedResults.Problem("Only the owner reads feedback.", statusCode: 403);
        });

        // Newest first. open=true leaves out what's already handled.
        owner.MapGet("", async (bool? open, PantryDbContext db, CancellationToken ct) =>
            TypedResults.Ok(await (
                from f in db.Feedback
                join u in db.Users on f.UserId equals u.Id
                where open != true || !f.Done
                orderby f.SentAt descending, f.Id descending
                select new FeedbackResponse(f.Id, f.Kind, f.Text, f.Page, u.Email ?? "", f.SentAt, f.Done)).ToListAsync(ct)));

        owner.MapPatch("/{id:guid}", async Task<Results<NoContent, NotFound>> (
            Guid id, FeedbackDoneRequest request, PantryDbContext db, CancellationToken ct) =>
            await db.Feedback.Where(f => f.Id == id).ExecuteUpdateAsync(s => s.SetProperty(f => f.Done, request.Done), ct) > 0
                ? TypedResults.NoContent()
                : TypedResults.NotFound());
    }
}
