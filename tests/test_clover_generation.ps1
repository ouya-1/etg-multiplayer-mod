#requires -Version 7.0
param(
    [string]$ProductRoot = (Split-Path -Parent $PSScriptRoot),
    [Parameter(Mandatory)][string]$GameDirectory,
    [Parameter(Mandatory)][string]$ResultPath
)
$ErrorActionPreference = 'Stop'
$ProductRoot = (Resolve-Path -LiteralPath $ProductRoot).Path
$GameDirectory = (Resolve-Path -LiteralPath $GameDirectory).Path
$tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath())
$run = Join-Path $tempRoot ('etgm-clover974-offline-' + [Guid]::NewGuid().ToString('N'))
$null = New-Item -ItemType Directory -Path $run
Write-Output "CLOVER974_OUTPUT=$run"
$core = Join-Path $GameDirectory 'BepInEx\core'
$native = Join-Path $GameDirectory 'EtG_Data\Managed\Assembly-CSharp.dll'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$results = [Collections.Generic.List[object]]::new()
$summary = [ordered]@{
    issue = 974
    productRoot = $ProductRoot
    productCommit = (& git -C $ProductRoot rev-parse HEAD)
    productSourceStatus = @(& git -C $ProductRoot status --short -- src/EtgMultiplayerGenerationAuthority.cs)
    runtime = 'CLR extracted product methods + real Harmony; extracted native generation prefix; read-only native IL'
    extraction = 'Product method bodies unchanged; RewardManager prefix ends after transform.position write; removes one named-argument label for C#5 without changing argument order; engine adapters in CloverGenerationTests.cs'
    boundary = 'No Unity/game/Wwise execution; native placement and other engine dependencies are stubs; no transport or chest opening/drop acceptance; no WINDOW pairing'
    runs = $results
    cleanup = 'pending'
}
function Read-Method([string]$Text, [string]$Name) {
    $pattern = '(?m)^([ \t]*)(?:public|private|internal) (?:static )?[^\r\n{]+\b' + [regex]::Escape($Name) + '\([^\r\n]*\)'
    $matches = [regex]::Matches($Text, $pattern)
    if ($matches.Count -ne 1) { throw "Method extraction mismatch: $Name ($($matches.Count))" }
    $match = $matches[0]
    $closing = [regex]::Match($Text.Substring($match.Index + $match.Length), '(?m)^' + [regex]::Escape($match.Groups[1].Value) + '\}')
    $opening = $Text.IndexOf('{', $match.Index)
    $lineEnd = $Text.IndexOf("`n", $opening)
    $inlineClose = $Text.IndexOf('}', $opening)
    if ($inlineClose -lt $lineEnd) { return $Text.Substring($match.Index, $inlineClose - $match.Index + 1) }
    if (-not $closing.Success) { throw "Method end missing: $Name" }
    return $Text.Substring($match.Index, $match.Length + $closing.Index + $closing.Length)
}
try {
    $authority = [IO.File]::ReadAllText((Join-Path $ProductRoot 'src/EtgMultiplayerGenerationAuthority.cs'))
    $barrier = [IO.File]::ReadAllText((Join-Path $ProductRoot 'src/EtgMultiplayerLayoutBarrier.cs'))
    $environment = [IO.File]::ReadAllText((Join-Path $ProductRoot 'src/EtgMultiplayerEnvironment.cs'))
    $carry = [IO.File]::ReadAllText((Join-Path $ProductRoot 'src/EtgMultiplayerChestCarrySource.cs'))
    $pieces = [Collections.Generic.List[string]]::new()
    $pieces.Add('using System; using System.Collections.Generic; using System.Globalization; using System.Reflection; using System.Text; using HarmonyLib; using UnityEngine; using Dungeonator; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {')
    foreach ($name in @('ClientHasGenAuthorityForCurrentFloor', 'GenAuthorityTryOverride',
        'GenAuthOverrideClover', 'GenAuthRecordClover', 'FreezeGenerationAssemblyReads',
        'CaptureHostGenAuthoritySnapshot', 'ClearGenAuthority', 'ComputeGenAuthSha256',
        'EncodeGenAuthoritySnapshot', 'DecodeGenAuthoritySnapshot', 'InstallGenerationAuthorityHooks',
        'PatchGenAuth', 'GenAuthOverrideFlag', 'GenAuthorityKeyFlag')) {
        $pieces.Add((Read-Method $authority $name))
    }
    foreach ($name in @('OpenGenerationDiag', 'GenDiagRecord')) { $pieces.Add((Read-Method $barrier $name)) }
    foreach ($name in @('EnvironmentId', 'FrozenEnvironmentIdOf', 'FreezeEnvironmentId', 'ComputeEnvironmentId')) {
        $pieces.Add((Read-Method $environment $name))
    }
    $pieces.Add((Read-Method $carry 'FindChestCarrySource'))
    $pieces.Add('}}')
    $productText = $pieces -join "`r`n"
    $product = Join-Path $run 'ActualCloverMethods.cs'
    [IO.File]::WriteAllText($product, $productText)
    $nativeSource = [IO.File]::ReadAllText((Join-Path $GameDirectory 'multiplayer_mod/decompiled/RewardManager.cs'))
    $generation = Read-Method $nativeSource 'GenerationSpawnRewardChestAt'
    $cut = $generation.IndexOf('Chest component = gameObject.GetComponent<Chest>();', [StringComparison]::Ordinal)
    if ($cut -lt 0) { throw 'Native generation extraction endpoint missing.' }
    $nativeMethods = Join-Path $run 'ActualNativeGenerationPrefix.cs'
    $generationPrefix = $generation.Substring(0, $cut).Replace('isGenerationForMagnificence: true, forceDChanceZero', 'true, forceDChanceZero')
    [IO.File]::WriteAllText($nativeMethods, 'using System; using UnityEngine; using Dungeonator; public partial class RewardManager {' +
        $generationPrefix + 'return gameObject.GetComponent<Chest>(); }}')
    $references = @('0Harmony.dll', 'MonoMod.RuntimeDetour.dll', 'MonoMod.Utils.dll', 'Mono.Cecil.dll') |
        ForEach-Object { '/r:' + (Join-Path $core $_) }
    foreach ($variant in @('candidate', 'disabled-override', 'diagnostic-cap')) {
        $input = $product
        if ($variant -eq 'diagnostic-cap') {
            $assignment = 'genDiagSeen["P:SevenLeafClover"] = __result ? "1" : "0";'
            if (-not $productText.Contains($assignment)) { throw 'Diagnostic-cap negative control mutation target missing.' }
            $input = Join-Path $run 'CappedCloverMethods.cs'
            [IO.File]::WriteAllText($input, $productText.Replace($assignment, 'GenDiagRecord("P:SevenLeafClover", __result ? "1" : "0");'))
        }
        $executable = Join-Path $run ($variant + '.exe')
        $compileArgs = @('/nologo', '/utf8output', '/codepage:65001', '/langversion:5', '/target:exe', "/out:$executable") +
            $references + @($input, $nativeMethods, (Join-Path $PSScriptRoot 'CloverGenerationTests.cs'))
        $compileOutput = @(& $compiler @compileArgs)
        $compileExit = $LASTEXITCODE
        $compileOutput | Write-Output
        if ($compileExit -ne 0) { throw "$variant compilation failed ($compileExit); not a behavioral negative control." }
        $output = @(& $executable $core $native $variant)
        $executionExit = $LASTEXITCODE
        $output | Write-Output
        $totals = [regex]::Match(($output -join "`n"), 'CLOVER974 checks=(\d+) failures=(\d+)')
        if (-not $totals.Success) { throw "$variant did not finish its behavioral checks." }
        $failed = @($output | Where-Object { $_ -like 'FAIL *' })
        $results.Add([ordered]@{
            variant = $variant
            compileExit = $compileExit
            compilerWarnings = @($compileOutput | Where-Object { $_ -match ': warning ' }).Count
            executionExit = $executionExit
            checks = [int]$totals.Groups[1].Value
            failures = [int]$totals.Groups[2].Value
            failed = $failed
            evidence = @($output | Where-Object { $_ -like 'NATIVE_*' -or $_ -like 'PAIR *' })
            compilerArguments = $compileArgs
            executableArguments = @($core, $native, $variant)
        })
        if ($variant -eq 'candidate' -and $executionExit -ne 0) { throw 'Candidate regression failed.' }
        if ($variant -ne 'candidate' -and $executionExit -ne 1) { throw "$variant did not fail behaviorally with exit 1." }
        if ($variant -eq 'disabled-override' -and -not ($failed -contains 'FAIL host-true-client-false')) { throw 'Disabled override did not expose the host-owned clover defect.' }
        if ($variant -eq 'diagnostic-cap' -and -not ($failed -contains 'FAIL saturated-diagnostic-still-publishes-clover')) { throw 'Diagnostic cap negative control missed its intended failure.' }
    }
}
finally {
    $summary.cleanup = 'Retained: cleanup verification has not completed; inspect any subsequent exception before retrying'
    [IO.File]::WriteAllText($ResultPath, ($summary | ConvertTo-Json -Depth 8).Replace("`r`n", "`n") + "`n", [Text.UTF8Encoding]::new($false))
    $absolute = (Resolve-Path -LiteralPath $run).Path
    if ($absolute -ne [IO.Path]::GetFullPath($run) -or -not $absolute.StartsWith($tempRoot, [StringComparison]::OrdinalIgnoreCase)) {
        throw 'Scratch cleanup target is outside the owned TEMP output.'
    }
    $ancestor = Get-Item -LiteralPath $absolute -Force
    while ($null -ne $ancestor) {
        if (($ancestor.Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0) { throw "Reparse ancestor: $($ancestor.FullName)" }
        $parent = [IO.Directory]::GetParent($ancestor.FullName)
        $ancestor = if ($null -ne $parent) { Get-Item -LiteralPath $parent.FullName -Force } else { $null }
    }
    $owner = [Security.Principal.WindowsIdentity]::GetCurrent().Owner.Value
    foreach ($item in @((Get-Item -LiteralPath $absolute -Force)) + @(Get-ChildItem -LiteralPath $absolute -Force -Recurse)) {
        if (($item.Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0 -or
            (Get-Acl -LiteralPath $item.FullName).GetOwner([Security.Principal.SecurityIdentifier]).Value -ne $owner) {
            throw "Scratch ownership/reparse check failed: $($item.FullName)"
        }
    }
    $active = @(Get-CimInstance Win32_Process | Where-Object {
        ($_.ExecutablePath -and $_.ExecutablePath.StartsWith($absolute, [StringComparison]::OrdinalIgnoreCase)) -or
        ($_.CommandLine -and $_.CommandLine.Contains($absolute))
    })
    if ($active.Count -ne 0) { throw 'Scratch is still referenced by an active process.' }
    Remove-Item -LiteralPath $absolute -Recurse -Force
    $summary.cleanup = 'Removed only this run: extracted product/native source and compiled executables; input game dependencies retained read-only; no active consumer'
    [IO.File]::WriteAllText($ResultPath, ($summary | ConvertTo-Json -Depth 8).Replace("`r`n", "`n") + "`n", [Text.UTF8Encoding]::new($false))
    Write-Output "CLOVER974_RESULT=$ResultPath"
    Write-Output 'CLOVER974_CLEANUP=REMOVED'
}
