param(
    [Parameter(Mandatory)][string]$GameDirectory,
    [string]$SourceDirectory = (Join-Path (Split-Path $PSScriptRoot -Parent) 'src'),
    [string]$SourceRevision = '',
    [string]$ParserDirectory = '',
    [string]$OutputDirectory = (Join-Path $env:TEMP ('etgm-personal-loot-acquisition-' + [guid]::NewGuid().ToString('N')))
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'POWERSHELL_7_REQUIRED' }
$source = (Resolve-Path -LiteralPath $SourceDirectory).Path
$game = (Resolve-Path -LiteralPath $GameDirectory).Path
$parser = if ($ParserDirectory) { $ParserDirectory } else { Join-Path $game 'multiplayer_mod/tools/sync_audit/bin/Debug/net8.0' }
foreach ($assembly in @('Microsoft.CodeAnalysis.dll', 'Microsoft.CodeAnalysis.CSharp.dll')) {
    Add-Type -Path (Join-Path $parser $assembly)
}
function Read-Product([string]$file) {
    if (-not $SourceRevision) { return [IO.File]::ReadAllText((Join-Path $source $file)) }
    $text = @(& git -C (Split-Path -Parent $source) show "${SourceRevision}:src/$file")
    if ($LASTEXITCODE -ne 0) { throw "SOURCE_REVISION_UNAVAILABLE $file" }
    return $text -join "`n"
}
function Member($tree, [string]$name) {
    $nodes = @($tree.GetRoot().DescendantNodes() | Where-Object {
        (($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -or
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax]) -and $_.Identifier.ValueText -ceq $name) -or
        ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and
            @($_.Declaration.Variables | Where-Object { $_.Identifier.ValueText -ceq $name }).Count -eq 1)
    })
    if ($nodes.Count -ne 1) { throw "MEMBER_NOT_UNIQUE $name" }
    return $nodes[0].ToFullString()
}
$members = [ordered]@{
    'EtgMultiplayerWorldLoot.cs' = @('PersonalLootTemplate', 'PersonalLootTemplateCapacity', 'personalLootTemplates',
        'personalRewardRolls', 'personalLootSequence', 'personalBossLootCreated', 'personalWorldLootCreated',
        'personalLootTemplateDrops', 'personalLootBackfilled', 'RollPersonalRewardState', 'RolledForAnySlot',
        'RollRewardPickupId', 'RegisterPersonalWorldLoot', 'MaterializePersonalLoot', 'BackfillPersonalLootForLateJoins',
        '?personalSlotSeenPickups', '?CollectPersonalSlotOwnedIds', '?IsPendingPersonalLoot')
    'EtgMultiplayerPickupState.cs' = @('PickupState', 'MaxPickupStateBytes', 'PickupStateMinimum', 'PassivePickedThisRun',
        'ActivePickedThisRun', 'applyingPickupState', 'EquipmentKind', 'CapturePickupState', 'CapturePickupStateCore',
        'EncodePickupState', 'DecodePickupState', 'ReconstructMergedVolley', 'ApplyPickupState',
        '?PickupStateEncodedSize', '?TryMetronomeLayout', '?TryMetronomeGun', '?EncodePickupStateCore', '?DecodePickupStateCore')
    'EtgMultiplayerPickups.cs' = @('NetPickup', 'netPickupsById', 'netPickupsByObject', 'retiredPickupObjects',
        'RegisterOwnedHostPickup', 'TrackPickup', 'CreateOwnedSharedPickup')
    'EtgMultiplayerSharing.cs' = @('publishedPickupIds', 'pickupSharesCommitted', 'ShowPublishedPickup', 'CommitPickupSharing')
    'EtgMultiplayerRainbowLoot.cs' = @('RainbowLootGroup', 'CommitRainbowChoice')
    'EtgMultiplayerPickupAcquisition.cs' = @('PickupAcquisition', 'pickupAcquisition', 'pickupAcquisitions',
        'pickupAcquisitionGeneration', 'pickupAcquisitionReady', 'PickupAcquisitionCurrent', 'PickupAcquisitionOwned',
        'TryAcquireSharedEquipment')
}
$projection = [Text.StringBuilder]::new('using System; using System.Collections.Generic; using System.IO; using System.Reflection; using System.Text; using UnityEngine; using Dungeonator; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {')
$extracted = @()
foreach ($entry in $members.GetEnumerator()) {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText((Read-Product $entry.Key))
    foreach ($name in $entry.Value) {
        $memberName = $name.TrimStart('?')
        if ($name.StartsWith('?') -and $tree.ToString() -cnotmatch "\b$memberName\b") { continue }
        [void]$projection.AppendLine((Member $tree $memberName))
        $extracted += $entry.Key + ':' + $memberName
    }
}
[void]$projection.AppendLine('}}')
$native = [Text.StringBuilder]::new('using System; using UnityEngine; using Dungeonator;')
foreach ($entry in @(@{type='PassiveItem'; method='Pickup'}, @{type='PlayerController'; method='AcquirePassiveItem'})) {
    $path = Join-Path $game ('multiplayer_mod/decompiled/' + $entry.type + '.cs')
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($path))
    [void]$native.AppendLine('public partial class ' + $entry.type + ' {')
    [void]$native.AppendLine((Member $tree $entry.method))
    [void]$native.AppendLine('}')
}
$root = [IO.Path]::GetFullPath($OutputDirectory).TrimEnd('\')
$temp = [IO.Path]::GetFullPath($env:TEMP).TrimEnd('\')
if (-not $root.StartsWith($temp + '\', [StringComparison]::OrdinalIgnoreCase)) { throw 'OUTPUT_OUTSIDE_TEMP' }
if (Test-Path -LiteralPath $root) { throw 'OUTPUT_EXISTS' }
Write-Output "OUTPUT=$root"
[void](New-Item -ItemType Directory -Path $root)
$outputOwner = (Get-Acl -LiteralPath $root).Owner
$generated = @((Join-Path $root 'product.cs'), (Join-Path $root 'native.cs'), (Join-Path $root 'PersonalLootAcquisitionTests.exe'))
$rulesPath = Join-Path $root 'PersonalLootDedupRules.cs'
if ($extracted -contains 'EtgMultiplayerWorldLoot.cs:personalSlotSeenPickups') { $generated += $rulesPath }
$result = [ordered]@{status='INCOMPLETE'; source=$source; sourceRevision=$SourceRevision; productMembers=$extracted;
    nativeMethods=@('PassiveItem.Pickup', 'PlayerController.AcquirePassiveItem'); nativeUnityExecution=$false;
    boundaries=@('Unity objects and spawn factory', 'database and empty fallback loot table', 'publication transport',
        'stats and encounter tracking', 'ground classification and available capacity', 'ordinary rooms',
        'hook installation', 'claim/removal protocol', 'other rainbow menu options', 'pedestals');
    compileExit=$null; testExit=$null; summary=$null; failedChecks=@(); error=$null; cleanup='NOT_ATTEMPTED'}
try {
    [IO.File]::WriteAllText($generated[0], $projection.ToString(), [Text.UTF8Encoding]::new($false))
    [IO.File]::WriteAllText($generated[1], $native.ToString(), [Text.UTF8Encoding]::new($false))
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    $arguments = @('/nologo', '/noconfig', '/utf8output', '/langversion:5', '/target:exe',
        "/out:$($generated[2])", '/reference:System.dll', '/reference:System.Core.dll',
        $generated[0], $generated[1], (Join-Path $PSScriptRoot 'PersonalLootAcquisitionTests.cs'),
        (Join-Path $PSScriptRoot 'PersonalLootFixtureContent.cs'), (Join-Path $PSScriptRoot 'PickupFixtureWireMap.cs'))
    if ($generated -contains $rulesPath) {
        [IO.File]::WriteAllText($rulesPath, (Read-Product 'EtgMultiplayerPersonalLootDedupRules.cs'), [Text.UTF8Encoding]::new($false))
        $arguments += $rulesPath
    }
    $output = @(& $compiler @arguments 2>&1 | ForEach-Object { "$_" })
    $result.compileExit = $LASTEXITCODE
    $output | Set-Content -LiteralPath (Join-Path $root 'compile.log') -Encoding utf8NoBOM
    if ($result.compileExit -ne 0) { $output; throw 'FIXTURE_COMPILE_FAILED' }
    $output = @(& $generated[2] 2>&1 | ForEach-Object { "$_" })
    $result.testExit = $LASTEXITCODE
    $output | Set-Content -LiteralPath (Join-Path $root 'test.log') -Encoding utf8NoBOM
    $output
    $result.summary = $output | Where-Object { $_ -match '^PERSONAL-LOOT-ACQUISITION checks=\d+ failures=\d+$' } | Select-Object -Last 1
    $result.failedChecks = @($output | Where-Object { $_ -match '^FAIL ' })
    if (-not $result.summary -or ($output -match '^(UNHANDLED|ACQUISITION_ERROR) ')) { throw 'FIXTURE_SUMMARY_OR_EXCEPTION' }
    $result.status = if ($result.testExit -eq 0) { 'PASS' } else { 'FAILED' }
} catch { $result.error = $_.Exception.Message; Write-Output "ERROR=$($result.error)" }
finally {
    try {
        $cursor = $root
        while ($cursor) {
            if ((Get-Item -LiteralPath $cursor -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'OUTPUT_REPARSE_ANCESTOR' }
            $cursor = [IO.Path]::GetDirectoryName($cursor)
        }
        if ((Get-Acl -LiteralPath $root).Owner -cne $outputOwner) { throw 'OUTPUT_OWNER_CHANGED' }
        $consumers = @(Get-CimInstance Win32_Process | Where-Object {
            $_.ProcessId -ne $PID -and $_.CommandLine -and
            $_.CommandLine.IndexOf($root, [StringComparison]::OrdinalIgnoreCase) -ge 0
        })
        if ($consumers.Count) { throw 'OUTPUT_HAS_LIVE_CONSUMER' }
        foreach ($path in $generated) {
            if ([IO.Path]::GetDirectoryName([IO.Path]::GetFullPath($path)) -ne $root) { throw 'GENERATED_PATH_ESCAPES' }
            if (Test-Path -LiteralPath $path) {
                if ((Get-Item -LiteralPath $path -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'GENERATED_REPARSE' }
                Remove-Item -LiteralPath $path -Force
            }
        }
        $result.cleanup = 'GENERATED_REMOVED_LOGS_RETAINED'
    } catch { $result.cleanup = 'BLOCKED: ' + $_.Exception.Message }
    $result | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $root 'result.json') -Encoding utf8NoBOM
    Write-Output "RESULT=$root\result.json cleanup=$($result.cleanup)"
}
if ($result.status -ne 'PASS') { exit 1 }
