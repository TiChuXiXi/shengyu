using Microsoft.Win32;
using System.Text.Json;

namespace Shengyu;

internal sealed record Preferences
{
    public int[] Hotkey { get; init; } = [0xA3];
    public string Device { get; init; } = "";
    public bool Indicator { get; init; } = true;
    public bool Punctuation { get; init; } = true;
    public bool TechNames { get; init; } = true;
    public bool Paste { get; init; }
    public string Rules { get; init; } = "";

    static readonly string folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Shengyu");
    static string FilePath => Path.Combine(folder, "settings.json");
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

    public static Preferences Read()
    {
        try
        {
            var p = JsonSerializer.Deserialize<Preferences>(File.ReadAllText(FilePath));
            if (p != null && p.Hotkey is { Length: > 0 } && p.Hotkey.All(k => k is > 0 and < 255)
                && p.Device != null && p.Rules != null && Lexicon.Parse(p.Rules, out _) == null) return p;
        }
        catch (FileNotFoundException) { }
        catch (DirectoryNotFoundException) { }
        catch (Exception e) { Log(e); }
        return new();
    }
    public void Save()
    {
        Directory.CreateDirectory(folder);
        File.WriteAllText(FilePath + ".tmp", JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
        File.Move(FilePath + ".tmp", FilePath, true);
    }
    public static void Log(Exception e)
    {
        try
        {
            Directory.CreateDirectory(folder);
            var path = Path.Combine(folder, "errors.log");
            if (File.Exists(path) && new FileInfo(path).Length > 128000) File.Move(path, path + ".old", true);
            File.AppendAllText(path, $"{DateTime.Now:s} {e.GetType().Name} {e.HResult:X8} {e.StackTrace}\n");
        }
        catch { }
    }
    public static bool Startup
    {
        get { using var key = Registry.CurrentUser.OpenSubKey(RunKey); return key?.GetValue("Shengyu") is string s && s.Contains(Environment.ProcessPath!,StringComparison.OrdinalIgnoreCase); }
        set
        {
            using var key = Registry.CurrentUser.CreateSubKey(RunKey);
            if (value) key.SetValue("Shengyu", $"\"{Environment.ProcessPath}\"");
            else key.DeleteValue("Shengyu", false);
        }
    }
}
