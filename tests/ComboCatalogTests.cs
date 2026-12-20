using System;

internal static class ComboCatalogTests
{
    private static int _passed;
    private static int _failed;

    private static int Main()
    {
        ComboEntry[] all = ComboCatalog.All();
        Expect(14, ComboCatalog.Count, "starter count is 14");
        Expect(14, all.Length, "All length matches Count");

        string[] ids = new string[]
        {
            "shift-s", "ctrl-delete", "snip",
            "ctrl-c", "ctrl-v", "ctrl-x", "ctrl-z", "ctrl-a",
            "alt-tab", "alt-f4", "win-d", "ctrl-shift-esc",
            "prtsc", "f11"
        };
        for (int i = 0; i < ids.Length; i++)
            Expect(true, ComboCatalog.Find(ids[i]) != null, "find " + ids[i]);

        ComboEntry shiftS = ComboCatalog.Find("shift-s");
        Expect(KeyMods.Shift, shiftS.Mods, "Shift+S mods");
        Expect((ushort)'S', shiftS.Vk, "Shift+S vk");
        Expect("Shift+S", shiftS.Chord, "Shift+S chord");

        ComboEntry del = ComboCatalog.Find("ctrl-delete");
        Expect(KeyMods.Ctrl, del.Mods, "Ctrl+Delete mods");
        Expect(KeyInjector.VkDelete, del.Vk, "Ctrl+Delete vk");

        ComboEntry snip = ComboCatalog.Find("snip");
        Expect(KeyMods.Win | KeyMods.Shift, snip.Mods, "snip mods");
        Expect((ushort)'S', snip.Vk, "snip vk");
        Expect("Win+Shift+S", snip.Chord, "snip chord");

        ComboEntry tm = ComboCatalog.Find("ctrl-shift-esc");
        Expect(KeyMods.Ctrl | KeyMods.Shift, tm.Mods, "taskmgr mods");
        Expect(KeyInjector.VkEscape, tm.Vk, "taskmgr vk");

        ComboEntry f11 = ComboCatalog.Find("f11");
        Expect(KeyMods.None, f11.Mods, "F11 no mods");
        Expect(KeyInjector.VkF11, f11.Vk, "F11 vk");

        ComboEntry prt = ComboCatalog.Find("prtsc");
        Expect(KeyInjector.VkSnapshot, prt.Vk, "PrtSc vk");

        Expect(true, ComboCatalog.Find("missing") == null, "unknown id null");
        Expect(true, ComboCatalog.Find("") == null, "empty id null");
        Expect(true, ComboCatalog.Find(null) == null, "null id null");

        // Unique ids
        for (int i = 0; i < all.Length; i++)
        {
            Expect(true, !string.IsNullOrEmpty(all[i].Id), "id present " + i);
            Expect(true, !string.IsNullOrEmpty(all[i].Label), "label present " + all[i].Id);
            Expect(true, all[i].Vk != 0, "vk present " + all[i].Id);
            for (int j = i + 1; j < all.Length; j++)
                Expect(false, string.Equals(all[i].Id, all[j].Id, StringComparison.OrdinalIgnoreCase), "unique " + all[i].Id);
        }

        Console.WriteLine();
        Console.WriteLine("ComboCatalog tests: {0} passed, {1} failed", _passed, _failed);
        return _failed == 0 ? 0 : 1;
    }

    private static void Expect(int expected, int actual, string name)
    {
        if (expected == actual) { _passed++; Console.WriteLine("  PASS  {0}", name); }
        else { _failed++; Console.WriteLine("  FAIL  {0}: expected {1}, got {2}", name, expected, actual); }
    }

    private static void Expect(ushort expected, ushort actual, string name)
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
