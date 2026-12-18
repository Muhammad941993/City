using CityGuide.Web.Services;

namespace CityGuide.Tests;

/// <summary>Folder settings: relative paths start at the site folder (decision 045).</summary>
public class AppPathsTests
{
    private static readonly string Site = Path.Combine(Path.GetTempPath(), "cg-site");

    [Fact]
    public void Relative_paths_start_at_the_site_folder()
    {
        Assert.Equal(Path.Combine(Site, "App_Data", "uploads"), AppPaths.Resolve("App_Data/uploads", Site));
        Assert.Equal(Path.Combine(Site, "wwwroot", "uploads"), AppPaths.Resolve("wwwroot/uploads", Site));
    }

    [Fact]
    public void Absolute_paths_are_kept()
    {
        var elsewhere = Path.Combine(Path.GetTempPath(), "photos");
        Assert.Equal(elsewhere, AppPaths.Resolve(elsewhere, Site));
    }

    [Theory]
    [InlineData("wwwroot/uploads", true)]
    [InlineData("wwwroot", true)]
    [InlineData("App_Data/uploads", false)]
    [InlineData("wwwroot-old/uploads", false)] // same start of the name, different folder
    public void Inside_the_public_web_folder_or_not(string relative, bool inside) =>
        Assert.Equal(inside, AppPaths.IsInside(AppPaths.Resolve(relative, Site), Path.Combine(Site, "wwwroot")));

    [Fact]
    public void No_web_folder_means_not_inside() => Assert.False(AppPaths.IsInside(Site, null));
}
