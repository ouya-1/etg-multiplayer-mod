#requires -Version 7.0
param(
    [string]$SourceRoot = (Split-Path -Parent $PSScriptRoot),
    [string]$BaselineRef = 'e1dee0ab',
    [switch]$CandidateOnly
)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

$root = (Resolve-Path -LiteralPath $SourceRoot).Path
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not [IO.File]::Exists($compiler)) { throw "C# 5 compiler unavailable: $compiler" }

$fixture = Join-Path $PSScriptRoot 'CompatCustomGoopTests.cs'
$utf8 = [Text.UTF8Encoding]::new($false)
$out = Join-Path ([IO.Path]::GetTempPath()) ('etgm-compat-custom-goop-' + [Guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($out)

function Get-Member([string]$Source, [string]$Signature) {
    $start = $Source.IndexOf($Signature, [StringComparison]::Ordinal)
    if ($start -lt 0 -or $Source.IndexOf($Signature, $start + $Signature.Length,
        [StringComparison]::Ordinal) -ge 0) {
        throw "Missing/ambiguous member: $Signature"
    }
    $tokens = [regex]::Matches($Source.Substring($start),
        '(?s)//[^\r\n]*|/\*.*?\*/|@"(?:""|[^"])*"|"(?:\\.|[^"\\])*"|''(?:\\.|[^''\\])*''|[{}]')
    $depth = 0
    $opened = $false
    foreach ($token in $tokens) {
        if ($token.Value -eq '{') { $depth++; $opened = $true }
        elseif ($token.Value -eq '}') {
            $depth--
            if ($opened -and $depth -eq 0) { return $Source.Substring($start, $token.Index + 1) }
        }
    }
    throw "Unclosed member: $Signature"
}

function Get-OptionalMember([string]$Source, [string]$Signature) {
    if ($Source.IndexOf($Signature, [StringComparison]::Ordinal) -lt 0) { return $null }
    return Get-Member $Source $Signature
}

function Invoke-Mode([string]$Mode) {
    $isBaseline = ($Mode -eq 'baseline')
    $goopSrc = if ($isBaseline) {
        (& git -C $root show "$BaselineRef`:src/EtgMultiplayerGoop.cs") -join "`n"
    } else {
        [IO.File]::ReadAllText((Join-Path $root 'src\EtgMultiplayerGoop.cs'))
    }
    if ($isBaseline -and $LASTEXITCODE -ne 0) { throw "git show failed for EtgMultiplayerGoop.cs at $BaselineRef" }

    $baselineSrc = if ($isBaseline) {
        (& git -C $root show "$BaselineRef`:src/EtgMultiplayerGoopBaseline.cs") -join "`n"
    } else {
        [IO.File]::ReadAllText((Join-Path $root 'src\EtgMultiplayerGoopBaseline.cs'))
    }
    if ($isBaseline -and $LASTEXITCODE -ne 0) { throw "git show failed for EtgMultiplayerGoopBaseline.cs at $BaselineRef" }

    $wireSrc = if ($isBaseline) {
        (& git -C $root show "$BaselineRef`:src/EtgMultiplayerGoopWire.cs") -join "`n"
    } else {
        [IO.File]::ReadAllText((Join-Path $root 'src\EtgMultiplayerGoopWire.cs'))
    }
    if ($isBaseline -and $LASTEXITCODE -ne 0) { throw "git show failed for EtgMultiplayerGoopWire.cs at $BaselineRef" }

    $commonNames = @('EtgMultiplayerProtocol.cs', 'EtgMultiplayerRecoveryReadiness.cs', 'EtgMultiplayerReliableStream.cs')
    $commonPaths = [Collections.Generic.List[string]]::new()
    foreach ($cname in $commonNames) {
        $csrc = if ($isBaseline) {
            (& git -C $root show "$BaselineRef`:src/$cname") -join "`n"
        } else {
            [IO.File]::ReadAllText((Join-Path $root "src\$cname"))
        }
        if ($isBaseline -and $LASTEXITCODE -ne 0) { throw "git show failed for $cname at $BaselineRef" }
        $cpath = Join-Path $out "$Mode.$cname"
        [IO.File]::WriteAllText($cpath, $csrc, $utf8)
        $commonPaths.Add($cpath)
    }

    $members = [Collections.Generic.List[string]]::new()
    $goopSigs = @(
        'private struct GoopDefinitionKey : IEquatable<GoopDefinitionKey>',
        'private static GoopDefinition ResolveGoopDefinition(string key, ulong contentHash = 0)',
        'private static ulong GoopDefinitionFingerprint(GoopDefinition definition)',
        'private static uint MixGoopString(uint hash, string value)',
        'private struct GoopFloatBits',
        'private struct GoopFingerprintMixer',
        'private static bool MixGoopDefinition(ref uint result, GoopDefinition definition)',
        'private static bool MixGoopEffect(ref uint result, GameActorEffect effect)',
        'private static uint MixBits(uint hash, uint value)',
        'private ushort GoopDefinitionIndexFor(GoopDefinition definition)',
        'private GoopDefinition GoopDefinitionByIndex(ushort index)',
        'private byte[] BuildGoopDefinitionTable()',
        'private void HandleGoopDefinitions(byte[] packet)',
        'private static bool GoopEffectAllowed(EtgMultiplayerPlugin plugin, GameActor actor)',
        'public static bool GoopPlayerStepAllowed()'
    )
    if (-not $isBaseline) {
        $goopSigs += @(
            'private static bool RefreshGoopDefinitionCatalog()',
            'private static void IndexGoopCatalogEntry(',
            'private static GoopDefinitionKey VerifyGoopDefinitionForFrame(',
            'private void TickGoopDefinitionCatalog()'
        )
        $ratMazeSrc = [IO.File]::ReadAllText((Join-Path $root 'src\EtgMultiplayerRatMaze.cs'))
        $members.Add((Get-Member $ratMazeSrc 'private sealed class ReferenceComparer<T>'))
    }
    foreach ($sig in $goopSigs) {
        $member = Get-Member $goopSrc $sig
        if ($sig -eq 'private struct GoopFloatBits') {
            $member = "[System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Explicit)]`n" + $member
        }
        $members.Add($member)
    }
    $activeCustom = Get-OptionalMember $goopSrc 'private CompatCustomGoopRegistry ActiveCustomGoops()'
    if ($null -ne $activeCustom) { $members.Add($activeCustom) }

    $baselineSigs = @(
        'private ulong GoopDefinitionTableFingerprint()',
        'private bool GoopWireCellToNative(GoopCellRecord wire, out GoopNativeCell record)',
        'private GoopDefinition GoopDefinitionByIndexForClaim(ushort index)'
    )
    foreach ($sig in $baselineSigs) {
        $members.Add((Get-Member $baselineSrc $sig))
    }

    $fields = @(
        'private static readonly Dictionary<GoopDefinitionKey, GoopDefinition> GoopDefinitionCache = new Dictionary<GoopDefinitionKey, GoopDefinition>();',
        'private readonly List<GoopDefinition> goopDefinitions = new List<GoopDefinition>();',
        'private readonly List<GoopDefinitionKey> goopRegisteredDefinitionKeys = new List<GoopDefinitionKey>();',
        'private readonly List<GoopDefinitionKey> goopReceivedDefinitionKeys = new List<GoopDefinitionKey>();',
        'private readonly Dictionary<GoopDefinitionKey, ushort> goopDefinitionIndex = new Dictionary<GoopDefinitionKey, ushort>();',
        'private readonly Dictionary<string, GoopDefinition> goopDefinitionByName = new Dictionary<string, GoopDefinition>();',
        'private bool goopDefinitionsDirty;',
        'private long goopDefinitionTablesSent, goopDefinitionTablesReceived;'
    )
    if (-not $isBaseline) {
        $fields += @(
            'private CompatCustomGoopRegistry goopCustomRegistry;',
            'private static readonly Dictionary<string, List<GoopDefinition>> GoopNamedDefinitionCache = new Dictionary<string, List<GoopDefinition>>(StringComparer.Ordinal);',
            'private static bool goopDefinitionCatalogLoaded, goopDefinitionCatalogRefreshPending;',
            'private static int goopDefinitionCatalogScene;',
            'private static float goopDefinitionCatalogRetryAt;',
            '[ThreadStatic] private static List<GoopDefinition> goopDefinitionPath;',
            'private static readonly Dictionary<GoopDefinition, GoopDefinitionKey> GoopVerifiedDefinitions = new Dictionary<GoopDefinition, GoopDefinitionKey>(new ReferenceComparer<GoopDefinition>());',
            'private static int goopDefinitionVerifiedFrame;'
        )
    }

    $slice = "using System;`nusing System.Collections.Generic;`nusing System.Runtime.CompilerServices;`nusing System.Text;`nusing UnityEngine;`n" +
        "namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {`n" +
        ($fields -join "`n") + "`n" + ($members -join "`n") + "`n} }"

    $slicePath = Join-Path $out "$Mode.slice.cs"
    $wirePath = Join-Path $out "$Mode.wire.cs"
    $exePath = Join-Path $out "$Mode.exe"
    [IO.File]::WriteAllText($slicePath, $slice, $utf8)
    [IO.File]::WriteAllText($wirePath, $wireSrc, $utf8)

    $args = [Collections.Generic.List[string]]::new()
    foreach ($a in @('/nologo', '/noconfig', '/utf8output', '/codepage:65001', '/langversion:5',
        '/target:exe', '/r:System.dll', '/r:System.Core.dll', "/out:$exePath")) {
        $args.Add($a)
    }
    if ($isBaseline) {
        $args.Add('/define:BASELINE_CONTROL')
    } else {
        $args.Add((Join-Path $root 'src\EtgMultiplayerCompatCustomGoop.cs'))
    }
    $args.Add($fixture)
    $args.Add($slicePath)
    $args.Add($wirePath)
    foreach ($cpath in $commonPaths) { $args.Add($cpath) }

    $compileOut = & $compiler @args 2>&1
    if ($LASTEXITCODE -ne 0) {
        throw "Compile failed ($Mode, exit=$LASTEXITCODE):`n$($compileOut -join "`n")"
    }
    $runOut = & $exePath 2>&1
    $exit = $LASTEXITCODE
    $text = ($runOut -join "`n")
    $m = [regex]::Match($text, 'SUMMARY checks=(\d+) failures=(\d+)')
    if (-not $m.Success) { throw "Missing SUMMARY line ($Mode):`n$text" }
    return [pscustomobject]@{
        mode = $Mode
        exitCode = $exit
        checks = [int]$m.Groups[1].Value
        failures = [int]$m.Groups[2].Value
        output = $text
    }
}

try {
    $cand = Invoke-Mode 'candidate'
    Write-Output "=== CANDIDATE (checks=$($cand.checks) failures=$($cand.failures) exit=$($cand.exitCode)) ==="
    Write-Output $cand.output

    if (-not $CandidateOnly) {
        $base = Invoke-Mode 'baseline'
        Write-Output "=== BASELINE $BaselineRef (checks=$($base.checks) failures=$($base.failures) exit=$($base.exitCode)) ==="
        Write-Output $base.output
        if ($base.exitCode -eq 0 -or $base.failures -eq 0) {
            throw "Baseline $BaselineRef unexpectedly passed all checks (expected failures on PR19 cases)!"
        }
    }

    if ($cand.exitCode -ne 0 -or $cand.failures -ne 0) {
        exit 1
    }
    exit 0
} finally {
    if (Test-Path -LiteralPath $out) {
        Remove-Item -LiteralPath $out -Recurse -Force -ErrorAction SilentlyContinue
    }
}
