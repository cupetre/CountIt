using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.Data;
using Microsoft.EntityFrameworkCore;
using Pantry.Api.Common;
using Pantry.Api.Data;

namespace Pantry.Api.Auth;

/// <summary>Since: the day the account was made, the first day there can be anything to look back on.</summary>
public record MeResponse(Guid Id, string Email, bool IsOwner, DateOnly Since);
public record InviteRequest(string Email);
public record InviteResponse(string Email, DateTimeOffset InvitedAt, bool Joined);

public static class AuthEndpoints
{
    public static void AddPantryAuth(this WebApplicationBuilder builder)
    {
        builder.Services.AddAuthorization();
        builder.Services.AddIdentityApiEndpoints<AppUser>(o =>
        {
            // Length beats character rules.
            o.Password.RequiredLength = 10;
            o.Password.RequireDigit = o.Password.RequireUppercase = false;
            o.Password.RequireLowercase = o.Password.RequireNonAlphanumeric = false;
            o.User.RequireUniqueEmail = true;
        }).AddEntityFrameworkStores<PantryDbContext>();
        builder.Services.ConfigureApplicationCookie(o =>
        {
            o.Cookie.SameSite = SameSiteMode.Strict;
            o.Cookie.HttpOnly = true;
            o.Cookie.SecurePolicy = CookieSecurePolicy.Always;
            o.ExpireTimeSpan = TimeSpan.FromDays(30);
            o.SlidingExpiration = true;
        });
        builder.Services.AddHttpContextAccessor();
        builder.Services.AddScoped<CurrentUser>();

        // Without a fixed place for the cookie keys, every redeploy would sign everyone out.
        if (builder.Configuration["Storage:KeysPath"] is { Length: > 0 } keysPath)
            builder.Services.AddDataProtection()
                .SetApplicationName("pantry")
                .PersistKeysToFileSystem(new DirectoryInfo(keysPath));
    }

    public static void MapAuth(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/auth").WithTags("Auth");

        group.MapIdentityApi<AppUser>().AddEndpointFilter(async (ctx, next) =>
        {
            if (!ctx.HttpContext.Request.Path.Value!.EndsWith("/register", StringComparison.OrdinalIgnoreCase))
                return await next(ctx);

            var services = ctx.HttpContext.RequestServices;
            var db = services.GetRequiredService<PantryDbContext>();
            var email = Invite.Clean(ctx.Arguments.OfType<RegisterRequest>().FirstOrDefault()?.Email ?? "");

            // The owner is the email in the server's settings. On a laptop without one, the first account is the owner.
            var ownerEmail = services.GetRequiredService<IConfiguration>()["Auth:OwnerEmail"];
            var isOwner = ownerEmail is { Length: > 0 }
                ? email == Invite.Clean(ownerEmail)
                : !await db.Users.AnyAsync();
            if (!isOwner && !await db.Invites.AnyAsync(i => i.Email == email))
                return TypedResults.Problem("Only invited people can make an account here. Ask the owner to invite you.", statusCode: 403);

            var result = await next(ctx);
            var now = services.GetRequiredService<IClock>().UtcNow;
            await db.Users.Where(u => u.NormalizedEmail == email.ToUpperInvariant() && u.CreatedAt == null)
                .ExecuteUpdateAsync(s => s.SetProperty(u => u.CreatedAt, now));
            if (isOwner)
                await db.Users.Where(u => u.NormalizedEmail == email.ToUpperInvariant())
                    .ExecuteUpdateAsync(s => s.SetProperty(u => u.IsOwner, true));
            return result;
        });

        group.MapPost("/logout", async (SignInManager<AppUser> signIn) =>
        {
            await signIn.SignOutAsync();
            return TypedResults.NoContent();
        }).RequireAuthorization();

        group.MapGet("/me", async Task<Results<Ok<MeResponse>, UnauthorizedHttpResult>>
            (CurrentUser current, PantryDbContext db, IClock clock) =>
        {
            var me = await db.Users.Where(u => u.Id == current.Id)
                .Select(u => new { u.Id, u.Email, u.IsOwner, u.CreatedAt }).SingleOrDefaultAsync();
            return me is null
                ? TypedResults.Unauthorized()
                : TypedResults.Ok(new MeResponse(me.Id, me.Email!, me.IsOwner, clock.ToLocalDate(me.CreatedAt ?? clock.UtcNow)));
        }).RequireAuthorization();

        MapInvites(app);
    }

    private static void MapInvites(IEndpointRouteBuilder app)
    {
        var invites = app.MapGroup("/api/invites").WithTags("Invites").RequireAuthorization()
            .AddEndpointFilter(async (ctx, next) =>
            {
                var services = ctx.HttpContext.RequestServices;
                var id = services.GetRequiredService<CurrentUser>().Id;
                return await services.GetRequiredService<PantryDbContext>().Users.AnyAsync(u => u.Id == id && u.IsOwner)
                    ? await next(ctx)
                    : TypedResults.Problem("Only the owner can invite people.", statusCode: 403);
            });

        invites.MapGet("", async (PantryDbContext db, CancellationToken ct) =>
        {
            var joined = await db.Users.Select(u => u.NormalizedEmail).ToListAsync(ct);
            var list = await db.Invites.AsNoTracking().OrderBy(i => i.InvitedAt).ToListAsync(ct);
            return TypedResults.Ok(list.Select(i => new InviteResponse(i.Email, i.InvitedAt, joined.Contains(i.Email.ToUpperInvariant()))).ToList());
        });

        invites.MapPost("", async Task<Results<Created<InviteResponse>, ValidationProblem, ProblemHttpResult>>
            (InviteRequest request, PantryDbContext db, IClock clock, CancellationToken ct) =>
        {
            var email = Invite.Clean(request.Email ?? "");
            if (email.Length > 254 || !new EmailAddressAttribute().IsValid(email) || !email.Contains('.'))
                return TypedResults.ValidationProblem(new Dictionary<string, string[]> { ["email"] = ["That doesn't look like an email address."] });
            if (await db.Invites.AnyAsync(i => i.Email == email, ct))
                return TypedResults.Problem("That email is already invited.", statusCode: 409);

            var invite = new Invite { Email = email, InvitedAt = clock.UtcNow };
            db.Invites.Add(invite);
            await db.SaveChangesAsync(ct);
            var joined = await db.Users.AnyAsync(u => u.NormalizedEmail == email.ToUpperInvariant(), ct);
            return TypedResults.Created($"/api/invites/{Uri.EscapeDataString(email)}", new InviteResponse(email, invite.InvitedAt, joined));
        });

        // Takes back an invite nobody has used yet. Accounts already made stay.
        invites.MapDelete("/{email}", async Task<Results<NoContent, NotFound, ProblemHttpResult>>
            (string email, PantryDbContext db, CancellationToken ct) =>
        {
            email = Invite.Clean(email);
            if (await db.Users.AnyAsync(u => u.NormalizedEmail == email.ToUpperInvariant(), ct))
                return TypedResults.Problem("This person already has an account.", statusCode: 409);
            return await db.Invites.Where(i => i.Email == email).ExecuteDeleteAsync(ct) > 0
                ? TypedResults.NoContent()
                : TypedResults.NotFound();
        });
    }
}
