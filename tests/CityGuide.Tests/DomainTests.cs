using CityGuide.Web.Domain;
using CityGuide.Web.Services;

namespace CityGuide.Tests;

public class ListingRulesTests
{
    private static readonly DateTime Now = new(2026, 10, 1, 12, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void Approve_publishes_for_14_days_by_default()
    {
        var p = new Property { Status = ListingStatus.Pending, RejectionReason = "old" };
        ListingRules.Approve(p, Now);
        Assert.Equal(ListingStatus.Published, p.Status);
        Assert.Equal(Now.AddDays(14), p.ExpiresAt);
        Assert.Null(p.RejectionReason);
        Assert.True(ListingRules.IsPubliclyVisible(p, Now));
        Assert.False(ListingRules.IsPubliclyVisible(p, Now.AddDays(14)));
    }

    [Theory]
    [InlineData(7, 7)]
    [InlineData(28, 28)]
    [InlineData(0, 1)]       // too small: the shortest is one day
    [InlineData(-5, 1)]
    [InlineData(9999, 365)]  // too large: the longest is a year
    public void Approve_uses_the_days_given_within_the_allowed_range(int days, int expected)
    {
        var p = new Property();
        ListingRules.Approve(p, Now, days);
        Assert.Equal(Now.AddDays(expected), p.ExpiresAt);
        ListingRules.Renew(p, Now.AddDays(1), days);
        Assert.Equal(Now.AddDays(1 + expected), p.ExpiresAt);
    }

    [Fact]
    public void A_new_property_deletes_itself_by_default()
    {
        Assert.True(new Property().AutoDelete);
    }

    [Theory]
    [InlineData(ListingStatus.Pending)]
    [InlineData(ListingStatus.Rejected)]
    [InlineData(ListingStatus.Expired)]
    public void Non_published_listings_are_hidden(ListingStatus status) =>
        Assert.False(ListingRules.IsPubliclyVisible(new Property { Status = status }, Now));

    [Fact]
    public void Closed_listing_stays_visible_for_7_days()
    {
        var p = new Property();
        ListingRules.Approve(p, Now);
        ListingRules.Close(p, Now);
        Assert.True(ListingRules.IsPubliclyVisible(p, Now.AddDays(6.9)));
        Assert.False(ListingRules.IsPubliclyVisible(p, Now.AddDays(7)));
    }

    [Fact]
    public void Reminder_window_is_last_3_days()
    {
        var p = new Property();
        ListingRules.Approve(p, Now);
        Assert.False(ListingRules.NeedsReminder(p, Now.AddDays(10)));
        Assert.True(ListingRules.NeedsReminder(p, Now.AddDays(11.5)));
        Assert.False(ListingRules.NeedsReminder(p, Now.AddDays(15)));
    }

    [Fact]
    public void ExpireDue_only_touches_ended_published_listings()
    {
        var ended = new Property { Status = ListingStatus.Published, ExpiresAt = Now.AddMinutes(-1) };
        var active = new Property { Status = ListingStatus.Published, ExpiresAt = Now.AddDays(1) };
        var closed = new Property { Status = ListingStatus.Closed, ExpiresAt = Now.AddDays(-1) };
        Assert.Equal(1, ListingRules.ExpireDue([ended, active, closed], Now));
        Assert.Equal(ListingStatus.Expired, ended.Status);
        Assert.Equal(ListingStatus.Published, active.Status);
        Assert.Equal(ListingStatus.Closed, closed.Status);
    }

    [Fact]
    public void Query_filter_matches_in_memory_rule()
    {
        var items = new List<Property>
        {
            new() { Id = 1, Status = ListingStatus.Published, ExpiresAt = Now.AddDays(1) },
            new() { Id = 2, Status = ListingStatus.Published, ExpiresAt = Now.AddDays(-1) },
            new() { Id = 3, Status = ListingStatus.Closed, ClosedAt = Now.AddDays(-2) },
            new() { Id = 4, Status = ListingStatus.Closed, ClosedAt = Now.AddDays(-8) },
            new() { Id = 5, Status = ListingStatus.Pending },
        };
        var viaQuery = items.AsQueryable().WherePubliclyVisible(Now).Select(p => p.Id).ToList();
        var viaRule = items.Where(p => ListingRules.IsPubliclyVisible(p, Now)).Select(p => p.Id).ToList();
        Assert.Equal([1, 3], viaQuery);
        Assert.Equal(viaRule, viaQuery);
    }
}

public class OpeningHoursTests
{
    // 2026-10-02 is a Friday.
    private static DateTime At(int day, int hour, int minute = 0) => new(2026, 10, day, hour, minute, 0);

    [Fact]
    public void Daytime_hours()
    {
        var p = new Place { OpensAt = new TimeOnly(9, 0), ClosesAt = new TimeOnly(23, 0) };
        Assert.Equal(OpenState.Closed, OpeningHours.StateAt(p, At(1, 8, 59)));
        Assert.Equal(OpenState.Open, OpeningHours.StateAt(p, At(1, 9)));
        Assert.Equal(OpenState.Open, OpeningHours.StateAt(p, At(1, 22, 59)));
        Assert.Equal(OpenState.Closed, OpeningHours.StateAt(p, At(1, 23)));
    }

    [Fact]
    public void Hours_past_midnight()
    {
        var p = new Place { OpensAt = new TimeOnly(18, 0), ClosesAt = new TimeOnly(2, 0) };
        Assert.Equal(OpenState.Open, OpeningHours.StateAt(p, At(1, 23)));
        Assert.Equal(OpenState.Open, OpeningHours.StateAt(p, At(2, 1, 30)));
        Assert.Equal(OpenState.Closed, OpeningHours.StateAt(p, At(2, 3)));
    }

    [Fact]
    public void Day_off_includes_its_own_night_shift_only()
    {
        var p = new Place { OpensAt = new TimeOnly(18, 0), ClosesAt = new TimeOnly(2, 0), WeeklyDayOff = DayOfWeek.Friday };
        Assert.Equal(OpenState.Open, OpeningHours.StateAt(p, At(2, 1)));   // Friday 1am = Thursday's shift
        Assert.Equal(OpenState.Closed, OpeningHours.StateAt(p, At(2, 20))); // Friday evening
        Assert.Equal(OpenState.Closed, OpeningHours.StateAt(p, At(3, 1)));  // Saturday 1am = Friday's shift
        Assert.Equal(OpenState.Open, OpeningHours.StateAt(p, At(3, 20)));
    }

    [Fact]
    public void Unknown_without_hours_and_24h_always_open()
    {
        Assert.Equal(OpenState.Unknown, OpeningHours.StateAt(new Place(), At(1, 12)));
        Assert.Equal(OpenState.Open, OpeningHours.StateAt(new Place { Is24Hours = true }, At(1, 3)));
        Assert.Equal(OpenState.Closed, OpeningHours.StateAt(new Place { Is24Hours = true, WeeklyDayOff = DayOfWeek.Friday }, At(2, 3)));
    }

    [Fact]
    public void Describe_formats_arabic()
    {
        var p = new Place { OpensAt = new TimeOnly(9, 0), ClosesAt = new TimeOnly(23, 30), WeeklyDayOff = DayOfWeek.Friday };
        Assert.Equal("من 9:00 ص إلى 11:30 م · إجازة يوم الجمعة", OpeningHours.Describe(p));
    }
}

public class PhoneTests
{
    [Theory]
    [InlineData("010 1234 5678", "01012345678")]
    [InlineData("+20 101 234 5678", "01012345678")]
    [InlineData("00201012345678", "01012345678")]
    [InlineData("٠١٠١٢٣٤٥٦٧٨", "01012345678")]
    [InlineData("123", "123")]
    public void Normalize(string input, string expected) => Assert.Equal(expected, Phone.Normalize(input));

    [Fact]
    public void WhatsApp_only_for_mobiles()
    {
        Assert.Equal("https://wa.me/201012345678", Phone.WhatsAppLink("01012345678"));
        Assert.Null(Phone.WhatsAppLink("123"));
        Assert.Null(Phone.WhatsAppLink("0402345678"));
        Assert.StartsWith("https://wa.me/201112223334?text=%D8", Phone.WhatsAppLink("01112223334", "السلام"));
    }

    [Theory]
    [InlineData("01012345678", true)]
    [InlineData("01512345678", true)]
    [InlineData("01312345678", false)]
    [InlineData("0101234567", false)]
    public void IsMobile(string n, bool expected) => Assert.Equal(expected, Phone.IsMobile(n));
}

public class FmtTests
{
    private static readonly DateTime Now = new(2026, 10, 1, 12, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void Price_formats_rent_monthly()
    {
        Assert.Equal("1,450,000 جنيه", Fmt.Price(new Property { Price = 1450000, Purpose = ListingPurpose.Sale }));
        Assert.Equal("3,500 جنيه شهرياً", Fmt.Price(new Property { Price = 3500, Purpose = ListingPurpose.Rent }));
    }

    [Theory]
    [InlineData(0.5, "الآن")]
    [InlineData(120, "منذ ساعتين")]
    [InlineData(60 * 5, "منذ 5 ساعات")]
    [InlineData(60 * 24, "منذ يوم")]
    [InlineData(60 * 24 * 15, "منذ 15 يوم")]
    public void Ago(double minutes, string expected) => Assert.Equal(expected, Fmt.Ago(Now.AddMinutes(-minutes), Now));

    [Fact]
    public void Title_includes_rooms_when_known()
    {
        Assert.Equal("شقة للبيع · 140 متر · 3 غرف", new Property { Type = PropertyType.Apartment, Size = 140, Rooms = 3 }.Title);
        Assert.Equal("أرض للإيجار · 400 متر", new Property { Type = PropertyType.Land, Purpose = ListingPurpose.Rent, Size = 400 }.Title);
    }
}

public class FeatureTests
{
    [Theory]
    [InlineData("/Properties/Index", Features.Properties)]
    [InlineData("/Admin/Properties/Edit", Features.Properties)]
    [InlineData("/Directory/Index", null)]
    [InlineData("/Admin/Taxonomy", null)]
    public void Pages_map_to_their_feature(string path, string? key) =>
        Assert.Equal(key, FeatureService.KeyForPage(path));

    [Fact]
    public void A_listing_is_an_offer_by_default_and_reads_as_before()
    {
        var p = new Property { Type = PropertyType.Apartment, Purpose = ListingPurpose.Sale, Size = 140, Rooms = 3, Price = 1_450_000 };
        Assert.Equal(ListingKind.Offer, p.Kind);
        Assert.Equal("شقة للبيع · 140 متر · 3 غرف", p.Title);
        Assert.Equal("1,450,000 جنيه", Fmt.Price(p));
        Assert.Equal("للبيع", ListingKind.Offer.Ar(ListingPurpose.Sale));
        Assert.Equal("تم البيع", ListingPurpose.Sale.ClosedText(ListingKind.Offer));
    }

    [Theory]
    [InlineData(ListingPurpose.Sale, "مطلوب شقة للشراء · من 100 متر", "حتى 900,000 جنيه", "مطلوب للشراء")]
    [InlineData(ListingPurpose.Rent, "مطلوب شقة للإيجار · من 100 متر", "حتى 900,000 جنيه شهرياً", "مطلوب للإيجار")]
    public void A_wanted_listing_says_what_is_looked_for_the_budget_and_the_smallest_size(ListingPurpose purpose, string title, string price, string label)
    {
        var p = new Property { Kind = ListingKind.Wanted, Type = PropertyType.Apartment, Purpose = purpose, Size = 100, Price = 900_000 };
        Assert.Equal(title, p.Title);
        Assert.Equal(price, Fmt.Price(p));
        Assert.Equal(label, ListingKind.Wanted.Ar(purpose));
        Assert.Equal("تم إيجاد عقار", purpose.ClosedText(ListingKind.Wanted));
    }

    [Fact]
    public void Editing_keeps_the_kind_unless_the_form_names_one()
    {
        var p = new Property { Kind = ListingKind.Wanted };
        var input = new PropertyInput
        {
            Purpose = ListingPurpose.Sale, Type = PropertyType.Land, Price = 1, Size = 1, AreaId = 1,
            AdvertiserName = "x", AdvertiserPhone = "01012345678", AdvertiserType = AdvertiserType.Owner,
        };
        input.ApplyTo(p);
        Assert.Equal(ListingKind.Wanted, p.Kind);   // an old form that sends no kind changes nothing
        input.Kind = ListingKind.Offer;
        input.ApplyTo(p);
        Assert.Equal(ListingKind.Offer, p.Kind);
        Assert.Equal(ListingKind.Offer, PropertyInput.From(p).Kind);
    }
}
