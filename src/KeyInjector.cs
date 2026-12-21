using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

/// <summary>Modifier bits used by the on-screen keyboard and combo catalog.</summary>
internal static class KeyMods
{
    public const int None = 0;
    public const int Ctrl = 1;
    public const int Shift = 2;
    public const int Alt = 4;
    public const int Win = 8;
}

/// <summary>One keyboard event in a SendInput sequence (testable without injecting).</summary>
internal struct KeyStroke
{
    public ushort Vk;
    public bool KeyUp;
    public bool Extended;

    public KeyStroke(ushort vk, bool keyUp, bool extended)
    {
        Vk = vk;
        KeyUp = keyUp;
        Extended = extended;
    }
}

/// <summary>
/// Maps UI key names to virtual-key codes and injects chords with SendInput.
/// Tests exercise mapping and sequence building only — never SendInput.
/// </summary>
internal static class KeyInjector
{
    public static string LastError { get; private set; }

    /// <summary>When true, SendChord records the sequence and skips SendInput (unit tests).</summary>
    public static bool DryRun = false;
    public static KeyStroke[] LastDryRunSequence;

    public const ushort VkBack = 0x08;
    public const ushort VkTab = 0x09;
    public const ushort VkReturn = 0x0D;
    public const ushort VkShift = 0x10;
    public const ushort VkControl = 0x11;
    public const ushort VkMenu = 0x12;
    public const ushort VkCapital = 0x14;
    public const ushort VkEscape = 0x1B;
    public const ushort VkSpace = 0x20;
    public const ushort VkLeft = 0x25;
    public const ushort VkUp = 0x26;
    public const ushort VkRight = 0x27;
    public const ushort VkDown = 0x28;
    public const ushort VkSnapshot = 0x2C;
    public const ushort VkDelete = 0x2E;
    public const ushort VkLWin = 0x5B;
    public const ushort VkF1 = 0x70;
    public const ushort VkF4 = 0x73;
    public const ushort VkF11 = 0x7A;
    public const ushort VkF12 = 0x7B;

    private const uint InputKeyboard = 1;
    private const uint KeyeventfExtendedkey = 0x0001;
    private const uint KeyeventfKeyup = 0x0002;

    public static bool IsExtended(ushort vk)
    {
        return vk == VkDelete || vk == VkLeft || vk == VkUp || vk == VkRight || vk == VkDown
            || vk == VkLWin || vk == 0x5C || vk == 0xA3 || vk == 0xA5
            || vk == 0x21 || vk == 0x22 || vk == 0x23 || vk == 0x24 || vk == 0x2D
            || vk == VkSnapshot;
    }

    /// <summary>Resolve a UI token (e.g. "S", "Delete", "F11", "PrtSc") to a VK.</summary>
    public static bool TryFromUiKey(string token, out ushort vk)
    {
        vk = 0;
        if (string.IsNullOrEmpty(token))
            return false;
        string t = token.Trim();
        if (t.Length == 1)
        {
            char c = t[0];
            if (c >= 'a' && c <= 'z')
                c = (char)(c - 32);
            if ((c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9'))
            {
                vk = (ushort)c;
                return true;
            }
            ushort punct;
            if (TryPunct(c, out punct))
            {
                vk = punct;
                return true;
            }
            return false;
        }

        if (string.Equals(t, "Esc", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(t, "Escape", StringComparison.OrdinalIgnoreCase))
        { vk = VkEscape; return true; }
        if (string.Equals(t, "Tab", StringComparison.OrdinalIgnoreCase))
        { vk = VkTab; return true; }
        if (string.Equals(t, "Caps", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(t, "CapsLock", StringComparison.OrdinalIgnoreCase))
        { vk = VkCapital; return true; }
        if (string.Equals(t, "Backspace", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(t, "Bksp", StringComparison.OrdinalIgnoreCase))
        { vk = VkBack; return true; }
        if (string.Equals(t, "Enter", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(t, "Return", StringComparison.OrdinalIgnoreCase))
        { vk = VkReturn; return true; }
        if (string.Equals(t, "Space", StringComparison.OrdinalIgnoreCase))
        { vk = VkSpace; return true; }
        if (string.Equals(t, "Delete", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(t, "Del", StringComparison.OrdinalIgnoreCase))
        { vk = VkDelete; return true; }
        if (string.Equals(t, "Left", StringComparison.OrdinalIgnoreCase))
        { vk = VkLeft; return true; }
        if (string.Equals(t, "Right", StringComparison.OrdinalIgnoreCase))
        { vk = VkRight; return true; }
        if (string.Equals(t, "Up", StringComparison.OrdinalIgnoreCase))
        { vk = VkUp; return true; }
        if (string.Equals(t, "Down", StringComparison.OrdinalIgnoreCase))
        { vk = VkDown; return true; }
        if (string.Equals(t, "PrtSc", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(t, "PrintScreen", StringComparison.OrdinalIgnoreCase))
        { vk = VkSnapshot; return true; }
        if (string.Equals(t, "Ctrl", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(t, "Control", StringComparison.OrdinalIgnoreCase))
        { vk = VkControl; return true; }
        if (string.Equals(t, "Shift", StringComparison.OrdinalIgnoreCase))
        { vk = VkShift; return true; }
        if (string.Equals(t, "Alt", StringComparison.OrdinalIgnoreCase))
        { vk = VkMenu; return true; }
        if (string.Equals(t, "Win", StringComparison.OrdinalIgnoreCase))
        { vk = VkLWin; return true; }

        if (t.Length >= 2 && (t[0] == 'F' || t[0] == 'f'))
        {
            int n;
            if (int.TryParse(t.Substring(1), out n) && n >= 1 && n <= 12)
            {
                vk = (ushort)(VkF1 + n - 1);
                return true;
            }
        }
        return false;
    }

    public static ushort FromUiKey(string token)
    {
        ushort vk;
        if (!TryFromUiKey(token, out vk))
            return 0;
        return vk;
    }

    public static int ParseMods(string chordPrefix)
    {
        int mods = KeyMods.None;
        if (string.IsNullOrEmpty(chordPrefix))
            return mods;
        string[] parts = chordPrefix.Split(new char[] { '+' }, StringSplitOptions.RemoveEmptyEntries);
        for (int i = 0; i < parts.Length; i++)
        {
            string p = parts[i].Trim();
            if (string.Equals(p, "Ctrl", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(p, "Control", StringComparison.OrdinalIgnoreCase))
                mods |= KeyMods.Ctrl;
            else if (string.Equals(p, "Shift", StringComparison.OrdinalIgnoreCase))
                mods |= KeyMods.Shift;
            else if (string.Equals(p, "Alt", StringComparison.OrdinalIgnoreCase))
                mods |= KeyMods.Alt;
            else if (string.Equals(p, "Win", StringComparison.OrdinalIgnoreCase))
                mods |= KeyMods.Win;
        }
        return mods;
    }

    /// <summary>Parse "Ctrl+Shift+Esc" into mods + key token.</summary>
    public static bool TryParseChord(string chord, out int mods, out string keyToken)
    {
        mods = KeyMods.None;
        keyToken = "";
        if (string.IsNullOrEmpty(chord))
            return false;
        string trimmed = chord.Trim();
        if (trimmed.Length == 0 || trimmed[trimmed.Length - 1] == '+')
            return false;
        string[] parts = trimmed.Split(new char[] { '+' }, StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0)
            return false;
        keyToken = parts[parts.Length - 1].Trim();
        for (int i = 0; i < parts.Length - 1; i++)
        {
            string p = parts[i].Trim();
            if (string.Equals(p, "Ctrl", StringComparison.OrdinalIgnoreCase))
                mods |= KeyMods.Ctrl;
            else if (string.Equals(p, "Shift", StringComparison.OrdinalIgnoreCase))
                mods |= KeyMods.Shift;
            else if (string.Equals(p, "Alt", StringComparison.OrdinalIgnoreCase))
                mods |= KeyMods.Alt;
            else if (string.Equals(p, "Win", StringComparison.OrdinalIgnoreCase))
                mods |= KeyMods.Win;
            else
                return false;
        }
        ushort vk;
        return TryFromUiKey(keyToken, out vk);
    }

    public static KeyStroke[] BuildChord(int mods, ushort vk)
    {
        List<KeyStroke> list = new List<KeyStroke>();
        AddMod(list, mods, KeyMods.Ctrl, VkControl, false, false);
        AddMod(list, mods, KeyMods.Shift, VkShift, false, false);
        AddMod(list, mods, KeyMods.Alt, VkMenu, false, false);
        AddMod(list, mods, KeyMods.Win, VkLWin, false, true);
        bool ext = IsExtended(vk);
        list.Add(new KeyStroke(vk, false, ext));
        list.Add(new KeyStroke(vk, true, ext));
        AddMod(list, mods, KeyMods.Win, VkLWin, true, true);
        AddMod(list, mods, KeyMods.Alt, VkMenu, true, false);
        AddMod(list, mods, KeyMods.Shift, VkShift, true, false);
        AddMod(list, mods, KeyMods.Ctrl, VkControl, true, false);
        return list.ToArray();
    }

    public static bool SendChord(int mods, ushort vk)
    {
        LastError = "";
        if (vk == 0)
        {
            LastError = "Unknown key";
            return false;
        }
        KeyStroke[] seq = BuildChord(mods, vk);
        if (DryRun)
        {
            LastDryRunSequence = seq;
            return true;
        }
        return SendSequence(seq);
    }

    public static bool SendUiChord(string chord)
    {
        int mods;
        string key;
        if (!TryParseChord(chord, out mods, out key))
        {
            LastError = "Bad chord";
            return false;
        }
        return SendChord(mods, FromUiKey(key));
    }

    private static void AddMod(List<KeyStroke> list, int mods, int bit, ushort vk, bool keyUp, bool extended)
    {
        if ((mods & bit) == 0)
            return;
        list.Add(new KeyStroke(vk, keyUp, extended));
    }

    private static bool SendSequence(KeyStroke[] seq)
    {
        if (seq == null || seq.Length == 0)
            return true;
        INPUT[] inputs = new INPUT[seq.Length];
        for (int i = 0; i < seq.Length; i++)
        {
            inputs[i] = new INPUT();
            inputs[i].type = InputKeyboard;
            inputs[i].U.ki.wVk = seq[i].Vk;
            inputs[i].U.ki.wScan = (ushort)MapVirtualKey(seq[i].Vk, 0);
            uint flags = 0;
            if (seq[i].KeyUp)
                flags |= KeyeventfKeyup;
            if (seq[i].Extended)
                flags |= KeyeventfExtendedkey;
            inputs[i].U.ki.dwFlags = flags;
            inputs[i].U.ki.time = 0;
            inputs[i].U.ki.dwExtraInfo = IntPtr.Zero;
        }
        uint sent = SendInput((uint)inputs.Length, inputs, Marshal.SizeOf(typeof(INPUT)));
        if (sent != (uint)inputs.Length)
        {
            LastError = "Could not send keys";
            return false;
        }
        return true;
    }

    private static bool TryPunct(char c, out ushort vk)
    {
        vk = 0;
        switch (c)
        {
            case '`': vk = 0xC0; return true;
            case '-': vk = 0xBD; return true;
            case '=': vk = 0xBB; return true;
            case '[': vk = 0xDB; return true;
            case ']': vk = 0xDD; return true;
            case '\\': vk = 0xDC; return true;
            case ';': vk = 0xBA; return true;
            case '\'': vk = 0xDE; return true;
            case ',': vk = 0xBC; return true;
            case '.': vk = 0xBE; return true;
            case '/': vk = 0xBF; return true;
            default: return false;
        }
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint SendInput(uint nInputs, INPUT[] pInputs, int cbSize);

    [DllImport("user32.dll")]
    private static extern uint MapVirtualKey(uint uCode, uint uMapType);

    [StructLayout(LayoutKind.Sequential)]
    private struct INPUT
    {
        public uint type;
        public InputUnion U;
    }

    [StructLayout(LayoutKind.Explicit)]
    private struct InputUnion
    {
        [FieldOffset(0)]
        public MOUSEINPUT mi;
        [FieldOffset(0)]
        public KEYBDINPUT ki;
        [FieldOffset(0)]
        public HARDWAREINPUT hi;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MOUSEINPUT
    {
        public int dx;
        public int dy;
        public uint mouseData;
        public uint dwFlags;
        public uint time;
        public IntPtr dwExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct KEYBDINPUT
    {
        public ushort wVk;
        public ushort wScan;
        public uint dwFlags;
        public uint time;
        public IntPtr dwExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct HARDWAREINPUT
    {
        public uint uMsg;
        public ushort wParamL;
        public ushort wParamH;
    }
}
