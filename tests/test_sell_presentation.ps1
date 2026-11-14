param(
    [Parameter(Mandatory)][string]$GameDirectory,
    [string]$SourceDirectory = (Join-Path (Split-Path $PSScriptRoot -Parent) 'src'),
    [string]$OutputDirectory = (Join-Path (Split-Path $PSScriptRoot -Parent) ('build/sell-presentation-' + [guid]::NewGuid().ToString('N'))),
    [ValidateSet('None', 'Visibility', 'Order', 'Terminal', 'PitCells', 'Flight', 'PitDisable')][string]$Mutation = 'None'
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
function Member($root, [string]$name) {
    $nodes = @($root.DescendantNodes() | Where-Object {
        (($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -or
          $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax]) -and $_.Identifier.ValueText -ceq $name) -or
        ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and $_.Declaration.Variables.Identifier.ValueText -ccontains $name)
    })
    if ($nodes.Count -ne 1) { throw "MEMBER_NOT_UNIQUE: $name" }
    $nodes[0].ToFullString()
}
$tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText(
    [IO.File]::ReadAllText((Join-Path $source 'EtgMultiplayerPickups.cs'))).GetRoot()
$names = @('NetPickup', 'LocalDrop', 'PendingDrop', 'TrackPickup', 'AlignSharedPickup',
    'SellCellAttemptSellPrefix', 'BuildPickupMessage', 'ReadPickupMessage')
$members = @($names | ForEach-Object { Member $tree $_ }) -join "`n"
$projection = "using System; using System.Collections.Generic; using UnityEngine; using Dungeonator; using HarmonyLib; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin { $members } }"
$nativeTree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText(
    [IO.File]::ReadAllText((Join-Path $game 'multiplayer_mod/decompiled/SellCellController.cs'))).GetRoot()
$nativeNames = @('AttemptSellItem', 'HandleSoldItem', 'HandleSellPitOpening', 'HandleFlightCollider', 'OnDisable', 'ConfigureOnPlacement')
$native = 'using System.Collections; using UnityEngine; using Dungeonator; using Object = UnityEngine.Object; public partial class SellCellController {'
foreach ($name in $nativeNames) {
    $native += '[System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]' + (Member $nativeTree $name)
}
$native += '}'
$product = [IO.File]::ReadAllText((Join-Path $source 'EtgMultiplayerSellPresentation.cs'))
if ($Mutation -ne 'None') {
    $before = switch ($Mutation) {
        Visibility { '(entry.debris != null ? entry.debris.gameObject : pickup.gameObject).SetActive(true);' }
        Order { 'if (unchecked((int)(revision - sale.revision)) <= 0) return;' }
        Terminal { 'if (state == null || pickupOutcomes.ContainsKey(id) || completedPickupGrants.Contains(id)) return;' }
        PitCells { 'if (data.CheckInBoundsAndValid(cell)) data[cell].fallingPrevented = false;' }
        Flight { 'SellPitExploded.SetValue(seller, true);' }
        PitDisable { 'return plugin == null || !plugin.sessionStarted || !plugin.IsClient;' }
    }
    $after = switch ($Mutation) {
        Visibility { 'GC.KeepAlive(entry);' }
        Order { 'GC.KeepAlive(revision);' }
        Terminal { 'if (state == null) return;' }
        PitCells { 'GC.KeepAlive(cell);' }
        Flight { 'GC.KeepAlive(seller);' }
        PitDisable { 'return true;' }
    }
    if ([regex]::Matches($product, [regex]::Escape($before)).Count -ne 1) { throw 'MUTATION_NOT_UNIQUE' }
    $product = $product.Replace($before, $after)
}
$environment = [IO.File]::ReadAllText((Join-Path $source 'EtgMultiplayerEnvironment.cs'))
foreach ($call in @('InstallSellPresentationHooks(harmony);', 'TickSellPresentation();', 'HandleSellPitState(packet);',
    'state.kind == EnvironmentSellPit && !state.terminalTrigger) ApplySellPitState(state);', 'ClearSellPresentation();')) {
    if (-not $environment.Contains($call)) { throw "ENVIRONMENT_WIRING_MISSING: $call" }
}
Write-Output "SELL_PRESENTATION_OUTPUT=$output"
[void](New-Item -ItemType Directory -Path $output)
$owner = (Get-Acl -LiteralPath $output).Owner
$generated = @((Join-Path $output 'Projection.cs'), (Join-Path $output 'Native.cs'), (Join-Path $output 'Presentation.cs'), (Join-Path $output 'SellPresentationTests.exe'))
$dependencies = @('0Harmony.dll', 'MonoMod.Utils.dll', 'MonoMod.RuntimeDetour.dll', 'Mono.Cecil.dll', 'HarmonyXInterop.dll')
$result = [ordered]@{ source=$source; mutation=$Mutation; compileExit=$null; testExit=$null; nativeUnityExecution=$false;
    realHarmony=$true; productMembers=$names; nativeMethods=$nativeNames; checks=$null; failures=$null;
    fakeBoundaries=@('Unity objects/physics/coroutine scheduling', 'pickup codec payload and prefab creation',
        'transport sink', 'pickup removal outcome sink', 'environment identity and publication', 'scene readiness');
    failure=$null; cleanup='NOT_RUN' }
try {
    [IO.File]::WriteAllText($generated[0], $projection, [Text.UTF8Encoding]::new($false))
    [IO.File]::WriteAllText($generated[1], $native, [Text.UTF8Encoding]::new($false))
    [IO.File]::WriteAllText($generated[2], $product, [Text.UTF8Encoding]::new($false))
    foreach ($name in $dependencies) { Copy-Item -LiteralPath (Join-Path $game "BepInEx/core/$name") -Destination $output }
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    $compile = & $compiler -nologo -noconfig -utf8output -codepage:65001 -langversion:5 -optimize- -define:SELL_PRESENTATION `
        -r:System.dll -r:System.Core.dll "-r:$output/0Harmony.dll" "-out:$($generated[3])" `
        $generated[0] $generated[1] $generated[2] (Join-Path $source 'EtgMultiplayerLightingEnumerator.cs') `
        (Join-Path $PSScriptRoot 'SellCreepDropTests.cs') (Join-Path $PSScriptRoot 'SellPresentationTests.cs') 2>&1 | Out-String
    $result.compileExit = $LASTEXITCODE
    $compile | Set-Content -LiteralPath (Join-Path $output 'compile.log') -Encoding utf8
    if ($result.compileExit -ne 0) { throw "COMPILE_FAILED: $compile" }
    $run = & $generated[3] 2>&1 | Out-String
    $result.testExit = $LASTEXITCODE
    $run | Set-Content -LiteralPath (Join-Path $output 'run.log') -Encoding utf8
    Write-Output $run.TrimEnd()
    $summary = [regex]::Match($run, 'SELL-PRESENTATION checks=(\d+) failures=(\d+) nativeUnityExecution=false')
    if (-not $summary.Success) { throw 'SUMMARY_MISSING' }
    $result.checks = [int]$summary.Groups[1].Value
    $result.failures = [int]$summary.Groups[2].Value
    if ($Mutation -eq 'None') {
        if ($result.testExit -ne 0 -or $result.failures -ne 0) { throw 'BEHAVIOR_FAILED' }
    } else {
        $expected = switch ($Mutation) {
            Visibility { 'FAIL private foreign sale is visible' }
            Order { 'FAIL duplicate and reordered samples' }
            Terminal { 'FAIL terminal before first sale' }
            PitCells { 'FAIL client terminal changes real pit cells' }
            Flight { 'FAIL native flight collider forces local flyer' }
            PitDisable { 'FAIL client disable cannot prematurely open' }
        }
        if ($result.testExit -ne 1 -or $result.failures -eq 0 -or -not $run.Contains($expected)) { throw 'NEGATIVE_CONTROL_NOT_BEHAVIORAL' }
    }
} catch { $result.failure = $_.Exception.Message; throw }
finally {
    if ((Get-Acl -LiteralPath $output).Owner -ne $owner) { throw 'OUTPUT_OWNER_CHANGED' }
    $cursor = $output
    while ($cursor) {
        if ((Get-Item -LiteralPath $cursor -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'OUTPUT_REPARSE_ANCESTOR' }
        $cursor = [IO.Path]::GetDirectoryName($cursor)
    }
    $consumers = @(Get-CimInstance Win32_Process | Where-Object {
        $_.ProcessId -ne $PID -and $_.CommandLine -and $_.CommandLine.IndexOf($output, [StringComparison]::OrdinalIgnoreCase) -ge 0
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
    $result | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $output 'result.json') -Encoding utf8
}
