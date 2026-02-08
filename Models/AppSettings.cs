namespace QuickLauncher.Models;

public class AppSettings
{
    public int HotkeyKey { get; set; } = 32; // Default: Space
    public uint HotkeyModifiers { get; set; } = 1; // Default: Alt
}
