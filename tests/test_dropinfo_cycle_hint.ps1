#requires -Version 7.0
param([string]$SourceRoot = (Split-Path -Parent $PSScriptRoot))
$ErrorActionPreference = 'Stop'
# Compile the full text class in memory. Do not read/write player config or load Unity.
$product = [IO.File]::ReadAllText((Join-Path $SourceRoot 'src/EtgMultiplayerDropInfoText.cs'))
$fixture = @'
namespace BepInEx { public static class Paths { public static string ConfigPath { get { throw new System.NotSupportedException(); } } } }
namespace UnityEngine {
    public enum KeyCode { None, V, G }
    public static class Time { public static float unscaledTime; }
    public static class JsonUtility {
        public static T FromJson<T>(string json) { throw new System.NotSupportedException(); }
        public static string ToJson(object value, bool pretty) { throw new System.NotSupportedException(); }
    }
}
public class PickupObject { public enum ItemQuality { COMMON } }
public class ProjectileModule { public enum ShootStyle { Beam } }
public enum GunClass { NONE }
public class ShopItemController { public enum ShopCurrencyType { COINS } }
namespace EtgMultiplayer {
    public partial class EtgMultiplayerPlugin {
        private UnityEngine.KeyCode PickupCycleKey = UnityEngine.KeyCode.V;
        private void LogBoth(string unused) { }
        public static void TestCycleHint() {
            var p = new EtgMultiplayerPlugin();
            var fails = new System.Collections.Generic.List<string>();
            System.Action<bool,string> check = (ok, name) => { if (!ok) fails.Add(name); };
            check(p.DropInfoTextCycleHint() == "V 切换 · 循环回自动", "startup builtin");
            p.BindDropInfoText(null);
            p.PickupCycleKey = UnityEngine.KeyCode.G;
            check(p.DropInfoTextCycleHint() == "G 切换 · 循环回自动", "rebind builtin without reload");
            p.BindDropInfoText(new DropInfoTextDocument { cycleHint = "Next {0} / {0}" });
            check(p.DropInfoTextCycleHint() == "Next G / G", "render custom template");
            p.PickupCycleKey = UnityEngine.KeyCode.V;
            string rendered = p.DropInfoTextCycleHint();
            check(rendered == "Next V / V", "rebind custom without reload");
            check(object.ReferenceEquals(rendered, p.DropInfoTextCycleHint()), "reuse stable formatted text");
            p.BindDropInfoText(new DropInfoTextDocument { cycleHint = "换用 {0}" });
            check(p.DropInfoTextCycleHint() == "换用 V", "replace template without changing key");
            p.BindDropInfoText(new DropInfoTextDocument { cycleHint = "Next item" });
            p.PickupCycleKey = UnityEngine.KeyCode.G;
            check(p.DropInfoTextCycleHint() == "Next item", "literal stays literal");
            p.BindDropInfoText(new DropInfoTextDocument { cycleHint = "" });
            check(p.DropInfoTextCycleHint() == "G 切换 · 循环回自动", "empty field falls back");
            if (fails.Count != 0) throw new System.Exception(string.Join("; ", fails.ToArray()));
        }
    }
}
'@
Add-Type -TypeDefinition ($product + "`n" + $fixture) -IgnoreWarnings -WarningAction SilentlyContinue
[EtgMultiplayer.EtgMultiplayerPlugin]::TestCycleHint()
'DROP_INFO_CYCLE_HINT PASS (text class only; no Unity or config I/O)'
