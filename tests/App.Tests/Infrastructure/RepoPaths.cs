namespace App.Tests.Infrastructure;

public static class RepoPaths
{
    /// <summary>The project root: the nearest parent directory that holds App.slnx.</summary>
    public static string Root { get; } = FindRoot();

    private static string FindRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "App.slnx")))
            {
                return dir.FullName;
            }
        }

        throw new InvalidOperationException("App.slnx not found above " + AppContext.BaseDirectory);
    }
}
