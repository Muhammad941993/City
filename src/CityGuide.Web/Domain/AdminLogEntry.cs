using System.ComponentModel.DataAnnotations;

namespace CityGuide.Web.Domain;

/// <summary>One thing an admin did (approved, edited, deleted...), kept so it can be looked up later at /admin/log.</summary>
public class AdminLogEntry
{
    public int Id { get; set; }

    public DateTime At { get; set; }

    /// <summary>The admin's login (email). "system" when there is no signed-in user (for example in tests).</summary>
    [MaxLength(256)]
    public string Admin { get; set; } = "";

    /// <summary>Machine key such as "place.approve" (see AdminLog.Labels for the Arabic text shown on the page).</summary>
    [MaxLength(40)]
    public string Action { get; set; } = "";

    /// <summary>"Place", "Property", "Report", "Import" ... used to link to the right admin page.</summary>
    [MaxLength(20)]
    public string? TargetType { get; set; }

    public int? TargetId { get; set; }

    /// <summary>Short human-readable description, written when the action happened (so it stays readable after a delete).</summary>
    [MaxLength(300)]
    public string Summary { get; set; } = "";
}
