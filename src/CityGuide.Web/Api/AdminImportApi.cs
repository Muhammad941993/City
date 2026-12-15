using System.Text;
using CityGuide.Web.Data;
using CityGuide.Web.Services;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace CityGuide.Web.Api;

// ---------- shapes ----------

public record ImportCategory(string Name, List<string> Children);

public record ImportBatch(Guid BatchId, int Count, string DateText);

public record AdminImportInfo(List<ImportCategory> Categories, List<string> Areas, List<ImportBatch> Batches, int MaxRows, int MaxMegabytes);

public record ImportIssueRow(int Line, string Name, string Reason);

/// <summary>
/// What a CSV file would do. Nothing is saved yet: <see cref="Token"/> (null when there is nothing valid to add) is the
/// key to confirm with, valid for 30 minutes.
/// </summary>
public record AdminImportPreview(
    string? FileError, int ValidCount, int ErrorCount, int DuplicateCount, List<ImportIssueRow> Issues, List<ImportIssueRow> Warnings,
    int WarningCount, string? Token);

public record ImportConfirmBody(string? Token);

public record ImportTemplate(string FileName, string Content);

/// <summary>Bulk import of places from a CSV file: preview first, save only on confirm, undo per batch (decision 038).</summary>
public static class AdminImportApi
{
    private static readonly TimeSpan KeepFor = TimeSpan.FromMinutes(30);
    private const int ShownRows = 200;

    public static void MapAdminImport(this RouteGroupBuilder secure)
    {
        var g = secure.MapGroup("/import");
        g.MapGet("", Info);
        g.MapGet("/template", () => new ImportTemplate("places-template.csv", Encoding.UTF8.GetString(PlaceImport.Template())));
        g.MapPost("/preview", Preview).DisableAntiforgery();
        g.MapPost("/confirm", Confirm);
        g.MapPost("/undo/{batchId:guid}", Undo);
    }

    private static string CacheKey(string token) => "place-import:" + token;

    private static async Task<AdminImportInfo> Info(AppDbContext db, PlaceImport import, CityClock clock)
    {
        var categories = await db.Categories.AsNoTracking().Include(c => c.Children)
            .Where(c => c.ParentId == null).OrderBy(c => c.SortOrder).ThenBy(c => c.Name).ToListAsync();
        var areas = await db.Areas.AsNoTracking().OrderBy(a => a.SortOrder).ThenBy(a => a.Name).Select(a => a.Name).ToListAsync();
        var batches = await import.RecentBatchesAsync();
        return new AdminImportInfo(
            categories.Select(c => new ImportCategory(c.Name, c.Children.OrderBy(x => x.SortOrder).Select(x => x.Name).ToList())).ToList(),
            areas,
            batches.Select(b => new ImportBatch(b.BatchId, b.Count, Fmt.Date(clock.ToLocal(b.CreatedAt)))).ToList(),
            PlaceImport.MaxRows, PlaceImport.MaxBytes / (1024 * 1024));
    }

    private static async Task<Results<Ok<AdminImportPreview>, BadRequest<ActionMessage>>> Preview(
        HttpContext ctx, PlaceImport import, IMemoryCache cache)
    {
        // The file limit is checked below; this leaves room for the form overhead.
        if (ctx.Features.Get<IHttpMaxRequestBodySizeFeature>() is { IsReadOnly: false } limit)
            limit.MaxRequestBodySize = PlaceImport.MaxBytes + 512 * 1024;

        IFormFile? file;
        try { file = (await ctx.Request.ReadFormAsync()).Files.GetFile("file"); }
        catch (Exception ex) when (ex is InvalidDataException or BadHttpRequestException or IOException)
        {
            return TypedResults.BadRequest(new ActionMessage("الملف أكبر من 2 ميجا."));
        }
        if (file is null || file.Length == 0)
            return TypedResults.BadRequest(new ActionMessage("اختار ملف CSV الأول."));
        if (file.Length > PlaceImport.MaxBytes)
            return TypedResults.BadRequest(new ActionMessage("الملف أكبر من 2 ميجا."));

        using var ms = new MemoryStream();
        await file.CopyToAsync(ms);
        var bytes = ms.ToArray();

        var p = await import.AnalyzeAsync(bytes);
        string? token = null;
        if (p.FileError is null && p.Valid.Count > 0)
        {
            token = Guid.NewGuid().ToString("N");
            cache.Set(CacheKey(token), bytes, KeepFor);
        }
        return TypedResults.Ok(new AdminImportPreview(
            p.FileError, p.Valid.Count, p.Errors.Count, p.Duplicates.Count,
            p.Errors.Concat(p.Duplicates).OrderBy(x => x.Line).Take(ShownRows).Select(x => new ImportIssueRow(x.Line, x.Name, x.Reason)).ToList(),
            p.Warnings.Take(ShownRows).Select(x => new ImportIssueRow(x.Line, x.Name, x.Reason)).ToList(),
            p.Warnings.Count, token));
    }

    private static async Task<Results<Ok<ActionMessage>, BadRequest<ActionMessage>>> Confirm(ImportConfirmBody body, PlaceImport import, IMemoryCache cache)
    {
        // Take the file out of the cache first so a double click cannot import twice.
        if (string.IsNullOrEmpty(body.Token) || !cache.TryGetValue(CacheKey(body.Token), out byte[]? bytes) || bytes is null)
            return TypedResults.BadRequest(new ActionMessage("انتهت صلاحية الملف (30 دقيقة). ارفعه تاني."));
        cache.Remove(CacheKey(body.Token));

        var result = await import.ImportAsync(bytes);
        if (result is null)
            return TypedResults.BadRequest(new ActionMessage("الملف مش صالح للاستيراد. ارفعه تاني."));
        return TypedResults.Ok(new ActionMessage($"تمت إضافة {result.Added} مكان" + (result.Skipped > 0 ? $" وتخطي {result.Skipped}." : ".")));
    }

    private static async Task<Results<Ok<ActionMessage>, NotFound<ActionMessage>>> Undo(Guid batchId, PlaceImport import)
    {
        var removed = await import.UndoAsync(batchId);
        return removed > 0
            ? TypedResults.Ok(new ActionMessage($"تم التراجع: اتحذف {removed} مكان."))
            : TypedResults.NotFound(new ActionMessage("الاستيراد ده مش موجود أو اتحذف قبل كده."));
    }
}
