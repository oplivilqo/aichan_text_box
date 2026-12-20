namespace Manosaba.Core.Services;

public static class AssetPathResolver
{
    public static string FindAssetsDirectory(string? startDirectory = null)
    {
        var dir = new DirectoryInfo(startDirectory ?? AppContext.BaseDirectory);
        while (dir is not null)
        {
            var candidate = Path.Combine(dir.FullName, "assets");
            if (Directory.Exists(candidate) && Directory.Exists(Path.Combine(candidate, "chara")))
            {
                return candidate;
            }

            dir = dir.Parent;
        }

        return Path.Combine(AppContext.BaseDirectory, "assets");
    }
}
