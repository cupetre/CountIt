using Microsoft.EntityFrameworkCore;
using Pantry.Api.Data;

namespace Pantry.Api.Receipts;

/// <summary>Reads queued receipts, one at a time.</summary>
public class ReceiptWorker(ReceiptQueue queue, IServiceScopeFactory scopes) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        await RequeueUnfinishedAsync(ct);
        await foreach (var id in queue.ReadAllAsync(ct))
        {
            using var scope = scopes.CreateScope();
            await scope.ServiceProvider.GetRequiredService<ReceiptProcessor>().ProcessAsync(id, ct);
        }
    }

    private async Task RequeueUnfinishedAsync(CancellationToken ct)
    {
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<PantryDbContext>();
        await db.Receipts.Where(r => r.Status == ReceiptStatus.Parsing)
            .ExecuteUpdateAsync(s => s.SetProperty(r => r.Status, ReceiptStatus.Uploaded), ct);
        foreach (var id in await db.Receipts.Where(r => r.Status == ReceiptStatus.Uploaded).Select(r => r.Id).ToListAsync(ct))
            queue.Enqueue(id);
    }
}
