$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 is required.' }

$project = Split-Path $PSScriptRoot -Parent
$bossRushSrc = Join-Path $project 'src\EtgMultiplayerFoyerBossRush.cs'
$protoSrc = Join-Path $project 'src\EtgMultiplayerProtocol.cs'
$modSrc = Join-Path $project 'src\EtgMultiplayerMod.cs'
$policySrc = Join-Path $project 'src\EtgMultiplayerTransportPolicy.cs'
$sessionSrc = Join-Path $project 'src\EtgMultiplayerSession.cs'
$lobbySrc = Join-Path $project 'src\EtgMultiplayerFoyerLobby.cs'
$highWorldSrc = Join-Path $project 'src\EtgMultiplayerHighWorldRange.cs'
$testSrc = Join-Path $PSScriptRoot 'FoyerShortcutSyncTests.cs'

$brText = Get-Content -Raw -LiteralPath $bossRushSrc
$protoText = Get-Content -Raw -LiteralPath $protoSrc
$modText = Get-Content -Raw -LiteralPath $modSrc
$policyText = Get-Content -Raw -LiteralPath $policySrc
$sessionText = Get-Content -Raw -LiteralPath $sessionSrc
$lobbyText = Get-Content -Raw -LiteralPath $lobbySrc
$highWorldText = Get-Content -Raw -LiteralPath $highWorldSrc

$contracts = @(
    @{ Name = 'compat-390-wire-255'; Ok = ($protoText -match 'CompatibilityRevision\s*=\s*390\b' -and $modText -match 'PluginVersion\s*=\s*"0\.390\.0"') },
    @{ Name = 'opcode-0xC5-control-scoped'; Ok = ($protoText -match '0xC5,\s*//\s*MsgFoyerShortcutSync') },
    @{ Name = 'opcode-0xC5-transport-policy'; Ok = ($policyText -match 'Row\(0xC5,\s*ChannelId\.Control,\s*DeliveryKind\.ReliableNoNagle') },
    @{ Name = 'opcode-0xC5-session-dispatch'; Ok = ($sessionText -match 'HandleFoyerShortcutSyncClient' -and $sessionText -match 'HandleFoyerShortcutSyncHost') },
    @{ Name = 'foyer-ready-initial-sync'; Ok = ($lobbyText -match 'SendFoyerShortcutStateToPeer\(peer\)') },
    @{ Name = 'elevator-hooks-installed'; Ok = (
        $brText -match 'FoyerShortcutStartPrefix' -and
        $brText -match 'FoyerShortcutRotateLeftPrefix' -and
        $brText -match 'FoyerShortcutRotateRightPrefix' -and
        $brText -match 'FoyerShortcutRotateCoroutinePrefix' -and
        $brText -match 'FoyerShortcutRotateMoveNextTranspiler' -and
        $brText -match 'FoyerShortcutPaymentValidPostfix'
    ) },
    @{ Name = 'iscomplete-foyer-shortcut-helper'; Ok = ($brText -match 'internal static bool IsCompleteFoyerShortcutPacket\(byte\[\] data,\s*int offset,\s*int length\)') },
    @{ Name = 'iscomplete-mod-wired'; Ok = ($modText -match 'case MsgFoyerShortcutSync:\s*return IsCompleteFoyerShortcutPacket\(data,\s*0,\s*data\.Length\);') },
    @{ Name = 'iscomplete-highworldrange-wired'; Ok = ($highWorldText -match 'case MsgFoyerShortcutSync:\s*valid\s*=\s*IsCompleteFoyerShortcutPacket\(data,\s*offset,\s*length\);') }
)
foreach ($c in $contracts) {
    if (-not $c.Ok) { throw "Contract check failed: $($c.Name)" }
    Write-Output "PASS contract:$($c.Name)"
}

function Extract-Block([string]$text, [string]$pattern) {
    $m = [regex]::Match($text, $pattern)
    if (-not $m.Success) { throw "Pattern not found: $pattern" }
    $start = $m.Index
    $brace = $text.IndexOf('{', $start)
    if ($brace -lt 0) { throw "No opening brace for: $pattern" }
    $depth = 0
    for ($i = $brace; $i -lt $text.Length; $i++) {
        $ch = $text[$i]
        if ($ch -eq '{') { $depth++ }
        elseif ($ch -eq '}') {
            $depth--
            if ($depth -eq 0) { return $text.Substring($start, $i - $start + 1) }
        }
    }
    throw "Unbalanced braces for: $pattern"
}

$projected = New-Object System.Text.StringBuilder
[void]$projected.AppendLine('using System;')
[void]$projected.AppendLine('using System.Collections;')
[void]$projected.AppendLine('using System.Collections.Generic;')
[void]$projected.AppendLine('using System.Reflection;')
[void]$projected.AppendLine('using System.Text;')
[void]$projected.AppendLine('using HarmonyLib;')
[void]$projected.AppendLine('using UnityEngine;')
[void]$projected.AppendLine('namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {')
[void]$projected.AppendLine('        private const byte FoyerShortcutKindRequest = 1;')
[void]$projected.AppendLine('        private const byte FoyerShortcutKindState = 2;')
[void]$projected.AppendLine('        private const byte FoyerShortcutFlagAnimate = 1 << 0;')
[void]$projected.AppendLine('        private const byte FoyerShortcutFlagDirRight = 1 << 1;')
[void]$projected.AppendLine('        private const byte FoyerShortcutFlagBossRushPaid = 1 << 2;')
[void]$projected.AppendLine('        private const byte FoyerShortcutFlagHasTarget = 1 << 3;')
[void]$projected.AppendLine('        private const int FoyerShortcutMaxTargetBytes = 64;')
[void]$projected.AppendLine('        private const int PacketSize = 24;')
[void]$projected.AppendLine('        private static readonly FieldInfo RushShortcuts = AccessTools.Field(typeof(ShortcutElevatorController), "availableShortcuts");')
[void]$projected.AppendLine('        private static readonly FieldInfo RushSelection = AccessTools.Field(typeof(ShortcutElevatorController), "m_selectedShortcutIndex");')
[void]$projected.AppendLine('        private static readonly FieldInfo RushPaid = AccessTools.Field(typeof(ShortcutElevatorController), "m_bossRushValid");')
[void]$projected.AppendLine('        private static readonly FieldInfo RushRotating = AccessTools.Field(typeof(ShortcutElevatorController), "m_isRotating");')
[void]$projected.AppendLine('        private static readonly FieldInfo RushDeparting = AccessTools.Field(typeof(ShortcutElevatorController), "m_isDeparting");')
[void]$projected.AppendLine('        private static readonly FieldInfo RushQueuedLeft = AccessTools.Field(typeof(ShortcutElevatorController), "m_queuedRotationLeft");')
[void]$projected.AppendLine('        private static readonly FieldInfo RushQueuedRight = AccessTools.Field(typeof(ShortcutElevatorController), "m_queuedRotationRight");')
[void]$projected.AppendLine('        private static readonly MethodInfo RushCheckPlayers = AccessTools.Method(typeof(ShortcutElevatorController), "CheckPlayerPositions");')
[void]$projected.AppendLine('        private static readonly MethodInfo RushSetSherpaText = AccessTools.Method(typeof(ShortcutElevatorController), "SetSherpaText");')
[void]$projected.AppendLine('        private static readonly MethodInfo RushRotateLeftMethod = AccessTools.Method(typeof(ShortcutElevatorController), "RotateLeft", new Type[] { typeof(PressurePlate) });')
[void]$projected.AppendLine('        private static readonly MethodInfo RushRotateRightMethod = AccessTools.Method(typeof(ShortcutElevatorController), "RotateRight", new Type[] { typeof(PressurePlate) });')
[void]$projected.AppendLine('        private ShortcutElevatorController foyerRushElevator;')
[void]$projected.AppendLine('        private ShortcutElevatorController foyerShortcutController;')
[void]$projected.AppendLine('        private bool suppressClientShortcutStartRotate;')
[void]$projected.AppendLine('        private bool lastHostShortcutDirRight = true;')
[void]$projected.AppendLine('        private ushort hostFoyerShortcutSeq;')
[void]$projected.AppendLine('        private ushort clientFoyerShortcutSeq;')
[void]$projected.AppendLine('        private bool hasPendingFoyerShortcutState;')
[void]$projected.AppendLine('        private byte pendingFoyerShortcutFlags;')
[void]$projected.AppendLine('        private int pendingFoyerShortcutDefinedIndex = -1;')
[void]$projected.AppendLine('        private string pendingFoyerShortcutTarget = "";')
[void]$projected.AppendLine('        private float nextClientShortcutRequestAt;')

foreach ($pat in @(
    '(?m)^        private static IEnumerator EmptyShortcutEnumerator\(',
    '(?m)^        public static void FoyerShortcutStartPrefix\(',
    '(?m)^        public static void FoyerShortcutStartFinalizer\(',
    '(?m)^        private static void EnsureClientShortcutPlatesBound\(',
    '(?m)^        public static bool FoyerShortcutRotateLeftPrefix\(',
    '(?m)^        public static bool FoyerShortcutRotateRightPrefix\(',
    '(?m)^        private static bool HandleFoyerShortcutPlatePress\(',
    '(?m)^        public static bool FoyerShortcutRotateCoroutinePrefix\(',
    '(?m)^        public static void WriteShortcutLastUsedTarget\(',
    '(?m)^        internal bool TryHostRotateShortcut\(',
    '(?m)^        private void SendFoyerShortcutRotateRequest\(',
    '(?m)^        internal static byte\[\] BuildFoyerShortcutRequestPacket\(',
    '(?m)^        internal static byte\[\] BuildFoyerShortcutStatePacket\(',
    '(?m)^        internal static bool TryParseFoyerShortcutStatePacket\(',
    '(?m)^        internal static bool IsCompleteFoyerShortcutPacket\(',
    '(?m)^        private ShortcutElevatorController ResolveFoyerShortcutController\(',
    '(?m)^        private byte\[\] CaptureHostFoyerShortcutStatePacket\(',
    '(?m)^        private void BroadcastFoyerShortcutStateFromHost\(',
    '(?m)^        private void HandleFoyerShortcutSyncClient\(',
    '(?m)^        private static bool TryResolveShortcutDefinition\(',
    '(?m)^        private static int EnsureClientAvailableShortcutIndex\(',
    '(?m)^        internal static void SnapAnimatorToEndFrame\(',
    '(?m)^        private void ApplyClientFoyerShortcutState\(',
    '(?m)^        private static ShortcutDefinition\? ReadFoyerRushSelection\('
)) {
    [void]$projected.AppendLine((Extract-Block $brText $pat))
}

[void]$projected.AppendLine('} }')

$out = Join-Path $project ('build\foyer-shortcut-sync-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$null = New-Item -ItemType Directory -Path $out -Force
$genFile = Join-Path $out 'Projected.cs'
Set-Content -LiteralPath $genFile -Value $projected.ToString() -Encoding utf8NoBOM
$exe = Join-Path $out 'tests.exe'

$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
& $csc /nologo /utf8output /langversion:5 "/out:$exe" $testSrc $genFile
if ($LASTEXITCODE -ne 0) { throw "FoyerShortcutSync test compilation failed ($out)" }

& $exe
if ($LASTEXITCODE -ne 0) { throw "FoyerShortcutSync tests failed with exit $LASTEXITCODE" }

$isCompleteDriver = Join-Path $out 'IsCompleteDriver.cs'
$isCompleteExe = Join-Path $out 'IsCompleteDriver.exe'
Set-Content -LiteralPath $isCompleteDriver -Encoding utf8NoBOM -Value @'
using System;
using EtgMultiplayer;

public static class FoyerShortcutIsCompleteDriver
{
    private static int failures;
    private static void Check(bool cond, string name)
    {
        if (cond) Console.WriteLine("PASS " + name);
        else { Console.WriteLine("FAIL " + name); failures++; }
    }

    public static int Main()
    {
        byte[] reqRight = EtgMultiplayerPlugin.BuildFoyerShortcutRequestPacket(2, true);
        byte[] reqLeft = EtgMultiplayerPlugin.BuildFoyerShortcutRequestPacket(1, false);
        Check(EtgMultiplayerPlugin.IsCompleteFoyerShortcutPacket(reqRight, 0, reqRight.Length), "request-right-valid");
        Check(EtgMultiplayerPlugin.IsCompleteFoyerShortcutPacket(reqLeft, 0, reqLeft.Length), "request-left-valid");

        byte[] reqBadDir0 = (byte[])reqRight.Clone(); reqBadDir0[7] = 0;
        byte[] reqBadDir3 = (byte[])reqRight.Clone(); reqBadDir3[7] = 3;
        Check(!EtgMultiplayerPlugin.IsCompleteFoyerShortcutPacket(reqBadDir0, 0, reqBadDir0.Length), "request-dir0-rejected");
        Check(!EtgMultiplayerPlugin.IsCompleteFoyerShortcutPacket(reqBadDir3, 0, reqBadDir3.Length), "request-dir3-rejected");
        Check(!EtgMultiplayerPlugin.IsCompleteFoyerShortcutPacket(reqRight, 0, 23), "request-short-rejected");
        byte[] reqLong = new byte[25]; Buffer.BlockCopy(reqRight, 0, reqLong, 0, 24);
        Check(!EtgMultiplayerPlugin.IsCompleteFoyerShortcutPacket(reqLong, 0, 25), "request-long-rejected");

        byte[] stateShort = EtgMultiplayerPlugin.BuildFoyerShortcutStatePacket(1, false, true, false, 0, "tt_castle");
        Check(stateShort.Length == 24 && EtgMultiplayerPlugin.IsCompleteFoyerShortcutPacket(stateShort, 0, stateShort.Length), "state-short-padded24-valid");
        string longTarget = "tt_custom_shortcut_target_name_exceeding_12_bytes";
        byte[] stateLong = EtgMultiplayerPlugin.BuildFoyerShortcutStatePacket(2, true, false, true, 3, longTarget);
        Check(stateLong.Length == 12 + longTarget.Length && EtgMultiplayerPlugin.IsCompleteFoyerShortcutPacket(stateLong, 0, stateLong.Length), "state-long-valid");

        Check(!EtgMultiplayerPlugin.IsCompleteFoyerShortcutPacket(stateShort, 0, 11), "state-len11-rejected");
        Check(!EtgMultiplayerPlugin.IsCompleteFoyerShortcutPacket(stateLong, 0, stateLong.Length - 1), "state-truncated-rejected");
        byte[] stateExtra = new byte[stateLong.Length + 1]; Buffer.BlockCopy(stateLong, 0, stateExtra, 0, stateLong.Length);
        Check(!EtgMultiplayerPlugin.IsCompleteFoyerShortcutPacket(stateExtra, 0, stateExtra.Length), "state-trailing-byte-rejected");
        byte[] stateOverMax = new byte[12 + 65]; Buffer.BlockCopy(stateShort, 0, stateOverMax, 0, 12); stateOverMax[11] = 65;
        Check(!EtgMultiplayerPlugin.IsCompleteFoyerShortcutPacket(stateOverMax, 0, stateOverMax.Length), "state-targetlen65-rejected");

        byte[] badKind = (byte[])reqRight.Clone(); badKind[6] = 3;
        Check(!EtgMultiplayerPlugin.IsCompleteFoyerShortcutPacket(badKind, 0, badKind.Length), "unknown-kind-rejected");

        byte[] sliced = new byte[4 + stateLong.Length + 3];
        Buffer.BlockCopy(stateLong, 0, sliced, 4, stateLong.Length);
        Check(EtgMultiplayerPlugin.IsCompleteFoyerShortcutPacket(sliced, 4, stateLong.Length), "state-sliced-offset-valid");

        return failures == 0 ? 0 : 1;
    }
}
'@
& $csc /nologo /utf8output /langversion:5 "/r:$exe" "/out:$isCompleteExe" $isCompleteDriver
if ($LASTEXITCODE -ne 0) { throw "FoyerShortcutSync IsCompleteDriver compilation failed ($out)" }
& $isCompleteExe
if ($LASTEXITCODE -ne 0) { throw "FoyerShortcutSync IsCompleteDriver failed with exit $LASTEXITCODE" }
Write-Output "SUMMARY PASS"
