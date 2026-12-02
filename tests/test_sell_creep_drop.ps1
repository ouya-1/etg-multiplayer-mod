param(
    [Parameter(Mandatory)][string]$GameDirectory,
    [string]$SourceDirectory = (Join-Path (Split-Path $PSScriptRoot -Parent) 'src'),
    [string]$OutputDirectory = (Join-Path (Split-Path $PSScriptRoot -Parent) ('build/sell-creep-' + [guid]::NewGuid().ToString('N'))),
    [ValidateSet('None', 'ProtectedPit', 'HostSale', 'ClientAuthority', 'PickupGate', 'ClaimGate', 'ShareGate')]
    [string]$Mutation = 'None'
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'POWERSHELL_7_REQUIRED' }
$project = [IO.Path]::GetFullPath((Split-Path $PSScriptRoot -Parent)).TrimEnd('\')
$output = [IO.Path]::GetFullPath($OutputDirectory).TrimEnd('\')
if (-not $output.StartsWith($project + '\', [StringComparison]::OrdinalIgnoreCase)) { throw 'OUTPUT_OUTSIDE_WORKTREE' }
if (Test-Path -LiteralPath $output) { throw 'OUTPUT_EXISTS' }
$game = (Resolve-Path -LiteralPath $GameDirectory).Path
$source = (Resolve-Path -LiteralPath $SourceDirectory).Path
$parser = Join-Path $game 'multiplayer_mod/tools/sync_audit/bin/Debug/net8.0'
foreach ($name in 'Microsoft.CodeAnalysis.dll', 'Microsoft.CodeAnalysis.CSharp.dll') { Add-Type -Path (Join-Path $parser $name) }
$pickups = [IO.File]::ReadAllText((Join-Path $source 'EtgMultiplayerPickups.cs'))
$tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($pickups).GetRoot()
function Member($root, [string]$name) {
    $nodes = @($root.DescendantNodes() | Where-Object {
        (($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -or
          $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax]) -and $_.Identifier.ValueText -ceq $name) -or
        ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and $_.Declaration.Variables.Identifier.ValueText -ccontains $name)
    })
    if ($nodes.Count -ne 1) { throw "MEMBER_NOT_UNIQUE: $name" }
    $nodes[0].ToFullString()
}
$names = @('NetPickup', 'LocalDrop', 'PendingDrop', 'TrackPickup', 'AlignSharedPickup', 'dropReceiptWindows',
    'DropReceiptWindow', 'DropReceiptWindowSize', 'DropReceiptPeerCapacity', 'SendPickupDropReceipt',
    'HandlePickupDrop', 'FilterEquipmentPickup', 'ClaimIsInReach', 'SellCellAttemptSellPrefix')
$members = @($names | ForEach-Object { Member $tree $_ }) -join "`n"
if ($Mutation -ne 'None' -and $Mutation -ne 'ShareGate') {
    $before = switch ($Mutation) {
        ProtectedPit { '(data[cellX, cellY].type == CellType.PIT && data[cellX, cellY].fallingPrevented)' }
        HostSale { 'if (sellCell != null) sellCell.AttemptSellItem(created.pickup);' }
        ClientAuthority { 'return plugin == null || !plugin.sessionStarted || !plugin.IsClient;' }
        PickupGate { 'pickup == null || pickup.IsBeingSold || ClientRecoveryBlocked' }
        ClaimGate { 'entry.pickup == null || entry.pickup.IsBeingSold' }
    }
    $after = switch ($Mutation) {
        ProtectedPit { 'false' }
        HostSale { 'GC.KeepAlive(sellCell);' }
        ClientAuthority { 'return true;' }
        PickupGate { 'pickup == null || ClientRecoveryBlocked' }
        ClaimGate { 'entry.pickup == null' }
    }
    if ([regex]::Matches($members, [regex]::Escape($before)).Count -ne 1) { throw 'MUTATION_NOT_UNIQUE' }
    $members = $members.Replace($before, $after)
}
$sharing = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText(
    [IO.File]::ReadAllText((Join-Path $source 'EtgMultiplayerSharing.cs'))).GetRoot()
$shareNames = @('PickupShareRadius', 'MsgPickupShareResult', 'IsOpenedSecretRoom', 'PickupShareRoomMatch', 'PickupShareInReach', 'RequestPickupSharing', 'HandlePickupShare')
$shareMembers = @($shareNames | ForEach-Object { Member $sharing $_ }) -join "`n"
if ($Mutation -eq 'ShareGate') {
    $before = '(entry.pickup == null || entry.pickup.IsBeingSold)'
    if ([regex]::Matches($shareMembers, [regex]::Escape($before)).Count -ne 1) { throw 'SHARE_MUTATION_NOT_UNIQUE' }
    $shareMembers = $shareMembers.Replace($before, 'entry.pickup == null')
}
$members += "`n" + $shareMembers
$heart = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText(
    [IO.File]::ReadAllText((Join-Path $source 'EtgMultiplayerHeartStorageDrops.cs'))).GetRoot()
$members += "`n" + (@('HeartStorageDropSource', 'heartStoragePaidDrops', 'IsHeartStorageDrop') |
    ForEach-Object { Member $heart $_ }) -join "`n"
$members += @'
private sealed class NpcPersonalRewardSource { public Guid owner; public PlayerController player; }
private static NpcPersonalRewardSource NpcPersonalSource(PickupObject pickup) { return null; }
private bool CanUseLocalNpc(PlayerController player)
{ throw new NotSupportedException("Personal NPC pickup is outside the Sell Creep fixture."); }
'@
$install = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText((Member $tree 'InstallPickupHooks')).GetRoot()
$hook = @($install.DescendantNodes() | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ExpressionStatementSyntax] -and $_.ToString().Contains('typeof(SellCellController)')
})
if ($hook.Count -ne 1 -or -not $hook[0].ToString().Contains('SellCellAttemptSellPrefix')) { throw 'SELL_HOOK_NOT_INSTALLED' }
$members += "`nprivate static void InstallSellHook(Harmony harmony) { Type hooks = typeof(EtgMultiplayerPlugin); $($hook[0].ToString()) }"
$product = "using System; using System.Collections.Generic; using UnityEngine; using Dungeonator; using HarmonyLib; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin { $members } }"
$nativePath = Join-Path $game 'multiplayer_mod/decompiled/SellCellController.cs'
$nativeTree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($nativePath)).GetRoot()
$native = 'using System.Collections; using UnityEngine; using Dungeonator; using Object = UnityEngine.Object; public partial class SellCellController {' +
    '[System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]' +
    (Member $nativeTree 'AttemptSellItem') + (Member $nativeTree 'HandleSoldItem') + '}'
$debris = [IO.File]::ReadAllText((Join-Path $game 'multiplayer_mod/decompiled/DebrisObject.cs'))
$debrisTree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($debris).GetRoot()
$ground = Member $debrisTree 'OnBecameGrounded'
if ($ground.IndexOf('OnGrounded(this);') -lt 0 -or $ground.IndexOf('OnGrounded(this);') -gt $ground.IndexOf('AttemptSellItem(componentInChildren)')) {
    throw 'NATIVE_GROUND_CALLBACK_ORDER_CHANGED'
}
$placement = Member $nativeTree 'ConfigureOnPlacement'
if (-not $placement.Contains('cellData.type = CellType.PIT;') -or -not $placement.Contains('cellData.fallingPrevented = true;')) {
    throw 'NATIVE_SELL_CELL_GEOMETRY_CHANGED'
}
Write-Output "SELL_CREEP_OUTPUT=$output"
[void](New-Item -ItemType Directory -Path $output)
$outputOwner = (Get-Acl -LiteralPath $output).Owner
$generated = @((Join-Path $output 'Product.cs'), (Join-Path $output 'NativeSale.cs'), (Join-Path $output 'SellCreepDropTests.exe'))
$core = Join-Path $game 'BepInEx/core'
$dependencies = @('0Harmony.dll', 'MonoMod.Utils.dll', 'MonoMod.RuntimeDetour.dll', 'Mono.Cecil.dll', 'HarmonyXInterop.dll')
$result = [ordered]@{ source = $source; mutation = $Mutation; compileExit = $null; testExit = $null;
    nativeUnityExecution = $false; realHarmony = $true; extractedProductMembers = $names + $shareNames;
    extractedNativeMethods = @('AttemptSellItem', 'HandleSoldItem');
    staticNativeChecks = @('OnGrounded precedes sell attempt', 'SellCell placement uses protected pit cells');
    fakeBoundaries = @('Unity objects, transforms, collider and destruction', 'coroutine scheduling and time',
        'wire parsing and transport', 'prefab creation and pickup database', 'inventory grant and removal broadcast',
        'currency spawn sink', 'pit opening request sink', 'sharing commit and request sinks',
        'co-op position, down state, input readiness and room lookup',
        'NPC personal source classification is absent; personal pickup execution is outside this fixture'); cleanup = 'NOT_RUN'; failure = $null }
try {
    [IO.File]::WriteAllText($generated[0], $product, [Text.UTF8Encoding]::new($false))
    [IO.File]::WriteAllText($generated[1], $native, [Text.UTF8Encoding]::new($false))
    foreach ($name in $dependencies) { Copy-Item -LiteralPath (Join-Path $core $name) -Destination $output }
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    $compile = & $compiler -nologo -noconfig -utf8output -codepage:65001 -langversion:5 -optimize- `
        -r:System.dll -r:System.Core.dll "-r:$output/0Harmony.dll" "-out:$($generated[2])" `
        $generated[0] $generated[1] (Join-Path $PSScriptRoot 'SellCreepDropTests.cs') 2>&1 | Out-String
    $result.compileExit = $LASTEXITCODE
    $compile | Set-Content -LiteralPath (Join-Path $output 'compile.log') -Encoding utf8
    if ($result.compileExit -ne 0) { throw "COMPILE_FAILED: $compile" }
    $run = & $generated[2] 2>&1 | Out-String
    $result.testExit = $LASTEXITCODE
    $run | Set-Content -LiteralPath (Join-Path $output 'run.log') -Encoding utf8
    Write-Output $run.TrimEnd()
    $summary = [regex]::Match($run, 'SELL-CREEP checks=(\d+) failures=(\d+) nativeUnityExecution=false')
    if (-not $summary.Success) { throw 'SUMMARY_MISSING' }
    $result.checks = [int]$summary.Groups[1].Value
    $result.failures = [int]$summary.Groups[2].Value
    if ($Mutation -eq 'None') {
        if ($result.testExit -ne 0 -or $result.failures -ne 0) { throw 'BEHAVIOR_FAILED' }
    } else {
        $expected = switch ($Mutation) {
            ProtectedPit { 'FAIL native landing admission PIT/True' }
            HostSale { 'FAIL remote private drop begins sale' }
            ClientAuthority { 'FAIL client original cannot independently sell escrow' }
            PickupGate { 'FAIL selling item rejects host acquisition' }
            ClaimGate { 'FAIL selling item rejects remote claims in reach' }
            ShareGate { 'FAIL selling item rejects host share' }
        }
        if ($result.testExit -ne 1 -or $result.failures -eq 0 -or -not $run.Contains($expected)) { throw 'NEGATIVE_CONTROL_NOT_BEHAVIORAL' }
    }
} catch { $result.failure = $_.Exception.Message; throw }
finally {
    if ((Get-Acl -LiteralPath $output).Owner -ne $outputOwner) { throw 'OUTPUT_OWNER_CHANGED' }
    $cursor = $output
    while ($cursor) {
        if ((Get-Item -LiteralPath $cursor -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'OUTPUT_REPARSE_ANCESTOR' }
        $cursor = [IO.Path]::GetDirectoryName($cursor)
    }
    $consumers = @(Get-CimInstance Win32_Process | Where-Object {
        $_.ProcessId -ne $PID -and $_.CommandLine -and
        $_.CommandLine.IndexOf($output, [StringComparison]::OrdinalIgnoreCase) -ge 0
    })
    if ($consumers.Count) { throw 'OUTPUT_HAS_LIVE_CONSUMER' }
    foreach ($path in ($generated + @($dependencies | ForEach-Object { Join-Path $output $_ }))) {
        if ([IO.Path]::GetDirectoryName([IO.Path]::GetFullPath($path)) -ne $output) { throw 'SCRATCH_OUTSIDE_OUTPUT' }
        if (Test-Path -LiteralPath $path) {
            if ((Get-Item -LiteralPath $path -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'SCRATCH_REPARSE' }
            Remove-Item -LiteralPath $path -Force
        }
    }
    $result.cleanup = 'SCRATCH_REMOVED_LOGS_RETAINED'
    $result | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $output 'result.json') -Encoding utf8
}
