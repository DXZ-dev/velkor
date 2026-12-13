namespace Velkor.Windows;

public static class AppPaths
{
    public static string Root { get; set; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Velkor");

    public static string Journal => Ensure(Path.Combine(Root, "journal"));
    public static string Sessions => Ensure(Path.Combine(Root, "sessions"));
    public static string Backups => Ensure(Path.Combine(Root, "backups"));
    public static string Settings => Path.Combine(Ensure(Root), "settings.json");

    private static string Ensure(string p) { Directory.CreateDirectory(p); return p; }

    /// <summary>Escribe un archivo de forma atómica (no queda a medias si se corta la luz).</summary>
    public static void WriteAtomic(string path, string content)
    {
        string tmp = path + ".tmp";
        File.WriteAllText(tmp, content);
        File.Move(tmp, path, overwrite: true);
    }
}
