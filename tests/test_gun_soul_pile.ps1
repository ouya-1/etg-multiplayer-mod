param(
    [Parameter(Mandatory)][string]$SourceDirectory,
    [Parameter(Mandatory)][string]$OutputDirectory,
    [ValidateSet('none', 'drop-gate', 'public-observation', 'scope-clear')][string]$NegativeControl = 'none',
    [string]$ParserDirectory = (Join-Path (Split-Path (Split-Path $PSScriptRoot -Parent) -Parent) 'multiplayer_mod\tools\sync_audit\bin\Debug\net8.0'),
    [string]$HarmonyPath = (Join-Path (Split-Path (Split-Path $PSScriptRoot -Parent) -Parent) 'BepInEx\core\0Harmony.dll')
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'POWERSHELL_7_REQUIRED' }
$source = [IO.Path]::GetFullPath($SourceDirectory)
$output = [IO.Path]::GetFullPath($OutputDirectory).TrimEnd('\')
$temp = [IO.Path]::GetFullPath($env:TEMP).TrimEnd('\')
if ([IO.Path]::GetDirectoryName($output) -ne $temp) { throw 'OUTPUT_NOT_TEMP_CHILD' }
if (Test-Path -LiteralPath $output) { throw 'OUTPUT_NOT_FRESH' }
$productPath = Join-Path $source 'EtgMultiplayerGunSoulPile.cs'
$pickupsPath = Join-Path $source 'EtgMultiplayerPickups.cs'
$statePath = Join-Path $source 'EtgMultiplayerPickupState.cs'
$fixture = Join-Path $PSScriptRoot 'GunSoulPileTests.cs'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$managedDependencies = @($HarmonyPath) + @(foreach ($name in 'MonoMod.Utils.dll', 'MonoMod.RuntimeDetour.dll', 'Mono.Cecil.dll') {
    Join-Path (Split-Path $HarmonyPath -Parent) $name
})
foreach ($path in (@($productPath, $pickupsPath, $statePath, $fixture, $compiler) + $managedDependencies)) {
    if (-not (Test-Path -LiteralPath $path -PathType Leaf)) { throw "INPUT_MISSING: $path" }
}
Write-Output "GUN_SOUL_OUTPUT=$output"
[void](New-Item -ItemType Directory -Path $output)
$owner = (Get-Acl -LiteralPath $output).Owner
$productScratch = Join-Path $output 'GunSoulMutation.cs'
$membersPath = Join-Path $output 'ProductMembers.cs'
$harmonyScratch = Join-Path $output '0Harmony.dll'
$managedScratch = @($managedDependencies | ForEach-Object { Join-Path $output ([IO.Path]::GetFileName($_)) })
$executable = Join-Path $output 'GunSoulPileTests.exe'
$children = [Collections.Generic.List[Diagnostics.Process]]::new()
$result = [ordered]@{ sourceDirectory = $source; negativeControl = $NegativeControl; mutations = 0
    compileExit = $null; testExit = $null; checks = 0; failures = 0; members = @()
    nativeUnityExecution = $false; failure = $null; cleanup = 'NOT_RUN'
    fakeBoundaries = @('PlayerController native drop and Harmony hook dispatch', 'Unity pickup/debris and grounded event',
        'GameManager state', 'CapturePickupState and recovery persistence', 'GroundedLocalDrop world transfer', 'logging/NPC trace')
    realManagedDependency = $HarmonyPath }
try {
    foreach ($name in 'Microsoft.CodeAnalysis.dll', 'Microsoft.CodeAnalysis.CSharp.dll') { Add-Type -Path (Join-Path $ParserDirectory $name) }
    $productInput = $productPath
    $pickupsText = [IO.File]::ReadAllText($pickupsPath)
    if ($NegativeControl -ne 'none') {
        $needle = switch ($NegativeControl) {
            drop-gate { 'if (plugin.droppingGunSoulIntoPile) return true;' }
            public-observation { 'if (droppingGunSoulIntoPile) return;' }
            scope-clear { 'finally { plugin.droppingGunSoulIntoPile = false; }' }
        }
        $replacement = switch ($NegativeControl) {
            drop-gate { 'if (plugin.droppingGunSoulIntoPile) return false;' }
            public-observation { 'if (!droppingGunSoulIntoPile) return;' }
            scope-clear { 'finally { plugin.droppingGunSoulIntoPile = true; }' }
        }
        $text = if ($NegativeControl -eq 'scope-clear') { [IO.File]::ReadAllText($productPath) } else { $pickupsText }
        $result.mutations = ([regex]::Matches($text, [regex]::Escape($needle))).Count
        if ($result.mutations -ne 1) { throw 'MUTATION_SHAPE' }
        if ($NegativeControl -eq 'scope-clear') {
            [IO.File]::WriteAllText($productScratch, $text.Replace($needle, $replacement), [Text.UTF8Encoding]::new($false))
            $productInput = $productScratch
        } else { $pickupsText = $text.Replace($needle, $replacement) }
    }
    $wanted = @('LocalDrop', 'pendingLocalDrops', 'EquipmentDropAllowedPrefix', 'EquipmentDroppedPostfix', 'ObserveLocalDrop')
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($pickupsText).GetRoot()
    $plugin = @($tree.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and
        $_.Identifier.ValueText -eq 'EtgMultiplayerPlugin' })
    if ($plugin.Count -ne 1) { throw 'PICKUPS_CLASS_SHAPE' }
    $members = foreach ($member in $plugin[0].Members) {
        $names = if ($member -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) {
            @($member.Declaration.Variables | ForEach-Object { $_.Identifier.ValueText })
        } elseif ($member -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -or
            $member -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax]) { @($member.Identifier.ValueText) } else { @() }
        if (@($names | Where-Object { $wanted -contains $_ }).Count) {
            $result.members += $names
            $member.ToFullString()
        }
    }
    foreach ($name in $wanted) { if (@($result.members | Where-Object { $_ -eq $name }).Count -ne 1) { throw "MEMBER_SHAPE: $name" } }
    $state = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($statePath)).GetRoot()
    $kind = @($state.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and
        $_.Identifier.ValueText -eq 'EquipmentKind' })
    if ($kind.Count -ne 1) { throw 'EQUIPMENT_KIND_SHAPE' }
    $members += $kind[0].ToFullString()
    $result.members += 'EquipmentKind'
    [IO.File]::WriteAllText($membersPath, "using System;`nusing System.Collections.Generic;`nnamespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {`n$($members -join "`n")`n} }", [Text.UTF8Encoding]::new($false))
    foreach ($path in $managedDependencies) { Copy-Item -LiteralPath $path -Destination $output }
    foreach ($phase in 'compile', 'test') {
        $start = [Diagnostics.ProcessStartInfo]::new()
        $start.FileName = if ($phase -eq 'compile') { $compiler } else { $executable }
        $start.UseShellExecute = $false; $start.CreateNoWindow = $true
        $start.RedirectStandardOutput = $true; $start.RedirectStandardError = $true
        if ($phase -eq 'compile') {
            foreach ($argument in @('-nologo', '-noconfig', '-utf8output', '-codepage:65001', '-langversion:5',
                ('-r:' + (Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\System.dll')),
                ('-r:' + (Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\System.Core.dll')),
                "-r:$harmonyScratch", "-out:$executable", $fixture, $productInput, $membersPath)) { $start.ArgumentList.Add($argument) }
        }
        $child = [Diagnostics.Process]::new(); $child.StartInfo = $start
        [void]$child.Start(); $children.Add($child)
        $stdout = $child.StandardOutput.ReadToEndAsync(); $stderr = $child.StandardError.ReadToEndAsync()
        $child.WaitForExit()
        $text = $stdout.Result + $stderr.Result
        [IO.File]::WriteAllText((Join-Path $output "$phase.log"), $text, [Text.UTF8Encoding]::new($false))
        Write-Output "$phase exit=$($child.ExitCode) terminal=EXITED drained=true"
        if ($text) { Write-Output $text.TrimEnd() }
        if ($phase -eq 'compile') {
            $result.compileExit = $child.ExitCode
            if ($child.ExitCode -ne 0) { throw 'CLR_COMPILE_FAILED_NOT_NEGATIVE_EVIDENCE' }
        } else {
            $result.testExit = $child.ExitCode
            $summary = [regex]::Match($text, 'SUMMARY checks=(\d+) failures=(\d+) nativeUnityExecution=false')
            if (-not $summary.Success) { throw 'CLR_SUMMARY_MISSING' }
            $result.checks = [int]$summary.Groups[1].Value; $result.failures = [int]$summary.Groups[2].Value
            if ($NegativeControl -eq 'none' -and ($child.ExitCode -ne 0 -or $result.failures -ne 0)) { throw 'CLR_BEHAVIOR_FAILED' }
            if ($NegativeControl -ne 'none') {
                $expected = switch ($NegativeControl) {
                    drop-gate { 'FAIL private original drop survives ordinary gates' }
                    public-observation { 'FAIL private drop never enters public observation' }
                    scope-clear { 'FAIL private scope clears after return' }
                }
                if ($child.ExitCode -ne 1 -or $result.failures -eq 0 -or -not $text.Contains($expected)) { throw 'NEGATIVE_CONTROL_NOT_BEHAVIOR_FAILURE' }
            }
        }
    }
} catch { $result.failure = $_.Exception.Message; throw }
finally {
    try {
        foreach ($child in $children) { if (-not $child.HasExited) { throw 'OWN_CHILD_STILL_RUNNING' } }
        if ((Get-Acl -LiteralPath $output).Owner -ne $owner) { throw 'OUTPUT_OWNER_CHANGED' }
        $cursor = $output
        while ($cursor) {
            if ((Get-Item -LiteralPath $cursor -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'OUTPUT_REPARSE_ANCESTOR' }
            $cursor = [IO.Path]::GetDirectoryName($cursor)
        }
        $consumers = @(Get-CimInstance Win32_Process -ErrorAction Stop | Where-Object { $_.ProcessId -ne $PID -and $_.CommandLine -and
            $_.CommandLine.IndexOf($output, [StringComparison]::OrdinalIgnoreCase) -ge 0 })
        if ($consumers.Count) { throw 'OUTPUT_HAS_LIVE_CONSUMER' }
        foreach ($path in (@($productScratch, $membersPath, $executable) + $managedScratch)) {
            if ([IO.Path]::GetDirectoryName([IO.Path]::GetFullPath($path)) -ne $output) { throw 'SCRATCH_OUTSIDE_OUTPUT' }
            if (Test-Path -LiteralPath $path) {
                if ((Get-Item -LiteralPath $path -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'SCRATCH_REPARSE' }
                Remove-Item -LiteralPath $path -Force
            }
        }
        $result.cleanup = 'DELETED_SCRATCH_LIGHT_EVIDENCE_RETAINED'
    } catch { $result.cleanup = 'BLOCKED: ' + $_.Exception.Message; throw }
    finally {
        foreach ($child in $children) { $child.Dispose() }
        [IO.File]::WriteAllText((Join-Path $output 'result.json'), ($result | ConvertTo-Json -Depth 5), [Text.UTF8Encoding]::new($false))
    }
}
