using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.Data;
using Microsoft.EntityFrameworkCore;
using Pantry.Api.Common;
using Pantry.Api.Data;

namespace Pantry.Api.Auth;

public record MeResponse(Guid Id, string Email);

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

        // Without a fixed place for the cookie keys, every redeploy would sign the user out.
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
            if (ctx.HttpContext.Request.Path.Value!.EndsWith("/register", StringComparison.OrdinalIgnoreCase))
            {
                var db = ctx.HttpContext.RequestServices.GetRequiredService<PantryDbContext>();
                if (await db.Users.AnyAsync())
                    return TypedResults.Problem("This app already has an owner.", statusCode: 403);

                // On a server anyone can reach, only the owner named in its settings may create the account.
                var owner = ctx.HttpContext.RequestServices.GetRequiredService<IConfiguration>()["Auth:OwnerEmail"];
                var request = ctx.Arguments.OfType<RegisterRequest>().FirstOrDefault();
                if (owner is { Length: > 0 } && !string.Equals(request?.Email?.Trim(), owner.Trim(), StringComparison.OrdinalIgnoreCase))
                    return TypedResults.Problem("This app belongs to someone else.", statusCode: 403);
            }
            return await next(ctx);
        });

        group.MapPost("/logout", async (SignInManager<AppUser> signIn) =>
        {
            await signIn.SignOutAsync();
            return TypedResults.NoContent();
        }).RequireAuthorization();

        group.MapGet("/me", async Task<Results<Ok<MeResponse>, UnauthorizedHttpResult>>
            (CurrentUser current, PantryDbContext db) =>
        {
            var email = await db.Users.Where(u => u.Id == current.Id).Select(u => u.Email).SingleOrDefaultAsync();
            return email is null ? TypedResults.Unauthorized() : TypedResults.Ok(new MeResponse(current.Id, email));
        }).RequireAuthorization();
    }
}
