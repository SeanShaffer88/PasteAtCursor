namespace PasteAtCursor.Core;

/// <summary>Modifier keys for the menu shortcut. The values match the Win32 MOD_* flags.</summary>
[Flags]
public enum HotkeyModifiers
{
    None = 0,
    Alt = 0x0001,
    Control = 0x0002,
    Shift = 0x0004,
    Win = 0x0008
}

/// <summary>
/// A keyboard shortcut such as "ctrl+alt+v", parsed from settings text. Pure parsing, so it can be
/// unit-tested; the platform layer registers the result with Windows. A shortcut needs at least one
/// modifier: a bare key as a global hotkey would eat that key in every program.
/// </summary>
public sealed record HotkeyGesture(HotkeyModifiers Modifiers, string Key)
{
    /// <summary>The Win32 virtual-key code for <see cref="Key"/>.</summary>
    public int VirtualKey => Key.Length == 1 ? Key[0] : 0x70 + (int.Parse(Key[1..]) - 1);

    /// <summary>The shortcut as shown to the user, e.g. "Ctrl+Alt+V".</summary>
    public string Display
    {
        get
        {
            var parts = new List<string>();
            if (Modifiers.HasFlag(HotkeyModifiers.Control)) parts.Add("Ctrl");
            if (Modifiers.HasFlag(HotkeyModifiers.Alt)) parts.Add("Alt");
            if (Modifiers.HasFlag(HotkeyModifiers.Shift)) parts.Add("Shift");
            if (Modifiers.HasFlag(HotkeyModifiers.Win)) parts.Add("Win");
            parts.Add(Key);
            return string.Join("+", parts);
        }
    }

    /// <summary>True when the setting turns the shortcut off: empty, or "none".</summary>
    public static bool IsDisabled(string? text) =>
        string.IsNullOrWhiteSpace(text) || string.Equals(text.Trim(), "none", StringComparison.OrdinalIgnoreCase);

    /// <summary>Parses settings text, or returns null when the shortcut is off or the text is invalid.</summary>
    public static HotkeyGesture? Parse(string? text) => TryParse(text, out var gesture) ? gesture : null;

    public static bool TryParse(string? text, out HotkeyGesture? gesture)
    {
        gesture = null;
        if (IsDisabled(text))
        {
            return false;
        }
        var parts = text!.Split('+', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0)
        {
            return false;
        }
        var modifiers = HotkeyModifiers.None;
        for (int i = 0; i < parts.Length - 1; i++)
        {
            var mod = parts[i].ToLowerInvariant() switch
            {
                "ctrl" or "control" => (HotkeyModifiers?)HotkeyModifiers.Control,
                "alt" => (HotkeyModifiers?)HotkeyModifiers.Alt,
                "shift" => (HotkeyModifiers?)HotkeyModifiers.Shift,
                "win" or "windows" => (HotkeyModifiers?)HotkeyModifiers.Win,
                _ => null
            };
            if (mod is null || (modifiers & mod.Value) != 0)
            {
                return false; // unknown or repeated modifier
            }
            modifiers |= mod.Value;
        }
        if (modifiers == HotkeyModifiers.None)
        {
            return false;
        }
        var key = parts[^1].ToUpperInvariant();
        if (!IsKey(key))
        {
            return false;
        }
        gesture = new HotkeyGesture(modifiers, key);
        return true;
    }

    static bool IsKey(string key)
    {
        if (key.Length == 1)
        {
            return key[0] is (>= 'A' and <= 'Z') or (>= '0' and <= '9');
        }
        // F1 to F24.
        return key.Length is 2 or 3 && key[0] == 'F'
            && int.TryParse(key[1..], out var n) && n is >= 1 and <= 24;
    }
}
