using CityGuide.Web.Data;
using CityGuide.Web.Domain;
using CityGuide.Web.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace CityGuide.Web.Pages.Places;

[Microsoft.AspNetCore.RateLimiting.EnableRateLimiting(RateLimits.Submit)]
public class DetailsModel(AppDbContext db, Turnstile captcha) : PageModel
{
    public Place? Place { get; private set; }
    public string? Message { get; private set; }
    public bool ShowReport { get; private set; }

    public async Task<IActionResult> OnGetAsync(int id, bool reported = false, bool removal = false)
    {
        Place = await db.PublicPlaces().FirstOrDefaultAsync(p => p.Id == id);
        if (Place is null)
            return NotFound();
        if (removal)
            Message = "وصلنا طلب حذف الرقم. بنراجعه بأولوية وبنشيل الرقم لو الطلب سليم.";
        else if (reported)
            Message = "شكراً! وصلنا البلاغ وهنراجع البيانات.";
        return Page();
    }

    /// <param name="kind">"remove" when the visitor pressed «طلب حذف الرقم» (the text is then optional).</param>
    public async Task<IActionResult> OnPostReportAsync(int id, string? message, string? kind)
    {
        if (!await db.PublicPlaces().AnyAsync(p => p.Id == id))
            return NotFound();

        var removal = kind == "remove";
        var text = message?.Trim() ?? "";
        if ((text.Length == 0 && !removal) || !await captcha.VerifyAsync(HttpContext))
        {
            ShowReport = true;
            return await OnGetAsync(id);
        }

        if (removal)
            text = Report.RemovalPrefix + (text.Length == 0 ? "صاحب الرقم بيطلب حذفه" : text);
        db.Reports.Add(new Report
        {
            PlaceId = id,
            Message = text[..Math.Min(Report.MessageMax, text.Length)],
            CreatedAt = DateTime.UtcNow,
        });
        await db.SaveChangesAsync();
        return RedirectToPage(new { id, reported = !removal, removal });
    }
}
