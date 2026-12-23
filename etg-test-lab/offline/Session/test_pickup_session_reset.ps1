param([string]$SourceDirectory, [string]$OutputDirectory)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required.' }
$project = (Join-Path $PSScriptRoot '../../..')
if (-not $SourceDirectory) { $SourceDirectory = Join-Path $project 'src' }
$out = if ($OutputDirectory) { [IO.Path]::GetFullPath($OutputDirectory) } else {
    Join-Path $env:TEMP ('etgm-pickup-reset-' + [guid]::NewGuid().ToString('N'))
}
$null = New-Item -ItemType Directory -Path $out
$text = [IO.File]::ReadAllText((Join-Path $SourceDirectory 'Gameplay/ItemsAndOther/Loot/EtgMultiplayerPickups.cs'))
# Reuse the real owners after the pickup split. Project only the nested generation clock,
# the input latch and opaque chime claim; compile the two standalone cores unchanged.
Add-Type -AssemblyName Microsoft.CodeAnalysis.CSharp
$csOptions = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion([Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
function Read-PickupSource([string]$leaf) {
    $found = @(Get-ChildItem -LiteralPath $SourceDirectory -Recurse -File -Filter $leaf)
    if ($found.Count -ne 1 -or ($found[0].Attributes -band [IO.FileAttributes]::ReparsePoint)) { throw "Expected one plain pickup input: $leaf" }
    return $found[0].FullName
}
function Get-PickupMember([string]$code, [string]$name) {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($code, $csOptions).GetRoot()
    $matches = @($tree.DescendantNodes() | Where-Object {
        ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MemberDeclarationSyntax]) -and
        ($_.Identifier.ValueText -ceq $name -or ($_.Declaration.Variables.Identifier.ValueText -ccontains $name))
    })
    if ($matches.Count -ne 1) { throw "Missing/ambiguous pickup member $name ($($matches.Count))" }
    $matches[0].ToString()
}
$clockCode = [IO.File]::ReadAllText((Read-PickupSource 'EtgMultiplayerPickupAcquisition.cs'))
$latchCode = [IO.File]::ReadAllText((Read-PickupSource 'EtgMultiplayerCurrencyClaims.cs'))
$coinCode = [IO.File]::ReadAllText((Read-PickupSource 'EtgMultiplayerCoinAttract.cs'))
# Currency inventory is outside this fixture. Supply its real coordinator with just its
# owned input latch, and use the unmodified production getter to reach that latch.
$inlineFields = @(
    Get-PickupMember $clockCode PickupAcquisitionGenerationCore
    Get-PickupMember $clockCode pickupAcquisitionClock
    'private readonly CurrencyClaimCoordinator CurrencyClaims = new CurrencyClaimCoordinator();'
    Get-PickupMember $coinCode pickupShareInputLatch
    foreach ($name in 'SharedKeyChimeClaim','pickupOutcomeCapacityGate','pickupGrantAndIdentity','nextPickupNetId','nextDropId') {
        Get-PickupMember $text $name
    }
)
$grantCore = Read-PickupSource 'EtgMultiplayerPickupGrantAndIdentityCore.cs'
$capacityCore = Read-PickupSource 'EtgMultiplayerPickupOutcomeCapacityGateCore.cs'
$source = 'using System; using System.Collections.Generic; using UnityEngine; using PlayerController = System.Object; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {'
$source += ($inlineFields -join [Environment]::NewLine)
$source += [regex]::Match($text, '(?m)^        private readonly List<NetPickup> scratchPickupSnapshot = [^;]+;').Value
foreach ($name in @('QueuePickupOutcome', 'ClearFloorPickupAcquisitions', 'ClearDeferredPickupOutcomes', 'ClearPickupState', 'ResetPickupSession')) {
    $matches = [regex]::Matches($text, '(?ms)^        private void ' + $name + '\([^)]*\)\r?\n        \{.*?^        \}')
    if ($matches.Count -ne 1) { throw "Method extraction mismatch: $name" }
    $source += $matches[0].Value
}
foreach ($name in @('PickupOutcomeCapacity', 'PickupOutcomeRecoveryInterval', 'DropReceiptWindowSize')) {
    $matches = [regex]::Matches($text, '(?m)^        private const \w+ ' + $name + ' = [^;]+;')
    if ($matches.Count -ne 1) { throw "Field extraction mismatch: $name" }
    $source += $matches[0].Value
}
$window = [regex]::Match($text, '(?ms)^        private sealed class DropReceiptWindow\r?\n        \{.*?^        \}')
if (!$window.Success) { throw 'Missing drop receipt window' }
$source += $window.Value
$source += '}} namespace EtgMultiplayer { internal sealed class CurrencyClaimCoordinator {' + (Get-PickupMember $latchCode InputLatch) + (Get-PickupMember $latchCode PickupShareInputLatchCore) + '}}'
$generated = Join-Path $out 'PickupSessionResetProduct.cs'
[IO.File]::WriteAllText($generated, $source)
# The original fixture remains unchanged on disk. Map its native pointers to the same
# opaque fixtures and seed the real identity/capacity owners through production APIs.
$fixtureSource = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'PickupSessionResetTests.cs'))
function Bind-Fixture([string]$old, [string]$new) {
    if ([regex]::Matches($script:fixtureSource, [regex]::Escape($old)).Count -ne 1) { throw "Missing/ambiguous pickup fixture seam: $old" }
    $script:fixtureSource = $script:fixtureSource.Replace($old,$new)
}
Bind-Fixture 'private int pickupSpawnCursor = 5, nextPickupNetId = 42, nextDropId = 8;' 'private int pickupSpawnCursor = 5;'
Bind-Fixture 'private sealed class Escrow { public object pickup; }' 'private sealed class Escrow { public object pickup, debris; }'
Bind-Fixture 'public PickupObject localPickup; public float retryAt;' 'public PickupObject localPickup; public float retryAt; public SharedKeyChimeClaim chimeClaim;'
Bind-Fixture 'private void DestroyGroundPickup(object pickup, string reason) { if (pickup != null) destroyed++; }' 'private object destroyedEscrowDebris; private void DestroyGroundPickup(object pickup, string reason, object debris = null) { if (pickup != null) destroyed++; if (debris != null) destroyedEscrowDebris = debris; }'
Bind-Fixture 'PickupOutcome old = new PickupOutcome();' 'plugin.pickupGrantAndIdentity.ObserveTradePickup(41); plugin.pickupGrantAndIdentity.RestoreDropId(8); plugin.pickupOutcomeCapacityGate.RememberFailedReclaim(); plugin.pickupShareInputLatch.ConsumePress(); uint floorGeneration = plugin.pickupAcquisitionClock.Capture(); PickupOutcome old = new PickupOutcome();'
Bind-Fixture 'plugin.pendingDrops[1] = new PendingDrop { escrow = new Escrow { pickup = new object() } };' 'Check(!plugin.pickupAcquisitionClock.Matches(floorGeneration) && !plugin.pickupShareInputLatch.IsConsumed, "floor invalidates acquisition receipts and releases the pickup press"); object escrowDebris = new object(); plugin.pendingDrops[1] = new PendingDrop { escrow = new Escrow { pickup = new object(), debris = escrowDebris } };'
Bind-Fixture 'plugin.pendingDrops.Count == 0 && plugin.destroyed == 2' 'plugin.pendingDrops.Count == 0 && plugin.destroyed == 2 && object.ReferenceEquals(plugin.destroyedEscrowDebris, escrowDebris) && !plugin.pickupOutcomeCapacityGate.IsBlocked'
$fixture = Join-Path $out 'PickupSessionResetFixture.cs'
[IO.File]::WriteAllText($fixture, $fixtureSource, [Text.UTF8Encoding]::new($false))
$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$exe = Join-Path $out 'PickupSessionResetTests.exe'
& $compiler -nologo -noconfig -utf8output -langversion:5 -r:System.dll -r:System.Core.dll "-out:$exe" $generated $fixture $grantCore $capacityCore 2>&1 |
    Tee-Object -FilePath (Join-Path $out 'compile.log')
$compileExit = $LASTEXITCODE
$runExit = $null
if ($compileExit -eq 0) {
    & $exe 2>&1 | Tee-Object -FilePath (Join-Path $out 'run.log')
    $runExit = $LASTEXITCODE
}
[ordered]@{ passed = $compileExit -eq 0 -and $runExit -eq 0; compileExit = $compileExit; runExit = $runExit;
    sourceDirectory = $SourceDirectory; nativeUnityExecution = $false;
    scope = 'Extracted product ClearPickupState and ResetPickupSession; other world cleanup boundaries are stubs.' } |
    ConvertTo-Json | Set-Content -LiteralPath (Join-Path $out 'result.json') -Encoding utf8
if ($compileExit -ne 0 -or $runExit -ne 0) { throw "Pickup reset regression failed: $out" }
