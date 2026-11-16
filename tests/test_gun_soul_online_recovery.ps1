param(
    [Parameter(Mandatory)][string]$SourceDirectory,
    [Parameter(Mandatory)][string]$OutputDirectory,
    [ValidateSet('none','old-result','unselected-wait','downed-retained','stale-vitals','waiting-gated','protection-baseline-lost')][string]$NegativeControl = 'none'
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'POWERSHELL_7_REQUIRED' }
$source = [IO.Path]::GetFullPath($SourceDirectory)
$output = [IO.Path]::GetFullPath($OutputDirectory).TrimEnd('\')
$temp = [IO.Path]::GetFullPath($env:TEMP).TrimEnd('\')
if ([IO.Path]::GetDirectoryName($output) -ne $temp) { throw 'OUTPUT_NOT_TEMP_CHILD' }
if (Test-Path -LiteralPath $output) { throw 'OUTPUT_NOT_FRESH' }
$fixture = Join-Path $PSScriptRoot 'GunSoulOnlineRecoveryTests.cs'
$worldSource = Join-Path $source 'src/EtgMultiplayerGunSoulWorldRecovery.cs'
$recoverySource = Join-Path $source 'src/EtgMultiplayerGunSoulRecovery.cs'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
foreach ($path in @($fixture,$worldSource,$recoverySource,$compiler)) {
    if (-not (Test-Path -LiteralPath $path -PathType Leaf)) { throw "INPUT_MISSING: $path" }
}
Write-Output "GUN_SOUL_ONLINE_OUTPUT=$output"
[void](New-Item -ItemType Directory -Path $output)
$owner = (Get-Acl -LiteralPath $output).Owner
$memberPath = Join-Path $output 'ProductMembers.cs'
$mutationPath = Join-Path $output 'ProductMutation.cs'
$executable = Join-Path $output 'GunSoulOnlineRecoveryTests.exe'
$result = [ordered]@{ sourceDirectory=$source; negativeControl=$NegativeControl; mutations=0
    compileExit=$null; testExit=$null; checks=0; failures=0; nativeUnityExecution=$false
    failure=$null; cleanup='NOT_RUN'; extracted=@() }
try {
    foreach ($name in @('Microsoft.CodeAnalysis.dll','Microsoft.CodeAnalysis.CSharp.dll')) { Add-Type -Path (Join-Path $PSHOME $name) }
    function Read-Member([string]$path, [string]$name) {
        $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($path))
        $classes = @($tree.GetRoot().DescendantNodes() | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and
            $_.Identifier.ValueText -eq 'EtgMultiplayerPlugin' })
        if ($classes.Count -ne 1) { throw "CLASS_SHAPE: $path" }
        $members = @($classes[0].Members | Where-Object {
            ($_.PSObject.Properties['Identifier'] -and $_.Identifier.ValueText -ceq $name) -or
            ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and
                $_.Declaration.Variables.Identifier.ValueText -ccontains $name) })
        if ($members.Count -ne 1) { throw "MEMBER_SHAPE: $path $name ($($members.Count))" }
        $result.extracted += $name
        return $members[0].ToFullString()
    }
    $members = [Collections.Generic.List[string]]::new()
    $members.Add((Read-Member $worldSource 'TickGunSoulOnlineRecovery'))
    $members.Add((Read-Member $worldSource 'CompleteGunSoulWorldRecovery'))
    $members.Add((Read-Member (Join-Path $source 'src/EtgMultiplayerReconnect.cs') 'ProtectForRecovery'))
    $members.Add((Read-Member (Join-Path $source 'src/EtgMultiplayerReconnect.cs') 'ReleaseRecoveryProtection'))
    $members.Add((Read-Member (Join-Path $source 'src/EtgMultiplayerGunSoulReset.cs') 'HandleGunSoulAck'))
    [IO.File]::WriteAllText($mutationPath, $members[0], [Text.UTF8Encoding]::new($false))
    if ($NegativeControl -ne 'none') {
        $text = $members[0]
        $changes = @{
            'old-result' = @('if (latest != ownResult)', 'if (!revivalPending && (ownResult == null || latest.sequence > ownResult.sequence))', 'later result in own completion tick determines final position')
            'unselected-wait' = @('bool revivalPending = ownResult != null;', 'bool revivalPending = localGunSoulWaiting; if (revivalPending && ownResult == null) return;', 'unselected waiting player completes world recovery without resurrection')
            'downed-retained' = @('localDowned = false;', 'localDowned = true;', 'completed own revival is not made ghost by later result')
            'stale-vitals' = @('localVitals.flags = (byte)(player.IsFalling ? 2 : 0);', 'localVitals.flags = 61;', 'completed revival publishes native vitals without dead eligibility flags')
            'waiting-gated' = @('bool revivalPending = ownResult != null;', 'bool revivalPending = localGunSoulWaiting && ownResult != null;', 'unconsumed own result revives even after local waiting was cleared')
            'protection-baseline-lost' = @('recoverySavedPreventDamage = coopSavedPreventDamage;', 'recoverySavedPreventDamage = true;', 'matching phase3 receipt releases original damage and input protection')
        }
        $change = $changes[$NegativeControl]
        $needle = $change[0]
        $result.mutations = ([regex]::Matches($text, [regex]::Escape($needle))).Count
        if ($result.mutations -ne 1) { throw 'MUTATION_SHAPE' }
        $mutated = $text.Replace($needle, $change[1])
        [IO.File]::WriteAllText($mutationPath, $mutated, [Text.UTF8Encoding]::new($false))
        $members[0] = [IO.File]::ReadAllText($mutationPath)
    }
    [IO.File]::WriteAllText($memberPath,
        "using System; using System.Collections; using System.Collections.Generic; using System.Reflection; using Dungeonator; using UnityEngine;`n" +
        "namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {`n$($members -join "`n")`n} }",
        [Text.UTF8Encoding]::new($false))
    $inputs = @($fixture,$memberPath)
    $references = @(
        ("-r:" + (Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/System.dll')),
        ("-r:" + (Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/System.Core.dll')))
    $compile = @(& $compiler -nologo -noconfig -utf8output -codepage:65001 -langversion:5 @references "-out:$executable" @inputs 2>&1)
    $result.compileExit = $LASTEXITCODE
    $compile | Set-Content -LiteralPath (Join-Path $output 'compile.log') -Encoding utf8NoBOM
    if ($result.compileExit -ne 0) { throw 'CLR_COMPILE_FAILED_NOT_BEHAVIOR_EVIDENCE' }
    $run = @(& $executable 2>&1)
    $result.testExit = $LASTEXITCODE
    $run | Set-Content -LiteralPath (Join-Path $output 'test.log') -Encoding utf8NoBOM
    $summary = [regex]::Match(($run -join "`n"), 'SUMMARY cases=(\d+) checks=(\d+) failures=(\d+) nativeUnityExecution=false')
    if (-not $summary.Success) { throw 'CLR_SUMMARY_MISSING' }
    $result.cases = [int]$summary.Groups[1].Value
    $result.checks = [int]$summary.Groups[2].Value
    $result.failures = [int]$summary.Groups[3].Value
    if ($result.cases -ne 8 -or $result.checks -ne 18 -or ($run -match '^FAIL harness:')) { throw 'CLR_CASES_INCOMPLETE' }
    if ($NegativeControl -eq 'none') {
        if ($result.testExit -ne 0 -or $result.failures -ne 0) { throw 'CLR_BEHAVIOR_FAILED' }
    } else {
        if ($result.testExit -ne 1 -or $result.failures -eq 0 -or
            -not ($run -contains ('FAIL ' + $change[2]))) {
            throw 'NEGATIVE_CONTROL_NOT_BEHAVIOR_FAILURE'
        }
    }
} catch { $result.failure = $_.Exception.Message; throw }
finally {
    try {
        if ((Get-Acl -LiteralPath $output).Owner -ne $owner) { throw 'OUTPUT_OWNER_CHANGED' }
        $cursor = $output
        while ($cursor) {
            if ((Get-Item -LiteralPath $cursor -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) {
                throw 'OUTPUT_REPARSE_ANCESTOR'
            }
            $cursor = [IO.Path]::GetDirectoryName($cursor)
        }
        $consumers = @(Get-CimInstance Win32_Process -ErrorAction Stop | Where-Object {
            $_.ProcessId -ne $PID -and $_.CommandLine -and
            $_.CommandLine.IndexOf($output, [StringComparison]::OrdinalIgnoreCase) -ge 0 })
        if ($consumers.Count) { throw 'OUTPUT_HAS_LIVE_CONSUMER' }
        foreach ($path in @($memberPath,$mutationPath,$executable)) {
            if ([IO.Path]::GetDirectoryName([IO.Path]::GetFullPath($path)) -ne $output) {
                throw 'SCRATCH_OUTSIDE_OUTPUT'
            }
            if (Test-Path -LiteralPath $path) { Remove-Item -LiteralPath $path -Force }
        }
        $result.cleanup = 'DELETED_SCRATCH_LIGHT_EVIDENCE_RETAINED'
    } catch { $result.cleanup = 'BLOCKED: ' + $_.Exception.Message; throw }
    finally {
        [IO.File]::WriteAllText((Join-Path $output 'result.json'),
            ($result | ConvertTo-Json -Depth 5), [Text.UTF8Encoding]::new($false))
    }
}
