namespace CityGuide.Web.Domain;

/// <summary>One on/off switch for a site feature, edited by the admin (see <c>Features</c>).</summary>
public class FeatureSetting
{
    /// <summary>Stable key from <c>Features</c>, e.g. "properties".</summary>
    public string Key { get; set; } = "";

    public bool Enabled { get; set; }
}
