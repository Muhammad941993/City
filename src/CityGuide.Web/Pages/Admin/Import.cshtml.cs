using CityGuide.Web.Data;
using CityGuide.Web.Domain;
using CityGuide.Web.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace CityGuide.Web.Pages.Admin;

/// <summary>Bulk import of places from a CSV file: preview first, save only on confirm.</summary>
[RequestSizeLimit(PlaceImport.MaxBytes + 512 * 1024)] // the file limit is checked below; this leaves room for form overhead
public class ImportModel(PlaceImport import, AppDbContext db, IMemoryCache cache) : PageModel
{
    private static readonly TimeSpan KeepFor = TimeSpan.FromMinutes(30);

    [TempData] public string? Flash { get; set; }
    [TempData] public string? Error { get; set; }

    public ImportPreview? Preview { get; private set; }
    public string? Token { get; private set; }
    public List<Category> Categories { get; private set; } = new();
    public List<Area> Areas { get; private set; } = new();
    public List<PlaceImport.BatchSummary> Batches { get; private set; } = new();

    public async Task OnGetAsync() => await LoadAsync();

    public IActionResult OnGetTemplate() => File(PlaceImport.Template(), "text/csv; charset=utf-8", "places-template.csv");

    public async Task<IActionResult> OnPostPreviewAsync(IFormFile? file)
    {
        await LoadAsync();
        if (file is null || file.Length == 0) { Error = "اختار ملف CSV الأول."; return RedirectToPage(); }
        if (file.Length > PlaceImport.MaxBytes) { Error = "الملف أكبر من 2 ميجا."; return RedirectToPage(); }

        using var ms = new MemoryStream();
        await file.CopyToAsync(ms);
        var bytes = ms.ToArray();

        Preview = await import.AnalyzeAsync(bytes);
        if (Preview.FileError is null && Preview.Valid.Count > 0)
        {
            Token = Guid.NewGuid().ToString("N");
            cache.Set(CacheKey(Token), bytes, KeepFor);
        }
        return Page();
    }

    public async Task<IActionResult> OnPostConfirmAsync(string? token)
    {
        // Take the file out of the cache first so a double click cannot import twice.
        if (string.IsNullOrEmpty(token) || !cache.TryGetValue(CacheKey(token), out byte[]? bytes) || bytes is null)
        {
            Error = "انتهت صلاحية الملف (30 دقيقة). ارفعه تاني.";
            return RedirectToPage();
        }
        cache.Remove(CacheKey(token));

        var result = await import.ImportAsync(bytes);
        if (result is null) Error = "الملف مش صالح للاستيراد. ارفعه تاني.";
        else Flash = $"تمت إضافة {result.Added} مكان" + (result.Skipped > 0 ? $" وتخطي {result.Skipped}." : ".");
        return RedirectToPage();
    }

    public async Task<IActionResult> OnPostUndoAsync(Guid batchId)
    {
        var removed = await import.UndoAsync(batchId);
        if (removed > 0) Flash = $"تم التراجع: اتحذف {removed} مكان.";
        else Error = "الاستيراد ده مش موجود أو اتحذف قبل كده.";
        return RedirectToPage();
    }

    private static string CacheKey(string token) => "place-import:" + token;

    private async Task LoadAsync()
    {
        Categories = await db.Categories.AsNoTracking().Include(c => c.Children)
            .Where(c => c.ParentId == null).OrderBy(c => c.SortOrder).ThenBy(c => c.Name).ToListAsync();
        Areas = await db.Areas.AsNoTracking().OrderBy(a => a.SortOrder).ThenBy(a => a.Name).ToListAsync();
        Batches = await import.RecentBatchesAsync();
    }
}
