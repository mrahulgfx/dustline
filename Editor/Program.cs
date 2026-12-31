namespace Dustline.Editor;

internal static class Program
{
    /// <summary>Looks at hands, guns and characters without playing. Edits the files in the project, not the copies beside the program.</summary>
    [STAThread]
    private static int Main(string[] args)
    {
        ApplicationConfiguration.Initialize();
        string? assets = args.FirstOrDefault(Directory.Exists) ?? FindAssets(AppContext.BaseDirectory);
        if (assets is null)
        {
            MessageBox.Show("The Assets folder of the project was not found.", "Dustline Editor", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return 1;
        }

        using var window = new EditorWindow(assets);
        Application.Run(window);
        return 0;
    }

    private static string? FindAssets(string from)
    {
        for (DirectoryInfo? folder = new(from); folder is not null; folder = folder.Parent)
        {
            if (File.Exists(Path.Combine(folder.FullName, "Dustline.slnx")))
            {
                return Path.Combine(folder.FullName, "Assets");
            }
        }

        return null;
    }
}
