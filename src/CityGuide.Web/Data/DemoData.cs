using CityGuide.Web.Domain;
using Microsoft.EntityFrameworkCore;

namespace CityGuide.Web.Data;

/// <summary>
/// Development-only test data (enabled with Database:SeedDemo=true): extra directory sections full of places (4 sub-sections of 15 each),
/// to see how the home grid, menus, filters and pagination behave with a lot of content.
/// </summary>
public static class DemoData
{
    public const int PlacesPerSection = 60;

    private static readonly (string Name, string Slug, string Icon, string[] Subs, string[] Words)[] Sections =
    [
        ("حيوانات أليفة", "pets", "paw", ["عيادات بيطرية", "مستلزمات حيوانات", "محلات حيوانات", "فنادق حيوانات"],
            ["الرحمة", "الأمل", "الوفاء", "الصديق", "النور", "السعادة", "المحبة", "الفرح", "الأمان", "البيت"]),
        ("سيارات", "cars", "car", ["ورش صيانة", "قطع غيار", "معارض سيارات", "غسيل وتلميع"],
            ["الفارس", "السلام", "المتحدة", "النصر", "الأمين", "الحديثة", "الدولي", "الوطنية", "المعلم", "الإخلاص"]),
        ("رياضة ولياقة", "fitness", "gym", ["جيم", "ملاعب", "أكاديميات", "مسابح"],
            ["القوة", "البطل", "الأهلي", "الشباب", "الصحة", "اللياقة", "الأبطال", "النجوم", "الفتوة", "الطموح"]),
        ("بنوك وخدمات مالية", "finance", "money", ["بنوك", "صرافة وتحويلات", "بريد", "تأمين"],
            ["الأهلي", "مصر", "التجاري", "العربي", "الإسكان", "الأمان", "النيل", "الثقة", "المستقبل", "الوطني"]),
    ];

    /// <summary>Adds the sections once; running it again does nothing.</summary>
    public static async Task SeedAsync(AppDbContext db)
    {
        if (await db.Categories.AnyAsync(c => c.Slug == Sections[0].Slug))
            return;

        var areas = await db.Areas.OrderBy(a => a.SortOrder).ToListAsync();
        var nextOrder = (await db.Categories.Where(c => c.ParentId == null).MaxAsync(c => (int?)c.SortOrder) ?? -1) + 1;
        var now = DateTime.UtcNow;
        var phone = 10_000_000;

        foreach (var (name, slug, icon, subs, words) in Sections)
        {
            var parent = new Category { Name = name, Slug = slug, Icon = icon, SortOrder = nextOrder++ };
            for (var s = 0; s < subs.Length; s++)
                parent.Children.Add(new Category { Name = subs[s], Slug = $"{slug}-{s + 1}", Icon = icon, SortOrder = s });
            db.Categories.Add(parent);
            await db.SaveChangesAsync();

            for (var i = 0; i < PlacesPerSection; i++)
            {
                var sub = parent.Children[i % subs.Length];
                var area = areas[i % areas.Count];
                db.Places.Add(new Place
                {
                    Name = $"{subs[i % subs.Length].Split(' ')[0]} {words[i % words.Length]} {i / words.Length + 1}",
                    CategoryId = sub.Id,
                    AreaId = area.Id,
                    Phone = $"010{phone++}",
                    Address = i % 3 == 0 ? $"شارع {words[(i + 3) % words.Length]}، {area.Name}" : null,
                    Description = i % 4 == 0 ? $"خدمة ممتازة في {name}. تواصل معنا للاستفسار." : null,
                    OpensAt = i % 5 == 0 ? null : new TimeOnly(9, 0),
                    ClosesAt = i % 5 == 0 ? null : new TimeOnly(22, 0),
                    Is24Hours = i % 5 == 0,
                    IsVerified = i % 7 == 0,
                    Status = ListingStatus.Published,
                    CreatedAt = now,
                    UpdatedAt = now,
                });
            }
            await db.SaveChangesAsync();
        }
    }
}
