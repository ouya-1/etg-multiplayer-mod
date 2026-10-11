using System;
using System.IO;
using BepInEx;
using UnityEngine;

public static class ProbeIsolationEvidence
{
    // This fallback only redirects subsequent access. It does not prove that
    // native startup used the isolated path; only the preloader emits that receipt.
    public static void EnsureIsolatedSavePath(string output)
    {
        string isolatedSave = Path.Combine(output, "save");
        string isolatedLegacy = Path.Combine(output, "save-legacy");
        Directory.CreateDirectory(isolatedSave);
        Directory.CreateDirectory(isolatedLegacy);
        SaveManager.SavePath = isolatedSave;
        SaveManager.OldSavePath = isolatedLegacy;
        File.WriteAllText(Path.Combine(output, "save-patch.txt"), SaveManager.SavePath);
    }
    public static void Record(string output)
    {
        string expected = Path.GetFullPath(Path.Combine(output, "BepInEx"));
        Require(Paths.BepInExRootPath, expected);
        Require(Paths.PluginPath, Path.Combine(expected, "plugins"));
        Require(Paths.ConfigPath, Path.Combine(expected, "config"));
        Require(SaveManager.SavePath, Path.Combine(output, "save"));
        Require(SaveManager.OldSavePath, Path.Combine(output, "save-legacy"));
        Require(File.ReadAllText(Path.Combine(output, "save-patch.txt")), SaveManager.SavePath);
        File.WriteAllLines(Path.Combine(output, "isolation.tsv"), new[] {
            "pid\t" + System.Diagnostics.Process.GetCurrentProcess().Id,
            "executable\t" + Paths.ExecutablePath,
            "bepinex\t" + Paths.BepInExRootPath,
            "plugins\t" + Paths.PluginPath,
            "config\t" + Paths.ConfigPath,
            "save\t" + SaveManager.SavePath,
            "legacy\t" + SaveManager.OldSavePath,
            "runtimeSaveRedirect\tTrue",
            "preloaderSaveRedirect\t" + (File.Exists(Path.Combine(output, "save-preloader.txt"))
                && string.Equals(File.ReadAllText(Path.Combine(output, "save-preloader.txt")),
                    SaveManager.SavePath, StringComparison.OrdinalIgnoreCase))
        });
    }
    private static void Require(string actual, string expected)
    {
        if (!string.Equals(Path.GetFullPath(actual), Path.GetFullPath(expected), StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Probe isolation mismatch: " + actual + " != " + expected);
    }
}
