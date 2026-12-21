using System.ComponentModel.DataAnnotations;

namespace CityGuide.Web.Domain;

/// <summary>A district / neighbourhood used for filtering.</summary>
public class Area
{
    public int Id { get; set; }

    [MaxLength(100)]
    public string Name { get; set; } = "";

    public int SortOrder { get; set; }
}

/// <summary>
/// Directory category. Top-level categories (ParentId null) are shown as icons;
/// their children are the filter chips on the category page.
/// </summary>
public class Category
{
    public int Id { get; set; }

    [MaxLength(100)]
    public string Name { get; set; } = "";

    /// <summary>Latin slug used in the URL, e.g. /directory/health.</summary>
    [MaxLength(60)]
    public string Slug { get; set; } = "";

    /// <summary>Icon key rendered by the _Icon partial.</summary>
    [MaxLength(30)]
    public string Icon { get; set; } = "store";

    public int SortOrder { get; set; }

    public int? ParentId { get; set; }
    public Category? Parent { get; set; }
    public List<Category> Children { get; set; } = new();
}

/// <summary>A shop, service, clinic, government office… in the city directory.</summary>
public class Place
{
    public int Id { get; set; }

    [MaxLength(150)]
    public string Name { get; set; } = "";

    public int CategoryId { get; set; }
    public Category? Category { get; set; }

    public int AreaId { get; set; }
    public Area? Area { get; set; }

    [MaxLength(20)]
    public string Phone { get; set; } = "";

    /// <summary>Optional separate WhatsApp number; falls back to Phone when it is a mobile.</summary>
    [MaxLength(20)]
    public string? WhatsApp { get; set; }

    [MaxLength(300)]
    public string? Address { get; set; }

    [MaxLength(500)]
    public string? MapUrl { get; set; }

    [MaxLength(1000)]
    public string? Description { get; set; }

    public bool Is24Hours { get; set; }
    public TimeOnly? OpensAt { get; set; }
    public TimeOnly? ClosesAt { get; set; }
    public DayOfWeek? WeeklyDayOff { get; set; }

    public bool IsVerified { get; set; }
    public ListingStatus Status { get; set; } = ListingStatus.Pending;

    [MaxLength(300)]
    public string? RejectionReason { get; set; }

    /// <summary>When set, this row is a visitor's suggested correction to another place.</summary>
    public int? EditOfPlaceId { get; set; }

    [MaxLength(100)]
    public string? SubmitterName { get; set; }

    [MaxLength(20)]
    public string? SubmitterPhone { get; set; }

    /// <summary>Set on places created by a spreadsheet import; lets the admin undo that whole import.</summary>
    public Guid? ImportBatchId { get; set; }

    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }

    public List<PlaceImage> Images { get; set; } = new();
}

public class Property
{
    public int Id { get; set; }

    public ListingPurpose Purpose { get; set; }
    public PropertyType Type { get; set; }

    /// <summary>Price in EGP. For rent it is the monthly rent.</summary>
    public decimal Price { get; set; }

    /// <summary>Size in square metres.</summary>
    public int Size { get; set; }

    public int AreaId { get; set; }
    public Area? Area { get; set; }

    public int? Rooms { get; set; }
    public int? Bathrooms { get; set; }
    public int? Floor { get; set; }
    public FinishingType? Finishing { get; set; }

    [MaxLength(2000)]
    public string? Description { get; set; }

    [MaxLength(500)]
    public string? MapUrl { get; set; }

    [MaxLength(100)]
    public string AdvertiserName { get; set; } = "";

    [MaxLength(20)]
    public string AdvertiserPhone { get; set; } = "";

    public AdvertiserType AdvertiserType { get; set; }

    public bool IsVerified { get; set; }
    public bool IsFeatured { get; set; }

    /// <summary>
    /// Offer (default): the advertiser has this property. Wanted: a visitor is looking for one, so <see cref="Price"/> is the
    /// highest budget and <see cref="Size"/> the smallest size they accept.
    /// </summary>
    public ListingKind Kind { get; set; } = ListingKind.Offer;

    /// <summary>
    /// True (default): when <see cref="ExpiresAt"/> passes, the listing and its photos are deleted for good.
    /// False: it is only marked expired and stays for the admin to renew or delete.
    /// </summary>
    public bool AutoDelete { get; set; } = true;

    public ListingStatus Status { get; set; } = ListingStatus.Pending;

    [MaxLength(300)]
    public string? RejectionReason { get; set; }

    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
    public DateTime? PublishedAt { get; set; }
    public DateTime? ExpiresAt { get; set; }
    public DateTime? ClosedAt { get; set; }

    public List<PropertyImage> Images { get; set; } = new();

    /// <summary>e.g. "شقة للبيع · 140 متر · 3 غرف", or for a wanted listing "مطلوب شقة للشراء · من 100 متر".</summary>
    public string Title
    {
        get
        {
            var t = Kind == ListingKind.Wanted
                ? $"مطلوب {Type.Ar()} {(Purpose == ListingPurpose.Sale ? "للشراء" : "للإيجار")} · من {Size} متر"
                : $"{Type.Ar()} {Purpose.Ar()} · {Size} متر";
            return Rooms is > 0 ? $"{t} · {Rooms} غرف" : t;
        }
    }
}

public class PropertyImage
{
    public int Id { get; set; }
    public int PropertyId { get; set; }

    /// <summary>Base file name; the stored files are {FileName}.webp and {FileName}_t.webp.</summary>
    [MaxLength(80)]
    public string FileName { get; set; } = "";

    public int SortOrder { get; set; }
}

public class PlaceImage
{
    public int Id { get; set; }
    public int PlaceId { get; set; }

    [MaxLength(80)]
    public string FileName { get; set; } = "";

    public int SortOrder { get; set; }
}

/// <summary>A visitor report: wrong number, fake listing, etc.</summary>
public class Report
{
    public int Id { get; set; }
    public int? PlaceId { get; set; }
    public Place? Place { get; set; }
    public int? PropertyId { get; set; }
    public Property? Property { get; set; }

    [MaxLength(500)]
    public string Message { get; set; } = "";

    public bool IsResolved { get; set; }
    public DateTime CreatedAt { get; set; }

    /// <summary>
    /// A "remove my number" request is an ordinary report whose message starts with this marker, so no extra
    /// column or table is needed. The admin queue shows these first.
    /// </summary>
    public const string RemovalPrefix = "[طلب حذف الرقم] ";

    public const int MessageMax = 500;

    public bool IsRemovalRequest => Message.StartsWith(RemovalPrefix, StringComparison.Ordinal);

    /// <summary>The visitor's text with the marker removed.</summary>
    public string DisplayMessage => IsRemovalRequest ? Message[RemovalPrefix.Length..] : Message;
}
