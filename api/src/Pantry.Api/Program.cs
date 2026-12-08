using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.FileProviders;
using Microsoft.OpenApi;
using Pantry.Api.Auth;
using Pantry.Api.Common;
using Pantry.Api.Data;
using Pantry.Api.Feedback;
using Pantry.Api.Inventory;
using Pantry.Api.Products;
using Pantry.Api.Receipts;
using Pantry.Api.Recipes;
using Pantry.Api.Stats;
using Pantry.Api.Tracking;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<IClock, LjubljanaClock>();
// No Kerberos here. Without this, the database driver looks for the Kerberos library on every start and logs that it's missing.
builder.Services.AddDbContext<PantryDbContext>(o => o.UseNpgsql(
    new Npgsql.NpgsqlConnectionStringBuilder(builder.Configuration.GetConnectionString("Db")) { GssEncryptionMode = Npgsql.GssEncryptionMode.Disable }
        .ConnectionString));
builder.AddPantryAuth();
builder.AddProducts();
builder.AddReceipts();
builder.AddRecipes();
builder.Services.AddScoped<InventoryService>();
builder.Services.AddScoped<FoodAdder>();
builder.Services.AddScoped<FoodEditor>();
builder.Services.AddScoped<FoodLog>();
builder.Services.AddScoped<MealImporter>();
builder.Services.AddOpenApi(o => o.AddSchemaTransformer((schema, _, _) =>
{
    // An enum that is optional somewhere would otherwise list "null" as one of its values everywhere.
    if (schema.Enum?.Where(v => v?.GetValueKind() == JsonValueKind.String && !v.IsJsonNullSentinel()).ToList() is { } values) schema.Enum = values;
    return Task.CompletedTask;
}));
builder.Services.ConfigureHttpJsonOptions(o =>
{
    o.SerializerOptions.Converters.Add(new JsonStringEnumConverter());
    // Plain numbers in the OpenAPI schema, so the generated TypeScript types say "number".
    o.SerializerOptions.NumberHandling = JsonNumberHandling.Strict;
});

var app = builder.Build();

using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<PantryDbContext>();
    await db.Database.MigrateAsync();
    if (app.Configuration.GetValue("Catalogue:SeedPlainFoods", true)) await PlainFoods.SeedAsync(db, default);
    await Invites.SeedAsync(db, app.Configuration["Auth:InviteEmails"], scope.ServiceProvider.GetRequiredService<IClock>(), default);
}

// dotnet run --project api/src/Pantry.Api -- import-catalogue [file or address]
if (args is ["import-catalogue", ..])
{
    using var scope = app.Services.CreateScope();
    var kept = await scope.ServiceProvider.GetRequiredService<CatalogueImporter>()
        .ImportAsync(args.ElementAtOrDefault(1) ?? CatalogueImporter.Source, Console.WriteLine, default);
    Console.WriteLine($"Done: {kept:N0} products.");
    return;
}

// dotnet run --project api/src/Pantry.Api -- import-meals [file]
// Restaurant dishes, added as the owner's meals. Without a file, the list that comes with the app.
if (args is ["import-meals", ..])
{
    using var scope = app.Services.CreateScope();
    var result = await scope.ServiceProvider.GetRequiredService<MealImporter>()
        .ImportAsync(MealImporter.ReadFile(args.ElementAtOrDefault(1)), default);
    Console.WriteLine($"Done: {result.Added} dishes added, {result.Updated} updated, {result.Unchanged} unchanged.");
    return;
}

if (app.Environment.IsDevelopment()) app.MapOpenApi();

// The finished web app, when there is one. Saves running a separate web server on the laptop.
if (app.Configuration["Web:Root"] is { Length: > 0 } webRoot && Directory.Exists(webRoot))
{
    var files = new StaticFileOptions
    {
        FileProvider = new PhysicalFileProvider(Path.GetFullPath(webRoot)),
        // File names change with every build, except these, which must always be checked for a newer version.
        OnPrepareResponse = c =>
        {
            if (c.File.Name is "index.html" or "ngsw.json" or "ngsw-worker.js" or "manifest.webmanifest")
                c.Context.Response.Headers.CacheControl = "no-cache";
        },
    };
    app.UseStaticFiles(files);
    // Every page address gets the app. Paths with a dot are files, and an unknown /api address stays "not found".
    app.MapFallbackToFile("index.html", files);
    app.Map("/api/{**rest}", () => Results.NotFound());
}

app.MapGet("/api/health", () => TypedResults.Ok(new HealthResponse("ok")));

app.MapAuth();
app.MapProducts();
app.MapReceipts();
app.MapInventory();
app.MapRecipes();
app.MapNutrition();
app.MapFoodLog();
app.MapMeals();
app.MapStats();
app.MapFeedback();

app.Run();

public record HealthResponse(string Status);

public partial class Program;
