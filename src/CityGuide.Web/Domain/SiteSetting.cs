namespace CityGuide.Web.Domain;

/// <summary>A text setting the admin can change from the dashboard (e.g. the city name). Overrides appsettings.</summary>
public class SiteSetting
{
    public string Key { get; set; } = "";

    public string Value { get; set; } = "";
}
