using System;

internal static class KeyInjectorTests
{
    private static int _passed;
    private static int _failed;

    private static int Main()
    {
        Expect((ushort)'S', KeyInjector.FromUiKey("S"), "S vk");
        Expect((ushort)'S', KeyInjector.FromUiKey("s"), "s vk");
        Expect((ushort)'C', KeyInjector.FromUiKey("C"), "C vk");
        Expect(KeyInjector.VkDelete, KeyInjector.FromUiKey("Delete"), "Delete vk");
        Expect(KeyInjector.VkF11, KeyInjector.FromUiKey("F11"), "F11 vk");
        Expect(KeyInjector.VkSnapshot, KeyInjector.FromUiKey("PrtSc"), "PrtSc vk");
        Expect(KeyInjector.VkEscape, KeyInjector.FromUiKey("Esc"), "Esc vk");
        Expect(KeyInjector.VkTab, KeyInjector.FromUiKey("Tab"), "Tab vk");
        Expect(KeyInjector.VkCapital, KeyInjector.FromUiKey("Caps"), "Caps vk");
        Expect(false, KeyInjector.IsExtended(KeyInjector.VkCapital), "Caps not extended");
        Expect((ushort)0, KeyInjector.FromUiKey("Nope"), "unknown vk 0");
        Expect(true, KeyInjector.IsExtended(KeyInjector.VkDelete), "Delete extended");
        Expect(true, KeyInjector.IsExtended(KeyInjector.VkLeft), "Left extended");
        Expect(false, KeyInjector.IsExtended((ushort)'A'), "A not extended");

        int mods;
        string key;
        Expect(true, KeyInjector.TryParseChord("Shift+S", out mods, out key), "parse Shift+S");
        Expect(KeyMods.Shift, mods, "Shift+S mods");
        Expect("S", key, "Shift+S key");

        Expect(true, KeyInjector.TryParseChord("Ctrl+Delete", out mods, out key), "parse Ctrl+Delete");
        Expect(KeyMods.Ctrl, mods, "Ctrl+Delete mods");
        Expect("Delete", key, "Ctrl+Delete key");

        Expect(true, KeyInjector.TryParseChord("Win+Shift+S", out mods, out key), "parse snip");
        Expect(KeyMods.Win | KeyMods.Shift, mods, "snip mods");
        Expect("S", key, "snip key");

        Expect(true, KeyInjector.TryParseChord("Ctrl+Shift+Esc", out mods, out key), "parse taskmgr");
        Expect(KeyMods.Ctrl | KeyMods.Shift, mods, "taskmgr mods");

        Expect(true, KeyInjector.TryParseChord("F11", out mods, out key), "parse F11");
        Expect(KeyMods.None, mods, "F11 no mods");

        Expect(false, KeyInjector.TryParseChord("Ctrl+", out mods, out key), "reject empty key");
        Expect(false, KeyInjector.TryParseChord("Foo+S", out mods, out key), "reject unknown mod");

        KeyStroke[] seq = KeyInjector.BuildChord(KeyMods.Shift, (ushort)'S');
        Expect(4, seq.Length, "Shift+S sequence length");
        Expect(KeyInjector.VkShift, seq[0].Vk, "Shift down first");
        Expect(false, seq[0].KeyUp, "Shift down");
        Expect((ushort)'S', seq[1].Vk, "S down");
        Expect((ushort)'S', seq[2].Vk, "S up");
        Expect(true, seq[2].KeyUp, "S keyup");
        Expect(KeyInjector.VkShift, seq[3].Vk, "Shift up last");
        Expect(true, seq[3].KeyUp, "Shift up");

        seq = KeyInjector.BuildChord(KeyMods.Ctrl, KeyInjector.VkDelete);
        Expect(true, seq[1].Extended, "Delete down extended");
        Expect(true, seq[2].Extended, "Delete up extended");

        seq = KeyInjector.BuildChord(KeyMods.Win | KeyMods.Shift, (ushort)'S');
        Expect(true, seq[0].Vk == KeyInjector.VkShift || seq[0].Vk == KeyInjector.VkLWin, "snip starts with a modifier");
        bool sawWin = false;
        for (int i = 0; i < seq.Length; i++)
        {
            if (seq[i].Vk == KeyInjector.VkLWin)
            {
                sawWin = true;
                Expect(true, seq[i].Extended, "Win is extended");
            }
        }
        Expect(true, sawWin, "snip includes Win");

        KeyInjector.DryRun = true;
        Expect(true, KeyInjector.SendChord(KeyMods.Ctrl, (ushort)'C'), "dry-run send Ctrl+C");
        Expect(true, KeyInjector.LastDryRunSequence != null && KeyInjector.LastDryRunSequence.Length == 4, "dry-run recorded sequence");
        Expect(false, KeyInjector.SendChord(0, 0), "reject vk 0");
        KeyInjector.DryRun = false;

        Console.WriteLine();
        Console.WriteLine("KeyInjector tests: {0} passed, {1} failed", _passed, _failed);
        return _failed == 0 ? 0 : 1;
    }

    private static void Expect(ushort expected, ushort actual, string name)
    {
        if (expected == actual) { _passed++; Console.WriteLine("  PASS  {0}", name); }
        else { _failed++; Console.WriteLine("  FAIL  {0}: expected {1}, got {2}", name, expected, actual); }
    }

    private static void Expect(int expected, int actual, string name)
    {
        if (expected == actual) { _passed++; Console.WriteLine("  PASS  {0}", name); }
        else { _failed++; Console.WriteLine("  FAIL  {0}: expected {1}, got {2}", name, expected, actual); }
    }

    private static void Expect(bool expected, bool actual, string name)
    {
        if (expected == actual) { _passed++; Console.WriteLine("  PASS  {0}", name); }
        else { _failed++; Console.WriteLine("  FAIL  {0}: expected {1}, got {2}", name, expected, actual); }
    }

    private static void Expect(string expected, string actual, string name)
    {
        if (string.Equals(expected, actual, StringComparison.Ordinal))
        { _passed++; Console.WriteLine("  PASS  {0}", name); }
        else { _failed++; Console.WriteLine("  FAIL  {0}: expected '{1}', got '{2}'", name, expected, actual); }
    }
}
