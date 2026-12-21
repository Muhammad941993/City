namespace CityGuide.Web.Domain;

/// <summary>
/// Moderation rules: a property is published for a number of days chosen by the admin (default 14),
/// the advertiser is reminded 3 days before it ends, and a sold/rented listing stays visible with a badge
/// for 7 days. When the time ends the listing is deleted with its photos (if its AutoDelete flag is on) or marked expired.
/// </summary>
public static class ListingRules
{
    public const int DefaultDays = 14;
    public const int MinDays = 1;
    public const int MaxDays = 365;
    public static readonly TimeSpan ReminderBefore = TimeSpan.FromDays(3);
    public static readonly TimeSpan ClosedVisibleFor = TimeSpan.FromDays(7);

    /// <summary>Keeps a day count inside the allowed range.</summary>
    public static int ClampDays(int days) => Math.Clamp(days, MinDays, MaxDays);

    public static void Approve(Property p, DateTime nowUtc, int days = DefaultDays)
    {
        p.Status = ListingStatus.Published;
        p.RejectionReason = null;
        p.PublishedAt = nowUtc;
        p.ExpiresAt = nowUtc.AddDays(ClampDays(days));
        p.ClosedAt = null;
        p.UpdatedAt = nowUtc;
    }

    /// <summary>Extends a published or expired listing for another full period.</summary>
    public static void Renew(Property p, DateTime nowUtc, int days = DefaultDays) => Approve(p, nowUtc, days);

    public static void Reject(Property p, string? reason, DateTime nowUtc)
    {
        p.Status = ListingStatus.Rejected;
        p.RejectionReason = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim();
        p.UpdatedAt = nowUtc;
    }

    public static void Close(Property p, DateTime nowUtc)
    {
        p.Status = ListingStatus.Closed;
        p.ClosedAt = nowUtc;
        p.UpdatedAt = nowUtc;
    }

    public static bool IsPubliclyVisible(Property p, DateTime nowUtc) => p.Status switch
    {
        ListingStatus.Published => p.ExpiresAt is null || p.ExpiresAt > nowUtc,
        ListingStatus.Closed => p.ClosedAt is not null && p.ClosedAt.Value + ClosedVisibleFor > nowUtc,
        _ => false,
    };

    /// <summary>EF-translatable version of <see cref="IsPubliclyVisible"/>.</summary>
    public static IQueryable<Property> WherePubliclyVisible(this IQueryable<Property> q, DateTime nowUtc)
    {
        var closedSince = nowUtc - ClosedVisibleFor;
        return q.Where(p =>
            (p.Status == ListingStatus.Published && (p.ExpiresAt == null || p.ExpiresAt > nowUtc)) ||
            (p.Status == ListingStatus.Closed && p.ClosedAt != null && p.ClosedAt > closedSince));
    }

    public static bool NeedsReminder(Property p, DateTime nowUtc) =>
        p.Status == ListingStatus.Published &&
        p.ExpiresAt is not null &&
        p.ExpiresAt > nowUtc &&
        p.ExpiresAt <= nowUtc + ReminderBefore;

    /// <summary>Marks published listings whose period has ended as expired. Returns how many changed.</summary>
    public static int ExpireDue(IEnumerable<Property> published, DateTime nowUtc)
    {
        var n = 0;
        foreach (var p in published)
        {
            if (p.Status == ListingStatus.Published && p.ExpiresAt is not null && p.ExpiresAt <= nowUtc)
            {
                p.Status = ListingStatus.Expired;
                p.UpdatedAt = nowUtc;
                n++;
            }
        }
        return n;
    }
}
