using System;

/// <summary>One predefined on-screen keyboard combo (v1 catalog is static).</summary>
internal sealed class ComboEntry
{
    public string Id;
    public string Label;
    public string Chord;
    public int Mods;
    public ushort Vk;

    public ComboEntry(string id, string label, string chord, int mods, ushort vk)
    {
        Id = id;
        Label = label;
        Chord = chord;
        Mods = mods;
        Vk = vk;
    }
}

/// <summary>
/// Starter one-click combinations. Later an editor can persist extras to LocalAppData.
/// </summary>
internal static class ComboCatalog
{
    private static readonly ComboEntry[] Items = Build();

    public static ComboEntry[] All()
    {
        return Items;
    }

    public static int Count
    {
        get { return Items.Length; }
    }

    public static ComboEntry Find(string id)
    {
        if (string.IsNullOrEmpty(id))
            return null;
        for (int i = 0; i < Items.Length; i++)
        {
            if (string.Equals(Items[i].Id, id, StringComparison.OrdinalIgnoreCase))
                return Items[i];
        }
        return null;
    }

    private static ComboEntry[] Build()
    {
        string[] ids = new string[]
        {
            "shift-s", "ctrl-delete", "snip",
            "ctrl-c", "ctrl-v", "ctrl-x", "ctrl-z", "ctrl-a",
            "alt-tab", "alt-f4", "win-d", "ctrl-shift-esc",
            "prtsc", "f11"
        };
        string[] labels = new string[]
        {
            "Shift+S", "Ctrl+Delete", "Snip",
            "Copy", "Paste", "Cut", "Undo", "Select all",
            "Alt+Tab", "Alt+F4", "Show desktop", "Task Manager",
            "Print screen", "F11"
        };
        string[] chords = new string[]
        {
            "Shift+S", "Ctrl+Delete", "Win+Shift+S",
            "Ctrl+C", "Ctrl+V", "Ctrl+X", "Ctrl+Z", "Ctrl+A",
            "Alt+Tab", "Alt+F4", "Win+D", "Ctrl+Shift+Esc",
            "PrtSc", "F11"
        };
        ComboEntry[] list = new ComboEntry[ids.Length];
        for (int i = 0; i < ids.Length; i++)
        {
            int mods;
            string key;
            if (!KeyInjector.TryParseChord(chords[i], out mods, out key))
                throw new InvalidOperationException("Bad catalog chord: " + chords[i]);
            list[i] = new ComboEntry(ids[i], labels[i], chords[i], mods, KeyInjector.FromUiKey(key));
        }
        return list;
    }
}
