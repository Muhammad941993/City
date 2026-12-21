using System.Text.RegularExpressions;
using CityGuide.Web.Data;
using CityGuide.Web.Domain;
using CityGuide.Web.Services;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;

namespace CityGuide.Web.Api;

// ---------- shapes ----------

public record AdminCategoryRow(int Id, string Name, string Slug, string Icon, Tone Tone, int SortOrder, int? ParentId, bool HasChildren, bool InUse);

public record AdminAreaRow(int Id, string Name, int SortOrder, bool InUse);

public record IconChoice(string Key, string Label, Tone Tone);

public record AdminTaxonomy(List<AdminCategoryRow> Categories, List<AdminAreaRow> Areas, List<IconChoice> Icons);

public record AreaBody(string? Name, int SortOrder);

public record CategoryBody(string? Name, int? ParentId, string? Slug, string? Icon, int SortOrder);

/// <summary>Directory categories and the districts, managed by the admin (decision 038). Same rules as the Razor page.</summary>
public static partial class AdminTaxonomyApi
{
    [GeneratedRegex("^[a-z0-9-]{2,60}$")]
    private static partial Regex SlugRegex();

    private static readonly string[] IconKeys = Icons.Choices.Select(c => c.Key).ToArray();

    public static void MapAdminTaxonomy(this RouteGroupBuilder secure)
    {
        secure.MapGet("/taxonomy", Taxonomy);
        secure.MapPost("/areas", AddArea);
        secure.MapPost("/areas/{id:int}", UpdateArea);
        secure.MapPost("/areas/{id:int}/delete", DeleteArea);
        secure.MapPost("/categories", AddCategory);
        secure.MapPost("/categories/{id:int}", UpdateCategory);
        secure.MapPost("/categories/{id:int}/delete", DeleteCategory);
    }

    private static BadRequest<ActionMessage> Fail(string message) => TypedResults.BadRequest(new ActionMessage(message));
    private static Ok<ActionMessage> Done(string message) => TypedResults.Ok(new ActionMessage(message));

    private static async Task<AdminTaxonomy> Taxonomy(AppDbContext db)
    {
        var categories = await db.Categories.AsNoTracking().OrderBy(c => c.SortOrder).ThenBy(c => c.Name).ToListAsync();
        var areas = await db.Areas.AsNoTracking().OrderBy(a => a.SortOrder).ThenBy(a => a.Name).ToListAsync();
        var usedCategories = (await db.Places.Select(p => p.CategoryId).Distinct().ToListAsync()).ToHashSet();
        var usedAreas = (await db.Places.Select(p => p.AreaId).Union(db.Properties.Select(p => p.AreaId)).Distinct().ToListAsync()).ToHashSet();
        var parents = categories.Where(c => c.ParentId is not null).Select(c => c.ParentId!.Value).ToHashSet();

        return new AdminTaxonomy(
            categories.Select(c => new AdminCategoryRow(c.Id, c.Name, c.Slug, c.Icon, ApiMapper.ToneOf(c.Icon), c.SortOrder, c.ParentId,
                parents.Contains(c.Id), usedCategories.Contains(c.Id))).ToList(),
            areas.Select(a => new AdminAreaRow(a.Id, a.Name, a.SortOrder, usedAreas.Contains(a.Id))).ToList(),
            Icons.Choices.Select(c => new IconChoice(c.Key, c.Label, ApiMapper.ToneOf(c.Key))).ToList());
    }

    // ---------- areas ----------

    private static async Task<Results<Ok<ActionMessage>, BadRequest<ActionMessage>>> AddArea(AreaBody body, AppDbContext db)
    {
        var name = TextClean.Line(body.Name);
        if (name.Length is 0 or > 100) return Fail("اكتب اسم المنطقة.");
        if (await db.Areas.AnyAsync(a => a.Name == name)) return Fail("المنطقة دي موجودة.");
        var order = await db.Areas.Select(a => (int?)a.SortOrder).MaxAsync() ?? -1;
        db.Areas.Add(new Area { Name = name, SortOrder = order + 1 });
        await db.SaveChangesAsync();
        return Done("تمت إضافة المنطقة.");
    }

    private static async Task<Results<Ok<ActionMessage>, BadRequest<ActionMessage>, NotFound>> UpdateArea(int id, AreaBody body, AppDbContext db)
    {
        var a = await db.Areas.FindAsync(id);
        if (a is null) return TypedResults.NotFound();
        var name = TextClean.Line(body.Name);
        if (name.Length is 0 or > 100) return Fail("اكتب اسم المنطقة.");
        if (await db.Areas.AnyAsync(x => x.Name == name && x.Id != id)) return Fail("الاسم ده مستخدم.");
        a.Name = name;
        a.SortOrder = body.SortOrder;
        await db.SaveChangesAsync();
        return Done("تم الحفظ.");
    }

    private static async Task<Results<Ok<ActionMessage>, BadRequest<ActionMessage>>> DeleteArea(int id, AppDbContext db)
    {
        if (await db.Places.AnyAsync(p => p.AreaId == id) || await db.Properties.AnyAsync(p => p.AreaId == id))
            return Fail("المنطقة مستخدمة في إعلانات، مينفعش تتحذف.");
        var a = await db.Areas.FindAsync(id);
        if (a is not null) { db.Areas.Remove(a); await db.SaveChangesAsync(); }
        return Done("تم الحذف.");
    }

    // ---------- categories ----------

    private static async Task<Results<Ok<ActionMessage>, BadRequest<ActionMessage>>> AddCategory(CategoryBody body, AppDbContext db)
    {
        var name = TextClean.Line(body.Name);
        if (name.Length is 0 or > 100) return Fail("اكتب اسم التصنيف.");

        string slug;
        string icon;
        Category? parent = null;
        if (body.ParentId is not null)
        {
            parent = await db.Categories.FirstOrDefaultAsync(c => c.Id == body.ParentId && c.ParentId == null);
            if (parent is null) return Fail("التصنيف الرئيسي مش موجود.");
            slug = await UniqueSlugAsync(db, parent.Slug);
            icon = parent.Icon;
        }
        else
        {
            slug = body.Slug?.Trim().ToLowerInvariant() ?? "";
            if (!SlugRegex().IsMatch(slug)) return Fail("الرابط لازم يكون حروف إنجليزي صغيرة وأرقام وشرطة (مثال: pets).");
            if (await db.Categories.AnyAsync(c => c.Slug == slug)) return Fail("الرابط ده مستخدم.");
            icon = body.Icon is not null && IconKeys.Contains(body.Icon) ? body.Icon : "store";
        }

        var order = await db.Categories.Where(c => c.ParentId == body.ParentId).Select(c => (int?)c.SortOrder).MaxAsync() ?? -1;
        db.Categories.Add(new Category { Name = name, ParentId = parent?.Id, Slug = slug, Icon = icon, SortOrder = order + 1 });
        await db.SaveChangesAsync();
        return Done("تمت إضافة التصنيف.");
    }

    private static async Task<Results<Ok<ActionMessage>, BadRequest<ActionMessage>, NotFound>> UpdateCategory(int id, CategoryBody body, AppDbContext db)
    {
        var c = await db.Categories.FindAsync(id);
        if (c is null) return TypedResults.NotFound();
        var name = TextClean.Line(body.Name);
        if (name.Length is 0 or > 100) return Fail("اكتب اسم التصنيف.");
        c.Name = name;
        c.SortOrder = body.SortOrder;
        if (c.ParentId is null && body.Icon is not null && IconKeys.Contains(body.Icon)) c.Icon = body.Icon;
        await db.SaveChangesAsync();
        return Done("تم الحفظ.");
    }

    private static async Task<Results<Ok<ActionMessage>, BadRequest<ActionMessage>>> DeleteCategory(int id, AppDbContext db)
    {
        if (await db.Categories.AnyAsync(c => c.ParentId == id)) return Fail("احذف التصنيفات الفرعية الأول.");
        if (await db.Places.AnyAsync(p => p.CategoryId == id)) return Fail("التصنيف فيه أماكن، انقلها الأول.");
        var c = await db.Categories.FindAsync(id);
        if (c is not null) { db.Categories.Remove(c); await db.SaveChangesAsync(); }
        return Done("تم الحذف.");
    }

    private static async Task<string> UniqueSlugAsync(AppDbContext db, string prefix)
    {
        for (var i = 1; ; i++)
        {
            var s = $"{prefix}-{i}";
            if (!await db.Categories.AnyAsync(c => c.Slug == s)) return s;
        }
    }
}
