#requires -Version 7.0
$ErrorActionPreference = 'Stop'
$runtime = Join-Path ((Join-Path $PSScriptRoot '../../..')) 'src/Runtime'
$options = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion(
    [Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)

function Read-Unit([string]$name) {
    $source = [IO.File]::ReadAllText((Join-Path $runtime $name))
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($source, $options, $name)
    $errors = @($tree.GetDiagnostics() | Where-Object Severity -eq Error)
    if ($errors.Count) { throw ($errors -join [Environment]::NewLine) }
    $tree.GetRoot()
}

$plugin = (Read-Unit 'EtgMultiplayerMod.cs').Members[0].Members[0]
$unit = Read-Unit 'EtgMultiplayerRuntimeConfigState.cs'
$state = $unit.Members[0].Members[0]
$fields = @($plugin.Members | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and
    $_.Modifiers.ToString() -notmatch '\b(static|const)\b'
})
# Count variables, not declarations (several declarations hold multiple fields).
$variables = @($fields | ForEach-Object { $_.Declaration.Variables })
$owner = @($fields | Where-Object { $_.Declaration.Type.ToString() -ceq 'EtgMultiplayerRuntimeConfigState' })
# G2's 84 fields were further reduced by Phase 2: ten raw session/panel fields out, two owner fields in.
$phase2Owners = @($variables.Identifier.ValueText | Where-Object { $_ -cin 'sessionFloorFollow','lobbyPanelInput' })
$retired = 'localSessionLeftNatively','panelOpen','panelEscapeConsumedFrame','ipField','hostSeed','sessionSeedCache',
    'lastFollowedFloor','pendingStartSeen','startLoadTimer','followLoadTimer'
$raw = @($variables.Identifier.ValueText | Where-Object { $_ -cin $retired })
if ($phase2Owners.Count -ne 2 -or $raw.Count -ne 0 -or $owner.Count -ne 1 -or
    $owner[0].ToString() -cne 'private EtgMultiplayerRuntimeConfigState runtimeConfig;') {
    throw "Startup/config field ownership changed"
}
if ($state -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.StructDeclarationSyntax] -or
    $state.Modifiers.ToString() -cne 'internal' -or $state.Identifier.ValueText -cne 'EtgMultiplayerRuntimeConfigState' -or
    $state.Members.Count -ne 8 -or @($state.Members | Where-Object {
        $_ -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -or
        $_.Modifiers.ToString() -cne 'internal' -or $_.Declaration.Type.ToString() -cnotmatch '^ConfigEntry<(bool|string)>$' -or
        $_.Declaration.Variables.Count -ne 1
    }).Count) { throw 'Expected a non-partial struct with eight ConfigEntry references only' }

# Pre-G2 startup trace, with only the eight field paths renamed. Keep interleaved
# helper calls and immediate switches; compare targets, sections, keys and defaults.
$expected = @'
steamSocketsRoomPolicy = new SteamSocketsRoomPolicy(Config)
cfgListenPort = "Network", "ListenPort", 7777
cfgRemotePort = "Network", "RemotePort", 7777
cfgSendRateHz = "Network", "SendRateHz", 60f
cfgShadowPlayerGuns = "Network", "ShadowPlayerGuns", true
cfgRemotePlayerArrivalExtrapolation = "Network", "RemotePlayerArrivalExtrapolation", false
cfgRemotePlayout = "Network", "RemotePlayerPlayout", true
cfgLogInterval = "Debug", "LogInterval", 5f
cfgToggleKey = "UI", "PanelKey", KeyCode.F9
cfgShareKey = "UI", "ShareKey", KeyCode.F
cfgPickupCycleKey = "UI", "PickupCycleKey", KeyCode.V
cfgInviteKey = "UI", "InviteKey", KeyCode.F10
cfgDropInfoEnabled = "UI", "DropInfoEnabled", true
cfgHighlightSelf = "UI", "HighlightSelf", false
cfgHighlightTeammates = "UI", "HighlightTeammates", true
cfgDropInfoToggleKey = "UI", "DropInfoToggleKey", KeyCode.F8
cfgSignalWheelKey = "UI", "SignalWheelKey", KeyCode.T
cfgPingKey = "UI", "PingKey", KeyCode.H
cfgTeamHudDock = "UI", "TeamHudDock", "TopLeft"
cfgTeamHudOffsetX = "UI", "TeamHudOffsetX", 0f
cfgTeamHudOffsetY = "UI", "TeamHudOffsetY", 0f
BindEncounterGuardConfig()
BindPitSweepConfig()
cfgDebugFakeJoin = "Debug", "SteamBoardFakeJoin", false
cfgDebugForceTurbo = "Debug", "ForceTurbo", false
BindLayoutBarrierConfig()
runtimeConfig.DebugMode = "Debug", "Enabled", false
runtimeConfig.ProfileFrameSeries = "Debug", "ProfileFrameSeries", false
FrameSeriesEnabled = runtimeConfig.ProfileFrameSeries.Value
runtimeConfig.GodMode = "Debug", "GodMode", true
runtimeConfig.HostDifficultyV1 = "Gameplay", "HostDifficultyV1", ""
runtimeConfig.ShrineAuthority = "Gameplay", "ShrineAuthorityV2", true
ShrineAuthorityEnabled = runtimeConfig.ShrineAuthority.Value
runtimeConfig.HeartStorageAuthority = "Gameplay", "HeartStorageAuthorityV2", true
HeartStorageAuthorityEnabled = runtimeConfig.HeartStorageAuthority.Value
runtimeConfig.DoorLockSync = "Gameplay", "DoorLockSync", true
doorLockSyncEnabled = runtimeConfig.DoorLockSync.Value
runtimeConfig.ChestCarryAuthority = "Gameplay", "ChestCarryAuthority", true
chestCarryAuthorityEnabled = runtimeConfig.ChestCarryAuthority.Value
'@ -split '\r?\n'
$bind = $plugin.Members | Where-Object { $_.Identifier.ValueText -ceq 'BindStartupConfig' }
$actual = foreach ($step in $bind.Body.Statements) {
    $expr = $step.Expression
    if ([string]$expr.Right.Expression -ceq 'Config.Bind') {
        $arguments = $expr.Right.ArgumentList.Arguments
        "$($expr.Left) = $($arguments[0]), $($arguments[1]), $($arguments[2])"
    } else { $expr.ToString() }
}
if ($actual.Count -ne $expected.Count) { throw "Unexpected startup length: $($actual.Count)" }
for ($i = 0; $i -lt $expected.Count; $i++) {
    if ($actual[$i] -cne $expected[$i]) { throw "Startup[$i]: expected $($expected[$i]); got $($actual[$i])" }
}
$awake = ($plugin.Members | Where-Object { $_.Identifier.ValueText -ceq 'Awake' }).Body
$steps = @($awake.Statements | ForEach-Object { $_.ToString() })
$start = $steps.IndexOf('BindStartupConfig();')
if ($start -lt 0 -or $steps[$start+1] -cne 'InitRoomVisibilityDiagnostics();' -or
    $steps[$start+2] -cne 'ParseArgs();') { throw 'Command-line overrides must follow startup config' }

# Compile the actual bindings, accessors and three relevant argument branches in
# memory. No Unity, config files, game assemblies or real command-line processing.
$decls = ($fields | Where-Object {
    $_.Declaration.Type.ToString().StartsWith('ConfigEntry<') -or
    $_.Declaration.Variables[0].Identifier.ValueText -cin 'runtimeConfig','debugModeOverride','godModeTimer'
}) -join [Environment]::NewLine
$members = ($plugin.Members | Where-Object {
    $_.Identifier.ValueText -cin 'BindStartupConfig','LoadLocalHostDifficultyPreference','SaveLocalHostDifficultyPreference',
        'DebugModeEnabled','DebugGodModeSelected','SetDebugGodMode'
}) -join [Environment]::NewLine
$parse = $plugin.Members | Where-Object { $_.Identifier.ValueText -ceq 'ParseArgs' }
$cli = @($parse.Body.DescendantNodes() | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and
    $_.Condition.ToString() -cmatch '"-etgm-(godmode|frame-series|debug)"'
} | ForEach-Object { $_.WithElse($null).ToString() })
if ($cli.Count -ne 3) { throw 'Missing command-line override branch' }

Add-Type -CompilerOptions '/langversion:5' -TypeDefinition @"
using System;
using System.Collections.Generic;
$($unit.ToFullString())
namespace BepInEx.Configuration
{
    class ConfigEntry<T>
    {
        internal T Stored;
        internal string Key;
        internal List<string> Trace;
        public T Value
        {
            get { Trace.Add("get:" + Key); return Stored; }
            set { Trace.Add("set:" + Key); Stored = value; }
        }
    }
}
namespace EtgMultiplayer
{
    enum KeyCode { F9, F, V, F10, F8, T, H }
    class ConfigDescription { public ConfigDescription(string text, object limits) {} }
    class AcceptableValueList<T> { public AcceptableValueList(params T[] list) {} }
    class AcceptableValueRange<T> { public AcceptableValueRange(T min, T max) {} }
    class SteamSocketsRoomPolicy { public SteamSocketsRoomPolicy(object config) {} }
    class ConfigFile
    {
        internal readonly List<string> Trace = new List<string>();
        internal readonly Dictionary<string,object> Entries = new Dictionary<string,object>();
        internal bool Invert;
        internal ConfigEntry<T> Bind<T>(string section, string key, T initial, object description)
        {
            if (Invert && typeof(T) == typeof(bool)) initial = (T)(object)!(bool)(object)initial;
            var entry = new ConfigEntry<T> { Stored = initial, Key = key, Trace = Trace };
            Entries.Add(key, entry);
            return entry;
        }
    }
    class RunDifficultyRules
    {
        internal string Text;
        internal static bool TryParseConfigString(string value, out RunDifficultyRules rules)
        {
            rules = new RunDifficultyRules { Text = value };
            return value != "";
        }
        internal static RunDifficultyRules CreateNormal() { return new RunDifficultyRules { Text = "normal" }; }
        internal RunDifficultyRules NormalizedForLobby() { return new RunDifficultyRules { Text = "normalized:" + Text }; }
        internal string ToConfigString() { return Text; }
    }
    public class EtgMultiplayerPlugin
    {
        $decls
        $members
        readonly ConfigFile Config = new ConfigFile();
        SteamSocketsRoomPolicy steamSocketsRoomPolicy;
        ConfigEntry<int> cfgListenPort, cfgRemotePort;
        ConfigEntry<float> cfgSendRateHz, cfgLogInterval;
        ConfigEntry<bool> cfgShadowPlayerGuns;
        bool FrameSeriesEnabled, ShrineAuthorityEnabled, HeartStorageAuthorityEnabled;
        bool doorLockSyncEnabled, chestCarryAuthorityEnabled;
        bool? godModeOverride;
        void BindEncounterGuardConfig() {}
        void BindPitSweepConfig() {}
        void BindLayoutBarrierConfig() {}
        void TickGodMode(float dt)
        {
            Check(dt == 0 && godModeTimer == 0, "immediate GodMode tick");
            Config.Trace.Add("tick");
        }
        void ApplyArgs(params string[] args)
        {
            for (int i = 0; i < args.Length; i++)
            {
                string a = args[i];
                $($cli -join ' else ')
            }
        }
        static void Check(bool ok, string label)
        {
            if (!ok) throw new InvalidOperationException(label);
        }
        void Expect(string expected)
        {
            string actual = string.Join(" ", Config.Trace);
            Check(actual == expected, "Expected " + expected + "; got " + actual);
            Config.Trace.Clear();
        }
        public void Run(bool invert)
        {
            Config.Invert = invert;
            BindStartupConfig();
            Check(Config.Entries.Count == 30 && steamSocketsRoomPolicy != null, "startup bindings");
            Check(FrameSeriesEnabled == invert && ShrineAuthorityEnabled != invert &&
                HeartStorageAuthorityEnabled != invert && doorLockSyncEnabled != invert &&
                chestCarryAuthorityEnabled != invert, "immediate switches");
            Expect("get:ProfileFrameSeries get:ShrineAuthorityV2 get:HeartStorageAuthorityV2 get:DoorLockSync get:ChestCarryAuthority");
            Check(DebugModeEnabled == invert && DebugGodModeSelected != invert, "config fallback");
            Expect("get:Enabled get:GodMode");

            var debug = (ConfigEntry<bool>)Config.Entries["Enabled"];
            var god = (ConfigEntry<bool>)Config.Entries["GodMode"];
            debug.Stored = true;
            god.Stored = false;
            Check(DebugModeEnabled && !DebugGodModeSelected, "live config changes");
            Expect("get:Enabled get:GodMode");
            ApplyArgs("-etgm-debug", "false", "-etgm-godmode", "true", "-etgm-frame-series", "false");
            SetDebugGodMode(false);
            Check(!DebugModeEnabled && DebugGodModeSelected && !FrameSeriesEnabled, "CLI precedence and disabled UI");
            Expect("");
            debug.Stored = false;
            god.Stored = true;
            ApplyArgs("-etgm-debug", "-etgm-frame-series");
            godModeTimer = 1f;
            SetDebugGodMode(false);
            Check(DebugModeEnabled && FrameSeriesEnabled && !DebugGodModeSelected && !god.Stored, "UI updates live entry and override");
            Expect("set:GodMode tick");

            Check(LoadLocalHostDifficultyPreference().Text == "normal", "empty preference fallback");
            SaveLocalHostDifficultyPreference(new RunDifficultyRules { Text = "custom" });
            Check(((ConfigEntry<string>)Config.Entries["HostDifficultyV1"]).Stored == "custom" &&
                LoadLocalHostDifficultyPreference().Text == "normalized:custom", "normalize on read without rewriting the stored preference");
            Expect("get:HostDifficultyV1 set:HostDifficultyV1 get:HostDifficultyV1");
        }
    }
}
"@
[EtgMultiplayer.EtgMultiplayerPlugin]::new().Run($false)
[EtgMultiplayer.EtgMultiplayerPlugin]::new().Run($true)
'G2 PASS Roslyn C#5 in-memory: config-owner=1 entries=8 binds=30 switches=5 overrides=3 writes=2 cases=defaults/inverted'
