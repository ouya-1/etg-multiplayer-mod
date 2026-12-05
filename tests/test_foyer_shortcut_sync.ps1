$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 is required.' }

$project = Split-Path $PSScriptRoot -Parent
$bossRushSrc = Join-Path $project 'src\EtgMultiplayerFoyerBossRush.cs'
$protoSrc = Join-Path $project 'src\EtgMultiplayerProtocol.cs'
$modSrc = Join-Path $project 'src\EtgMultiplayerMod.cs'
$policySrc = Join-Path $project 'src\EtgMultiplayerTransportPolicy.cs'
$sessionSrc = Join-Path $project 'src\EtgMultiplayerSession.cs'
$lobbySrc = Join-Path $project 'src\EtgMultiplayerFoyerLobby.cs'
$testSrc = Join-Path $PSScriptRoot 'FoyerShortcutSyncTests.cs'

$brText = Get-Content -Raw -LiteralPath $bossRushSrc
$protoText = Get-Content -Raw -LiteralPath $protoSrc
$modText = Get-Content -Raw -LiteralPath $modSrc
$policyText = Get-Content -Raw -LiteralPath $policySrc
$sessionText = Get-Content -Raw -LiteralPath $sessionSrc
$lobbyText = Get-Content -Raw -LiteralPath $lobbySrc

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
    ) }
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
Write-Output "SUMMARY PASS"
