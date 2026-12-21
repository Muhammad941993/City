using System.Globalization;
using System.Text;
using CityGuide.Web.Data;
using CityGuide.Web.Domain;
using CsvHelper;
using CsvHelper.Configuration;
using Microsoft.EntityFrameworkCore;

namespace CityGuide.Web.Services;

/// <summary>One row that passed every check, already resolved to database ids.</summary>
public record ValidImportRow(
    int Line, string Name, int CategoryId, int AreaId, string Phone, string? WhatsApp,
    string? Address, string? Description, bool Is24Hours, TimeOnly? OpensAt, TimeOnly? ClosesAt, bool Verified);

/// <summary>A row that was skipped, with the reason shown to the admin (Arabic).</summary>
public record ImportIssue(int Line, string Name, string Reason);

/// <summary>Result of checking a file. Nothing is saved while previewing.</summary>
public class ImportPreview
{
    public string? FileError { get; set; }
    public List<ValidImportRow> Valid { get; } = new();
    public List<ImportIssue> Errors { get; } = new();
    public List<ImportIssue> Duplicates { get; } = new();
    public List<ImportIssue> Warnings { get; } = new();
    public int TotalRows => Valid.Count + Errors.Count + Duplicates.Count;
    public int Skipped => Errors.Count + Duplicates.Count;
}

public record ImportResult(Guid BatchId, int Added, int Skipped);

/// <summary>Bulk import of places from a CSV file: parse, validate, save, undo.</summary>
public class PlaceImport(AppDbContext db, CityClock clock, ImageStore images, AdminLog log)
{
    public const int MaxRows = 2000;
    public const int MaxBytes = 2 * 1024 * 1024;

    public static readonly string[] Columns =
        ["name", "category", "sub-category", "area", "phone", "whatsapp", "address", "description", "24 hours", "opens", "closes", "verified"];

    public const string TemplateExample =
        "مطعم المثال,مطاعم,,وسط البلد,01012345678,01012345678,شارع الجمهورية,أكل بيتي,no,09:00,23:00,no";

    /// <summary>The template file: UTF-8 with BOM so Excel shows Arabic correctly.</summary>
    public static byte[] Template() =>
        new UTF8Encoding(true).GetPreamble().Concat(Encoding.UTF8.GetBytes(string.Join(',', Columns) + "\r\n" + TemplateExample + "\r\n")).ToArray();

    // ---- name matching -------------------------------------------------------------------

    /// <summary>
    /// Comparison key for names: ignores spacing, case, diacritics, tatweel and the
    /// أ/إ/آ → ا and ى → ي variants.
    /// </summary>
    public static string NameKey(string? s)
    {
        if (string.IsNullOrWhiteSpace(s)) return "";
        var sb = new StringBuilder(s.Length);
        foreach (var ch in s.Trim())
        {
            if (char.IsWhiteSpace(ch)) continue;
            if (ch is >= 'ً' and <= 'ٟ' or 'ٰ' or 'ـ') continue;
            sb.Append(ch switch { 'أ' or 'إ' or 'آ' => 'ا', 'ى' => 'ي', _ => char.ToLowerInvariant(ch) });
        }
        return sb.ToString();
    }

    private static string HeaderKey(string? h) =>
        new((h ?? "").Trim().TrimStart('﻿').ToLowerInvariant().Where(char.IsLetterOrDigit).ToArray());

    private static bool IsYes(string? s) => NameKey(s) is "yes" or "y" or "true" or "1" or "نعم" or "ايوه" or "ايوة" or "اه";
    private static bool IsNo(string? s) => string.IsNullOrWhiteSpace(s) || NameKey(s) is "no" or "n" or "false" or "0" or "لا";

    // ---- parsing -------------------------------------------------------------------------

    private record RawRow(int Line, Dictionary<string, string> Cells)
    {
        public string Get(string column) => Cells.TryGetValue(HeaderKey(column), out var v) ? TextClean.Block(v) : "";
    }

    private static char DetectDelimiter(string text)
    {
        // Look at the header line only; Egyptian and European Excel settings use ; instead of ,.
        var end = text.IndexOfAny(['\r', '\n']);
        var header = end < 0 ? text : text[..end];
        char[] candidates = [',', ';', '\t'];
        return candidates.OrderByDescending(c => header.Count(x => x == c)).First();
    }

    private static (List<RawRow>? Rows, string? Error) Read(byte[] file)
    {
        if (file.Length == 0) return (null, "الملف فاضي.");
        if (file.Length > MaxBytes) return (null, "الملف أكبر من 2 ميجا.");

        string text;
        using (var reader = new StreamReader(new MemoryStream(file), new UTF8Encoding(false), detectEncodingFromByteOrderMarks: true))
            text = reader.ReadToEnd().TrimStart('﻿');

        var cfg = new CsvConfiguration(CultureInfo.InvariantCulture)
        {
            Delimiter = DetectDelimiter(text).ToString(),
            HasHeaderRecord = true,
            MissingFieldFound = null,
            BadDataFound = null,
            DetectColumnCountChanges = false,
        };

        var rows = new List<RawRow>();
        try
        {
            using var csv = new CsvReader(new StringReader(text), cfg);
            if (!csv.Read() || !csv.ReadHeader() || csv.HeaderRecord is null)
                return (null, "الملف مفيهوش صف عناوين.");

            var headers = csv.HeaderRecord.Select(HeaderKey).ToArray();
            var missing = new[] { "name", "category", "area", "phone" }.Where(c => !headers.Contains(c)).ToList();
            if (missing.Count > 0)
                return (null, "الأعمدة دي ناقصة من الملف: " + string.Join("، ", missing) + ". نزّل النموذج واستخدمه.");

            while (csv.Read())
            {
                var cells = new Dictionary<string, string>();
                var any = false;
                for (var i = 0; i < headers.Length; i++)
                {
                    var v = csv.GetField(i) ?? "";
                    if (v.Trim().Length > 0) any = true;
                    if (headers[i].Length > 0) cells[headers[i]] = v;
                }
                if (!any) continue; // blank line
                if (rows.Count >= MaxRows) return (null, $"الملف فيه أكتر من {MaxRows} صف. قسّمه على أكتر من ملف.");
                rows.Add(new RawRow(csv.Parser.Row, cells));
            }
        }
        catch (CsvHelperException)
        {
            return (null, "الملف تنسيقه بايظ. احفظه من Excel بصيغة «CSV UTF-8» وجرب تاني.");
        }

        return (rows, null);
    }

    // ---- validation ----------------------------------------------------------------------

    /// <summary>Checks the whole file against the current categories, areas and places. Saves nothing.</summary>
    public async Task<ImportPreview> AnalyzeAsync(byte[] file)
    {
        var preview = new ImportPreview();
        var (rows, error) = Read(file);
        if (rows is null) { preview.FileError = error; return preview; }

        var cats = await db.Categories.AsNoTracking().ToListAsync();
        var top = cats.Where(c => c.ParentId is null).GroupBy(c => NameKey(c.Name)).ToDictionary(g => g.Key, g => g.First());
        var areas = (await db.Areas.AsNoTracking().ToListAsync()).GroupBy(a => NameKey(a.Name)).ToDictionary(g => g.Key, g => g.First());

        // phone -> name keys already on the site (suggested corrections are not places in their own right)
        var existing = (await db.Places.AsNoTracking().Where(p => p.EditOfPlaceId == null).Select(p => new { p.Phone, p.Name }).ToListAsync())
            .GroupBy(p => p.Phone).ToDictionary(g => g.Key, g => g.Select(p => NameKey(p.Name)).ToHashSet());
        var seen = new Dictionary<string, HashSet<string>>();

        foreach (var r in rows)
        {
            var name = TextClean.Line(r.Get("name")); // a name is one line; an address or description may keep its line breaks
            string? Fail(string reason) { preview.Errors.Add(new ImportIssue(r.Line, name, reason)); return null; }

            if (name.Length == 0) { Fail("الاسم فاضي"); continue; }
            if (name.Length > 150) { Fail("الاسم أطول من 150 حرف"); continue; }

            // category / sub-category
            var catName = r.Get("category");
            if (catName.Length == 0) { Fail("التصنيف فاضي"); continue; }
            if (!top.TryGetValue(NameKey(catName), out var cat)) { Fail($"التصنيف «{catName}» مش موجود"); continue; }
            var categoryId = cat.Id;
            var subName = r.Get("sub-category");
            if (subName.Length > 0)
            {
                var sub = cats.FirstOrDefault(c => c.ParentId == cat.Id && NameKey(c.Name) == NameKey(subName));
                if (sub is null) { Fail($"التصنيف الفرعي «{subName}» مش موجود جوه «{cat.Name}»"); continue; }
                categoryId = sub.Id;
            }

            var areaName = r.Get("area");
            if (areaName.Length == 0) { Fail("المنطقة فاضية"); continue; }
            if (!areas.TryGetValue(NameKey(areaName), out var area)) { Fail($"المنطقة «{areaName}» مش موجودة"); continue; }

            var phone = Phone.Normalize(r.Get("phone"));
            if (r.Get("phone").Length == 0) { Fail("رقم التليفون فاضي"); continue; }
            if (!Phone.IsValid(phone)) { Fail("رقم التليفون مش صحيح"); continue; }

            string? whatsApp = null;
            if (r.Get("whatsapp").Length > 0)
            {
                whatsApp = Phone.Normalize(r.Get("whatsapp"));
                if (!Phone.IsMobile(whatsApp)) { Fail("رقم الواتساب لازم يكون موبايل (01xxxxxxxxx)"); continue; }
            }

            var address = OrNull(r.Get("address"));
            if (address?.Length > 300) { Fail("العنوان أطول من 300 حرف"); continue; }
            var description = OrNull(r.Get("description"));
            if (description?.Length > 1000) { Fail("الوصف أطول من 1000 حرف"); continue; }

            // hours
            var all = r.Get("24 hours");
            if (!IsYes(all) && !IsNo(all)) { Fail("عمود «24 hours» لازم يكون yes أو no"); continue; }
            var is24 = IsYes(all);
            TimeOnly? opens = null, closes = null;
            if (!is24)
            {
                var o = r.Get("opens"); var c = r.Get("closes");
                if ((o.Length == 0) != (c.Length == 0)) { Fail("اكتب ميعاد الفتح والقفل الاتنين"); continue; }
                if (o.Length > 0)
                {
                    if (!TryTime(o, out var ot)) { Fail($"ميعاد الفتح «{o}» مش صحيح (مثال 09:00)"); continue; }
                    if (!TryTime(c, out var ct)) { Fail($"ميعاد القفل «{c}» مش صحيح (مثال 23:00)"); continue; }
                    opens = ot; closes = ct;
                }
            }

            var verified = r.Get("verified");
            if (!IsYes(verified) && !IsNo(verified)) { Fail("عمود «verified» لازم يكون yes أو no"); continue; }

            // duplicates: same phone AND same name, in the file or already on the site
            var key = NameKey(name);
            if (existing.TryGetValue(phone, out var onSite) && onSite.Contains(key))
            {
                preview.Duplicates.Add(new ImportIssue(r.Line, name, "موجود بالفعل على الموقع (نفس الاسم والرقم)"));
                continue;
            }
            if (seen.TryGetValue(phone, out var inFile) && inFile.Contains(key))
            {
                preview.Duplicates.Add(new ImportIssue(r.Line, name, "مكرر في الملف (نفس الاسم والرقم)"));
                continue;
            }

            // same phone, different name: warn but still import
            if ((existing.TryGetValue(phone, out var a) && a.Count > 0) || (inFile?.Count > 0))
                preview.Warnings.Add(new ImportIssue(r.Line, name, "نفس الرقم مستخدم لمكان تاني باسم مختلف"));

            if (!seen.TryGetValue(phone, out inFile)) seen[phone] = inFile = new HashSet<string>();
            inFile.Add(key);

            preview.Valid.Add(new ValidImportRow(r.Line, name, categoryId, area.Id, phone, whatsApp, address, description, is24, opens, closes, IsYes(verified)));
        }

        return preview;
    }

    private static string? OrNull(string s) => s.Length == 0 ? null : s;

    private static bool TryTime(string s, out TimeOnly t)
    {
        var digits = new string(s.Trim().Select(ch => ch is >= '٠' and <= '٩' ? (char)('0' + (ch - '٠')) : ch).ToArray());
        return TimeOnly.TryParseExact(digits, ["H:mm", "HH:mm", "H:mm:ss", "HH:mm:ss"], CultureInfo.InvariantCulture, DateTimeStyles.None, out t);
    }

    // ---- saving --------------------------------------------------------------------------

    /// <summary>
    /// Re-checks the file (the browser is never trusted) and saves every valid row with one
    /// SaveChanges call, which the database runs as a single transaction: all rows or none.
    /// </summary>
    public async Task<ImportResult?> ImportAsync(byte[] file)
    {
        var preview = await AnalyzeAsync(file);
        if (preview.FileError is not null) return null;

        var batch = Guid.NewGuid();
        var now = clock.UtcNow;
        foreach (var r in preview.Valid)
        {
            db.Places.Add(new Place
            {
                Name = r.Name,
                CategoryId = r.CategoryId,
                AreaId = r.AreaId,
                Phone = r.Phone,
                WhatsApp = r.WhatsApp,
                Address = r.Address,
                Description = r.Description,
                Is24Hours = r.Is24Hours,
                OpensAt = r.OpensAt,
                ClosesAt = r.ClosesAt,
                IsVerified = r.Verified,
                Status = ListingStatus.Published,
                ImportBatchId = batch,
                CreatedAt = now,
                UpdatedAt = now,
            });
        }
        await db.SaveChangesAsync();
        await log.WriteAsync("import.add", "Import", null, $"استيراد {preview.Valid.Count} مكان من ملف (تخطي {preview.Skipped}) — رقم الدفعة {batch:N}");
        return new ImportResult(batch, preview.Valid.Count, preview.Skipped);
    }

    /// <summary>Deletes every place created by one import (and any photos added to them since).</summary>
    public async Task<int> UndoAsync(Guid batchId)
    {
        var places = await db.Places.Include(p => p.Images).Where(p => p.ImportBatchId == batchId).ToListAsync();
        foreach (var img in places.SelectMany(p => p.Images)) images.Delete(img.FileName);
        db.Places.RemoveRange(places);
        await db.SaveChangesAsync();
        if (places.Count > 0)
            await log.WriteAsync("import.undo", "Import", null, $"تراجع عن استيراد: اتحذف {places.Count} مكان — رقم الدفعة {batchId:N}");
        return places.Count;
    }

    public record BatchSummary(Guid BatchId, int Count, DateTime CreatedAt);

    public async Task<List<BatchSummary>> RecentBatchesAsync(int take = 10) =>
        (await db.Places.AsNoTracking().Where(p => p.ImportBatchId != null)
            .GroupBy(p => p.ImportBatchId!.Value)
            .Select(g => new { Id = g.Key, Count = g.Count(), At = g.Min(p => p.CreatedAt) })
            .OrderByDescending(x => x.At).Take(take).ToListAsync())
        .Select(x => new BatchSummary(x.Id, x.Count, x.At)).ToList();
}
