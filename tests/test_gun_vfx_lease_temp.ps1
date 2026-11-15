#requires -Version 7.0
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Out,
    [string]$ParserDirectory = $PSHOME,
    [string]$CoreDirectory = 'C:/Program Files (x86)/Steam/steamapps/common/Enter the Gungeon/BepInEx/core',
    [ValidateRange(1, 60)][int]$TimeoutSeconds = 60
)

$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $false
$project = [IO.Path]::GetFullPath((Split-Path -Parent $PSScriptRoot))
$tempRoot = [IO.Path]::GetFullPath($env:TEMP).TrimEnd('\')
if (-not [IO.Path]::IsPathFullyQualified($Out)) { throw 'Output must be an absolute path.' }
$Out = [IO.Path]::GetFullPath($Out).TrimEnd('\')
if ([IO.Path]::GetDirectoryName($Out) -ine $tempRoot -or (Test-Path -LiteralPath $Out)) {
    throw 'Output must be a fresh direct child of TEMP.'
}
function Assert-PlainAncestors([string]$Path) {
    $ancestor = [IO.DirectoryInfo]::new($Path)
    while ($null -ne $ancestor) {
        if ($ancestor.Exists -and ($ancestor.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            throw "Reparse ancestor: $($ancestor.FullName)"
        }
        $ancestor = $ancestor.Parent
    }
}
Assert-PlainAncestors $Out
$null = New-Item -ItemType Directory -Path $Out
$outputOwner = (Get-Acl -LiteralPath $Out).GetOwner([Security.Principal.SecurityIdentifier]).Value
$generated = [Collections.Generic.List[string]]::new()
$spans = [Collections.Generic.List[object]]::new()
$result = [ordered]@{
    issue = 1028
    status = 'INCOMPLETE'
    sourceDirectory = $project
    sourceHead = $null
    sourceMode = 'CURRENT_WORKTREE_FILES'
    baselineCommit = $null
    native = $false
    window = 'NOT_USED'
    boundary = 'Complete product installation, capture, lease, retirement and gun-disposal members. Real Harmony patches CLR SpawnManager/PrefabPool models; tests never call the retirement hooks directly. Pool broadcasts, FIFO, activation, killer completion, Unity objects and spawn-scope setup are modeled. No Unity/game assembly execution, pixels, full plugin compilation or native performance claim.'
    commands = @()
    suites = @()
    cleanup = 'NOT_ATTEMPTED'
}
$exitCode = 1
$allCases = @('manager-return-ends-membership', 'manager-reborrow-other-slot', 'explicit-pool-reborrow',
    'direct-pool-reborrow', 'fifo-reborrow', 'native-unowned-reborrow', 'same-slot-reborrow',
    'unpooled-return-ends-membership', 'live-retirement-control', 'capacity-eviction-control',
    'session-clear-control', 'unowned-return-control')
$baselineAssertions = [ordered]@{
    'manager-return-ends-membership' = 'return broadcast still saw the old lease'
    'manager-reborrow-other-slot' = 'old slot retired the new slot effect'
    'explicit-pool-reborrow' = 'explicit-pool return kept old ownership'
    'direct-pool-reborrow' = 'direct-pool return kept old ownership'
    'fifo-reborrow' = 'FIFO reuse kept old ownership'
    'native-unowned-reborrow' = 'session clear retired the native consumer effect'
    'same-slot-reborrow' = 'same-slot reborrow duplicated membership'
    'unpooled-return-ends-membership' = 'unpooled return kept old membership'
}

function Read-Product([string]$Revision) {
    if ($Revision) {
        $lines = & git -C $project show ($Revision + ':src/EtgMultiplayerWeapons.cs')
        if ($LASTEXITCODE -ne 0) { throw 'Cannot read the baseline product.' }
        return $lines -join "`n"
    }
    return [IO.File]::ReadAllText((Join-Path $project 'src/EtgMultiplayerWeapons.cs'))
}

function Write-ProductSlice([string]$Control, [string]$Text) {
    $root = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($Text).GetRoot()
    $members = @($root.DescendantNodes() | Where-Object { $_.Parent.Identifier.ValueText -ceq 'EtgMultiplayerPlugin' })
    $required = @('RemoteGunVisual', 'RemoteGunVfxLease', 'GunVfxSpawnScope', 'GunVfxLeaseCapacity',
        'GunVisualCacheCapacity', 'gunVfxSpawnScope', 'remoteGunVfxLeases', 'InstallGunPresentationHooks',
        'CaptureGunVfxSpawned', 'GunVfxPoolHasPrefab', 'RemoteGunVfxLeaseFor', 'RetireRemoteGunVfx',
        'RetireGunVfxLease', 'DespawnGunVfx', 'DisposeRemoteGunVisual', 'DisposeAllRemoteGunVisuals')
    $optional = @('remoteGunVfxOwners', 'EndGunVfxLease', 'GunVfxPooledDespawned')
    $pieces = [Collections.Generic.List[string]]::new()
    $pieces.Add('using System; using System.Collections.Generic; using HarmonyLib; using UnityEngine; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {')
    foreach ($name in $required + $optional) {
        $nodes = @($members | Where-Object {
            if ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) {
                return $_.Declaration.Variables.Identifier.ValueText -ccontains $name
            }
            return $_.Identifier.ValueText -ceq $name
        })
        if ($nodes.Count -eq 0 -and $optional -contains $name) { continue }
        if ($nodes.Count -ne 1) { throw "Expected exactly one product member: $Control/$name" }
        $node = $nodes[0]
        $pieces.Add($Text.Substring($node.Span.Start, $node.Span.Length))
        $spans.Add([ordered]@{control=$Control;file='src/EtgMultiplayerWeapons.cs';member=$name;
            line=$node.GetLocation().GetLineSpan().StartLinePosition.Line + 1})
    }
    $pieces.Add('} }')
    $path = Join-Path $Out "$Control-product.cs"
    $generated.Add($path)
    [IO.File]::WriteAllText($path, ($pieces -join "`n"), [Text.UTF8Encoding]::new($false))
    return $path
}

function Invoke-Recorded([string]$Name, [string]$Program, [string[]]$Arguments) {
    $start = [Diagnostics.ProcessStartInfo]::new()
    $start.FileName = $Program
    $start.WorkingDirectory = $Out
    $start.UseShellExecute = $false
    $start.CreateNoWindow = $true
    $start.RedirectStandardOutput = $true
    $start.RedirectStandardError = $true
    $start.StandardOutputEncoding = [Text.Encoding]::UTF8
    $start.StandardErrorEncoding = [Text.Encoding]::UTF8
    foreach ($argument in $Arguments) { $start.ArgumentList.Add($argument) }
    $process = [Diagnostics.Process]::new()
    $process.StartInfo = $start
    try {
        if (-not $process.Start()) { throw "$Name did not start." }
        $stdout = $process.StandardOutput.ReadToEndAsync()
        $stderr = $process.StandardError.ReadToEndAsync()
        $timedOut = -not $process.WaitForExit($TimeoutSeconds * 1000)
        if ($timedOut) { $process.Kill($true); $process.WaitForExit() }
        $commandExit = $process.ExitCode
        $outputPath = Join-Path $Out "$Name.stdout.log"
        $errorPath = Join-Path $Out "$Name.stderr.log"
        [IO.File]::WriteAllText($outputPath, $stdout.GetAwaiter().GetResult())
        [IO.File]::WriteAllText($errorPath, $stderr.GetAwaiter().GetResult())
    } finally { $process.Dispose() }
    $record = [pscustomobject]@{name=$Name;program=$Program;arguments=$Arguments;exitCode=$commandExit;
        timedOut=$timedOut;stdout=$outputPath;stderr=$errorPath}
    $result.commands += $record
    Write-Host "$Name exit=$commandExit timedOut=$timedOut"
    if ($timedOut) { throw "$Name timed out; not a product negative control." }
    return $record
}

try {
    $result.sourceHead = & git -C $project rev-parse --verify HEAD
    if ($LASTEXITCODE -ne 0) { throw 'Cannot resolve candidate HEAD.' }
    $result.baselineCommit = & git -C $project rev-parse --verify 'a1bf5cd9^{commit}'
    if ($LASTEXITCODE -ne 0) { throw 'Cannot resolve baseline a1bf5cd9.' }
    foreach ($name in @('Microsoft.CodeAnalysis.dll', 'Microsoft.CodeAnalysis.CSharp.dll')) {
        Add-Type -Path (Join-Path $ParserDirectory $name)
    }
    foreach ($name in @('0Harmony.dll', 'Mono.Cecil.dll', 'MonoMod.RuntimeDetour.dll', 'MonoMod.Utils.dll')) {
        $path = Join-Path $Out $name
        $generated.Add($path)
        Copy-Item -LiteralPath (Join-Path $CoreDirectory $name) -Destination $path
    }
    $fixture = Join-Path $Out 'GunVfxLeaseTests.cs'
    $generated.Add($fixture)
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'GunVfxLeaseTests.cs') -Destination $fixture
    $framework = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319'
    foreach ($control in @('candidate', 'baseline')) {
        $revision = if ($control -eq 'baseline') { $result.baselineCommit } else { '' }
        $source = Write-ProductSlice $control (Read-Product $revision)
        $exe = Join-Path $Out "$control.exe"
        $generated.Add($exe)
        $arguments = @('/nologo', '/noconfig', '/utf8output', '/codepage:65001', '/langversion:5', '/optimize-',
            '/main:GunVfxLeaseTests', "/out:$exe", "/reference:$(Join-Path $framework 'System.dll')",
            "/reference:$(Join-Path $framework 'System.Core.dll')", "/reference:$(Join-Path $Out '0Harmony.dll')",
            $source, $fixture)
        $compile = Invoke-Recorded "$control-compile" (Join-Path $framework 'csc.exe') $arguments
        if ($compile.exitCode -ne 0) { throw "$control compilation failed; not a product negative control." }
        $run = Invoke-Recorded "$control-test" $exe @()
        $lines = @(Get-Content -LiteralPath $run.stdout)
        $summary = @($lines | Where-Object { $_ -match '^GUN_VFX_LEASE ' })
        if ($summary.Count -ne 1) { throw "$control did not finish its fixture." }
        $match = [regex]::Match($summary[0], '^GUN_VFX_LEASE cases=(\d+) failures=(\d+) errors=(\d+) native=false harmony=true$')
        if (-not $match.Success) { throw "$control has an invalid summary." }
        $outcomes = @($lines | Where-Object { $_ -match '^(PASS|FAIL|ERROR) ' })
        $actualCases = @($outcomes | ForEach-Object { ($_ -split ' ', 3)[1] })
        $failures = [ordered]@{}
        foreach ($line in $outcomes | Where-Object { $_ -match '^FAIL ' }) {
            $failure = [regex]::Match($line, '^FAIL ([a-z0-9-]+) \| (.+)$')
            if (-not $failure.Success) { throw "$control has an invalid failure record." }
            $failures[$failure.Groups[1].Value] = $failure.Groups[2].Value
        }
        $errors = @($outcomes | Where-Object { $_ -match '^ERROR ' })
        $expected = if ($control -eq 'baseline') { $baselineAssertions } else { [ordered]@{} }
        $result.suites += [ordered]@{control=$control;exitCode=$run.exitCode;cases=[int]$match.Groups[1].Value;
            failures=$failures;errors=$errors;expectedAssertions=$expected}
        if ([int]$match.Groups[1].Value -ne $allCases.Count -or $outcomes.Count -ne $allCases.Count -or
            @(Compare-Object ($allCases | Sort-Object) ($actualCases | Sort-Object)).Count -ne 0 -or
            [int]$match.Groups[2].Value -ne $failures.Count -or [int]$match.Groups[3].Value -ne $errors.Count) {
            throw "$control did not execute the complete case set."
        }
        if ($errors.Count -ne 0) { throw "$control runtime errors are not behavioral negative controls." }
        $expectedExit = if ($expected.Count) { 1 } else { 0 }
        if ($run.exitCode -ne $expectedExit -or $failures.Count -ne $expected.Count) {
            throw "$control did not produce the expected behavioral result."
        }
        foreach ($name in $expected.Keys) {
            if ($failures[$name] -cne $expected[$name]) { throw "$control failed at the wrong assertion: $name" }
        }
    }
    $result.status = 'PASS_OFFLINE_CANDIDATE_AND_BASELINE_NEGATIVE'
    $exitCode = 0
} catch {
    $result.status = 'FAIL_EXECUTION_OR_VALIDATION'
    $result.error = $_.Exception.Message
} finally {
    $canWriteResult = $false
    try {
        if ([IO.Path]::GetDirectoryName([IO.Path]::GetFullPath($Out)) -ine $tempRoot) {
            throw 'Cleanup is outside the owned TEMP child.'
        }
        Assert-PlainAncestors $Out
        $outputItem = Get-Item -LiteralPath $Out -Force
        if (-not $outputItem.PSIsContainer -or
            (Get-Acl -LiteralPath $Out).GetOwner([Security.Principal.SecurityIdentifier]).Value -cne $outputOwner) {
            throw 'Output ownership changed.'
        }
        $canWriteResult = $true
        $live = @(Get-CimInstance Win32_Process | Where-Object {
            $candidateProcess = $_
            $usesOutput = $candidateProcess.ExecutablePath -and
                $candidateProcess.ExecutablePath.StartsWith($Out + '\', [StringComparison]::OrdinalIgnoreCase)
            if (-not $usesOutput -and $candidateProcess.CommandLine) {
                foreach ($path in $generated) {
                    if ($candidateProcess.CommandLine.IndexOf($path, [StringComparison]::OrdinalIgnoreCase) -ge 0) {
                        $usesOutput = $true
                        break
                    }
                }
            }
            $candidateProcess.ProcessId -ne $PID -and $usesOutput
        })
        if ($live.Count -ne 0) { throw 'Generated output still has a live consumer.' }
        $removable = [Collections.Generic.List[string]]::new()
        foreach ($path in $generated) {
            $resolved = [IO.Path]::GetFullPath($path)
            if ([IO.Path]::GetDirectoryName($resolved) -ine $Out) { throw 'Cleanup path escapes owned output.' }
            if (-not (Test-Path -LiteralPath $resolved)) { continue }
            $item = Get-Item -LiteralPath $resolved -Force
            if ($item.PSIsContainer -or ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) -or
                (Get-Acl -LiteralPath $resolved).GetOwner([Security.Principal.SecurityIdentifier]).Value -cne $outputOwner) {
                throw 'Generated file type or ownership changed.'
            }
            $removable.Add($resolved)
        }
        foreach ($path in $removable) { Remove-Item -LiteralPath $path }
        $result.cleanup = 'REMOVED_GENERATED_SOURCES_EXECUTABLES_AND_COPIED_DLLS; RETAINED_LOGS_SPANS_RESULT'
    } catch {
        $result.cleanup = 'BLOCKED: ' + $_.Exception.Message
        $exitCode = 1
    }
    if ($canWriteResult) {
        try {
            foreach ($name in @('spans.json', 'result.json')) {
                if (Test-Path -LiteralPath (Join-Path $Out $name)) { throw 'Evidence path unexpectedly exists.' }
            }
            $spans | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $Out 'spans.json') -Encoding utf8NoBOM
            $result | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $Out 'result.json') -Encoding utf8NoBOM
        } catch { $result.evidenceWrite = 'BLOCKED: ' + $_.Exception.Message; $exitCode = 1 }
    } else { $result.evidenceWrite = 'BLOCKED: output ownership could not be verified.'; $exitCode = 1 }
    $result | ConvertTo-Json -Depth 8
}
exit $exitCode
