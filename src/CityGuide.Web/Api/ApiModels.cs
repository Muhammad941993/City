using CityGuide.Web.Domain;
using CityGuide.Web.Services;

namespace CityGuide.Web.Api;

// The shapes the JSON API sends. They are separate from the database entities on purpose: the API never leaks
// private fields (submitter phone, rejection reason, import batch...), and the database can change without
// breaking the frontend. Texts that follow site rules (opening hours, prices, "منذ ..." dates, WhatsApp links)
// are prepared here, so the frontend shows them as they are and never re-implements a rule.

public record Paged<T>(List<T> Items, int Total, int Page, int Pages, int PageSize);

public record Tone(string Bg, string Fg);

/// <summary><see cref="TurnstileSiteKey"/> is the public key of the spam check (null = switched off); the frontend shows the widget with it.</summary>
public record SiteInfo(string SiteName, string CityName, string? WhatsApp, string? WhatsAppLink, string? BaseUrl, FeatureFlags Features, string? TurnstileSiteKey);

public record FeatureFlags(bool Properties, bool Images, bool Suggestions);

public record AreaItem(int Id, string Name);

public record SubCategoryItem(int Id, string Name, string Slug);

/// <summary>A top-level category. <see cref="Count"/> and <see cref="Children"/> are filled only where the page needs them.</summary>
public record CategoryItem(int Id, string Name, string Slug, string Icon, Tone Tone, int? Count, List<SubCategoryItem>? Children);

public record ImageItem(string Url, string ThumbUrl);

/// <summary>A place as shown on a card. <see cref="OpenState"/> is "open", "closed" or "unknown" (city time, at the moment of the request).</summary>
public record PlaceCard(
    int Id, string Name, string Category, string Area, string Phone, string PhoneDisplay, string TelLink, string? WhatsAppLink,
    bool IsVerified, string OpenState, string? Hours, string Icon, Tone Tone, string? ThumbUrl);

public record PlaceDetail(
    PlaceCard Card, string? CategorySlug, string? ParentCategory, string? Address, string? MapUrl, string? Description,
    List<ImageItem> Images, DateTime UpdatedAt, string UpdatedText, string JsonLd);

public record PropertyCard(
    int Id, string Title, ListingPurpose Purpose, string PurposeText, PropertyType Type, string TypeText,
    decimal Price, string PriceText, int Size, int? Rooms, string Area, AdvertiserType Advertiser, string AdvertiserText,
    bool IsVerified, bool IsFeatured, bool IsClosed, string? ClosedText, string? ThumbUrl, string Ago, string TelLink, string? WhatsAppLink,
    ListingKind Kind);

public record PropertyDetail(
    PropertyCard Card, int? Bathrooms, int? Floor, string? FinishingText, string? Description, string? MapUrl,
    string AdvertiserName, string PhoneDisplay, string TelLink, string? WhatsAppLink, List<ImageItem> Images, List<PropertyCard> Similar);

public record HomePage(List<CategoryItem> Categories, List<PlaceCard> Emergency, List<PropertyCard> LatestProperties);

public record CategoryPageResult(CategoryItem Category, List<AreaItem> Areas, int? Sub, int? Area, Paged<PlaceCard> Places);

public record SearchPageResult(
    string Q, string? Cat, bool Searched, List<CategoryItem> Categories, List<SearchChip> Chips, int AllTotal,
    List<PlaceCard> Places, int PlacesTotal, List<PropertyCard> Properties, int PropertiesTotal, int Page, int Pages, int PageSize);

public record SuggestionItem(int Id, string Text, int Votes, bool Voted);

/// <summary>Body of POST /suggestions. <see cref="TurnstileToken"/> is the visitor's spam-check answer, passed on by the frontend.</summary>
public record NewSuggestion(string? Text, string? TurnstileToken);

/// <summary>Answer of a vote: whether the visitor now has a vote on the option, and the new value of the vote cookie the frontend must set.</summary>
/// <summary>A refusal with a message written for the visitor.</summary>
public record ApiError(string Error);

public record VoteResult(bool Voted, string Cookie);

public record SuggestionsPage(List<SuggestionItem> Options, int TotalVotes);

/// <summary>Turns entities into API shapes. One place, so every endpoint formats the same way.</summary>
public class ApiMapper(CityClock clock, FeatureService features, Microsoft.Extensions.Options.IOptions<SiteOptions> site)
{
    public static Tone ToneOf(string icon)
    {
        var (bg, fg) = Icons.Tone(icon);
        return new Tone(bg, fg);
    }

    public static AreaItem Area(Area a) => new(a.Id, a.Name);

    public static CategoryItem Category(Category c, int? count = null, bool children = false) =>
        new(c.Id, c.Name, c.Slug, c.Icon, ToneOf(c.Icon), count,
            children ? c.Children.OrderBy(x => x.SortOrder).Select(x => new SubCategoryItem(x.Id, x.Name, x.Slug)).ToList() : null);

    private static ImageItem Image(string fileName) => new(ImageStore.Url(fileName), ImageStore.ThumbUrl(fileName));

    private List<PlaceImage> PlaceImages(Place p) =>
        features.IsEnabled(Features.Images) ? p.Images.OrderBy(i => i.SortOrder).ToList() : [];

    public PlaceCard PlaceCard(Place p)
    {
        var icon = p.Category?.Parent?.Icon ?? p.Category?.Icon ?? "store";
        var state = OpeningHours.StateAt(p, clock.LocalNow) switch
        {
            OpenState.Open => "open",
            OpenState.Closed => "closed",
            _ => "unknown",
        };
        var thumb = PlaceImages(p).FirstOrDefault();
        return new PlaceCard(
            p.Id, p.Name, p.Category?.Name ?? "", p.Area?.Name ?? "", p.Phone, Phone.Display(p.Phone), Phone.TelLink(p.Phone),
            Phone.WhatsAppLink(p.WhatsApp ?? p.Phone), p.IsVerified, state, OpeningHours.Describe(p), icon, ToneOf(icon),
            thumb is null ? null : ImageStore.ThumbUrl(thumb.FileName));
    }

    public PlaceDetail PlaceDetail(Place p, string baseUrl)
    {
        var images = PlaceImages(p);
        var card = PlaceCard(p) with
        {
            WhatsAppLink = Phone.WhatsAppLink(p.WhatsApp ?? p.Phone, $"السلام عليكم، وصلت لرقمكم من {site.Value.SiteName}"),
        };
        return new PlaceDetail(
            card, p.Category?.Parent?.Slug ?? p.Category?.Slug, p.Category?.Parent?.Name, p.Address, p.MapUrl, p.Description,
            images.Select(i => Image(i.FileName)).ToList(), p.UpdatedAt, Fmt.Date(clock.ToLocal(p.UpdatedAt)),
            Seo.PlaceJsonLd(p, baseUrl, p.Area?.Name, images.Count > 0 ? ImageStore.Url(images[0].FileName) : null));
    }

    public PropertyCard PropertyCard(Property p)
    {
        var closed = p.Status == ListingStatus.Closed;
        var img = p.Images.OrderBy(i => i.SortOrder).FirstOrDefault();
        return new PropertyCard(
            p.Id, p.Title, p.Purpose, p.Kind.Ar(p.Purpose), p.Type, p.Type.Ar(), p.Price, Fmt.Price(p), p.Size, p.Rooms,
            p.Area?.Name ?? "", p.AdvertiserType, p.AdvertiserType.Ar(), p.IsVerified, p.IsFeatured, closed,
            closed ? p.Purpose.ClosedText(p.Kind) : null, img is null ? null : ImageStore.ThumbUrl(img.FileName),
            Fmt.Ago(p.PublishedAt ?? p.CreatedAt, clock.UtcNow), Phone.TelLink(p.AdvertiserPhone),
            Phone.WhatsAppLink(p.AdvertiserPhone, p.Kind == ListingKind.Wanted
                ? $"السلام عليكم، شفت طلبك ({p.Title}) على {site.Value.SiteName}. عندي عقار ممكن يناسبك."
                : $"السلام عليكم، بخصوص إعلان {p.Title} على {site.Value.SiteName}"),
            p.Kind);
    }

    public PropertyDetail PropertyDetail(Property p, List<Property> similar)
    {
        var s = site.Value;
        return new PropertyDetail(
            PropertyCard(p), p.Bathrooms, p.Floor, p.Finishing?.Ar(), p.Description, p.MapUrl, p.AdvertiserName,
            Phone.Display(p.AdvertiserPhone), Phone.TelLink(p.AdvertiserPhone),
            Phone.WhatsAppLink(p.AdvertiserPhone, p.Kind == ListingKind.Wanted
                ? $"السلام عليكم، شفت طلبك ({p.Title}) في {p.Area?.Name} وميزانيتك {Fmt.Price(p)} على {s.SiteName}. عندي عقار ممكن يناسبك."
                : $"السلام عليكم، شفت إعلان {p.Title} في {p.Area?.Name} بسعر {Fmt.Price(p)} على {s.SiteName}. هل لسه متاح؟"),
            p.Images.OrderBy(i => i.SortOrder).Select(i => Image(i.FileName)).ToList(),
            similar.Select(PropertyCard).ToList());
    }
}
