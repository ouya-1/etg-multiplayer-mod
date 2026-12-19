#requires -Version 7.0
# Offline check of the HUD's actual selection and binding code.
$ErrorActionPreference = 'Stop'
$src = Join-Path (Split-Path -Parent $PSScriptRoot) 'src'
function Get-MethodText($file, $name) {
    $source = [IO.File]::ReadAllText((Join-Path $src "EtgMultiplayer$file.cs"))
    $match = [regex]::Match($source, "(?ms)^( +)private (?:static )?\w+ $name\(.*?^\1\}")
    if (!$match.Success) { throw "Missing method $name" }
    $match.Value
}
$methods = @(
    Get-MethodText CoopCommsHud ControllerKey
    Get-MethodText CoopCommsHud StickSelection
    Get-MethodText CoopCommsHud Sector
    Get-MethodText CoopCommsHud RefreshHints
    Get-MethodText KeyConflictNotice MultiplayerKey
    Get-MethodText ModPresentationUi CommitRebindKey
)
Add-Type -TypeDefinition @"
using System;
public class CoopCommsInputTests
{
    enum KeyCode { None, Escape, T, H, F8, K, JoystickButton0, JoystickButton1, Joystick8Button19 }
    class Binding { public KeyCode Value = KeyCode.None; }
    Binding cfgToggleKey = new Binding(), cfgInviteKey = new Binding(), cfgShareKey = new Binding(),
        cfgPickupCycleKey = new Binding(), cfgDropInfoToggleKey = new Binding { Value = KeyCode.F8 },
        cfgSignalWheelKey = new Binding { Value = KeyCode.T }, cfgPingKey = new Binding { Value = KeyCode.H };
    KeyCode DropInfoToggleKey { get { return cfgDropInfoToggleKey.Value; } }
    static class Config { public static void Save() {} }
    void RefreshKeyConflicts() {}
    void ShowKeyConflict(int target) {}
    string MultiplayerKeyLabel(int target) { return target.ToString(); }
    void LogBoth(string message) {}
    KeyCode hintWheel, hintPing;
    bool hintChinese;
    string playHint, wheelHint, mapHint;
    static readonly string[] English = new string[6];
    struct Vector2
    {
        public float x, y;
        public float sqrMagnitude { get { return x*x + y*y; } }
    }
    static class Mathf
    {
        public const float PI = (float)Math.PI;
        public static float Atan2(float x, float y) { return (float)Math.Atan2(x,y); }
        public static int FloorToInt(float v) { return (int)Math.Floor(v); }
    }
    class PlayerController {}
    class Stick { public Vector2 Vector; }
    class Actions { public Stick Aim = new Stick(); }
    class BraveInput { public Actions ActiveActions = new Actions(); }
    static BraveInput pad = new BraveInput();
    static bool TryGetBraveInput(PlayerController player, out BraveInput input)
    { input = pad; return player != null; }
    $($methods -join [Environment]::NewLine)
    static void Check(bool ok, string label) { if (!ok) throw new Exception(label); }
    public void Run()
    {
        Check(MultiplayerKey(5) == KeyCode.T && MultiplayerKey(6) == KeyCode.H, "defaults");
        RefreshHints(MultiplayerKey(5), MultiplayerKey(6), false);
        string previous = playHint;
        CommitRebindKey(5, KeyCode.JoystickButton0);
        CommitRebindKey(6, KeyCode.JoystickButton1);
        CommitRebindKey(5, KeyCode.Escape);
        Check(MultiplayerKey(5) == KeyCode.JoystickButton0 && MultiplayerKey(6) == KeyCode.JoystickButton1
            && MultiplayerKey(4) == KeyCode.F8, "independent rebind and cancel");
        RefreshHints(MultiplayerKey(5), MultiplayerKey(6), false);
        Check(playHint != previous && mapHint.Contains("center") && wheelHint.Contains("stick"), "pad hints");
        previous = playHint;
        RefreshHints(MultiplayerKey(5), MultiplayerKey(6), true);
        Check(previous != playHint, "language switch");
        CommitRebindKey(6, KeyCode.K);
        Check(!ControllerKey(MultiplayerKey(6)) && ControllerKey(KeyCode.Joystick8Button19), "mixed input");
        PlayerController player = new PlayerController();
        Check(StickSelection(null) == -1 && StickSelection(player) == -1, "no input");
        pad.ActiveActions.Aim.Vector = new Vector2 { x = .1f, y = .1f };
        Check(StickSelection(player) == -1, "stick drift");
        for (int i = 0; i < 6; ++i)
        {
            double a = Math.PI * i / 3;
            pad.ActiveActions.Aim.Vector = new Vector2 { x = (float)Math.Sin(a), y = (float)Math.Cos(a) };
            Check(StickSelection(player) == i, "sector " + i);
        }
    }
}
"@
[CoopCommsInputTests]::new().Run()
Write-Output 'COOP_COMMS_INPUT passed'
