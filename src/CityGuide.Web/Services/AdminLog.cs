using CityGuide.Web.Data;
using CityGuide.Web.Domain;
using Microsoft.AspNetCore.Http;

namespace CityGuide.Web.Services;

/// <summary>
/// Writes the admin action log. Logging is best effort: if the write fails the admin's action still stands
/// (a moderation click must never fail because the log did), and the failure is written to the app log.
/// </summary>
public class AdminLog(AppDbContext db, IHttpContextAccessor http, CityClock clock, ILogger<AdminLog> logger)
{
    public const int SummaryMax = 300;

    /// <summary>Arabic label per action key, shown at /admin/log.</summary>
    public static readonly IReadOnlyDictionary<string, string> Labels = new Dictionary<string, string>
    {
        ["place.create"] = "إضافة مكان",
        ["place.edit"] = "تعديل مكان",
        ["place.approve"] = "نشر مكان",
        ["place.approve_edit"] = "اعتماد تعديل",
        ["place.reject"] = "رفض / إخفاء مكان",
        ["place.delete"] = "حذف مكان",
        ["place.verify"] = "تغيير علامة التوثيق",
        ["property.create"] = "إضافة عقار",
        ["property.edit"] = "تعديل عقار",
        ["property.approve"] = "نشر عقار",
        ["property.reject"] = "رفض عقار",
        ["property.close"] = "إغلاق عقار (اتباع/اتأجر)",
        ["property.delete"] = "حذف عقار",
        ["property.auto_delete"] = "حذف تلقائي لعقار انتهت مدته",
        ["property.flag"] = "تغيير علامة عقار",
        ["import.add"] = "استيراد أماكن",
        ["import.undo"] = "تراجع عن استيراد",
        ["report.resolve"] = "إغلاق بلاغ",
        ["report.remove_number"] = "إخفاء مكان بطلب حذف الرقم",
    };

    public static string Label(string action) => Labels.TryGetValue(action, out var l) ? l : action;

    /// <summary>Admin page for a logged target, or null when there is none (deleted things, imports).</summary>
    public static string? TargetUrl(AdminLogEntry e) => e.TargetId is null ? null : e.TargetType switch
    {
        "Place" => $"/admin/places/edit/{e.TargetId}",
        "Property" => $"/admin/properties/edit/{e.TargetId}",
        _ => null,
    };

    public async Task WriteAsync(string action, string? targetType, int? targetId, string summary)
    {
        try
        {
            var admin = http.HttpContext?.User.Identity?.Name;
            db.AdminLog.Add(new AdminLogEntry
            {
                At = clock.UtcNow,
                Admin = string.IsNullOrWhiteSpace(admin) ? "system" : admin,
                Action = action,
                TargetType = targetType,
                TargetId = targetId,
                Summary = summary.Length > SummaryMax ? summary[..SummaryMax] : summary,
            });
            await db.SaveChangesAsync();
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Could not write the admin log entry {Action} {TargetType} {TargetId}", action, targetType, targetId);
        }
    }
}
