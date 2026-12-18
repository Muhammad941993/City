namespace CityGuide.Web.Services;

/// <summary>
/// Folder settings (Images:UploadPath, DataProtection:KeysPath) may be absolute or relative. Relative ones start at the
/// site's own folder (the content root), so on SmarterASP.NET "App_Data/uploads" works without knowing the server's
/// h:\root\home\... path (decision 045).
/// </summary>
public static class AppPaths
{
    public static string Resolve(string path, string contentRoot) =>
        Path.GetFullPath(Path.IsPathRooted(path) ? path : Path.Combine(contentRoot, path));

    /// <summary>True when <paramref name="path"/> is <paramref name="folder"/> itself or inside it.</summary>
    public static bool IsInside(string path, string? folder)
    {
        if (string.IsNullOrEmpty(folder)) return false;
        var full = Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
        var root = Path.GetFullPath(folder).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
        return full.StartsWith(root, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
    }
}
