#requires -Version 7.0
[CmdletBinding()]
param(
    [string]$SourceDirectory = '',
    [string]$BaselineRevision = '03d04cbc',
    [string]$OutputDirectory = (Join-Path ([IO.Path]::GetTempPath()) ('etgm1219-minecart-' + [guid]::NewGuid().ToString('N')))
)

$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
$commonGit = & git -C $project rev-parse --path-format=absolute --git-common-dir
if ($LASTEXITCODE -ne 0) { throw 'Cannot locate the main repository.' }
$repository = Split-Path -Parent $commonGit
if (!$SourceDirectory) { $SourceDirectory = Join-Path $repository 'src' }
$source = (Resolve-Path -LiteralPath $SourceDirectory).Path
$sourceFile = Join-Path $source 'EtgMultiplayerMineCart.cs'
$fixture = Join-Path $PSScriptRoot 'MineCartDeathTests.cs'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$framework = Split-Path -Parent $compiler
foreach ($path in @($sourceFile, $fixture, $compiler)) {
    if (!(Test-Path -LiteralPath $path -PathType Leaf)) { throw "Missing input: $path" }
}
$baselineCommit = & git -C $repository rev-parse --verify ($BaselineRevision + '^{commit}')
if ($LASTEXITCODE -ne 0) { throw 'BaselineRevision must resolve to an existing commit.' }
$tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\', '/')
$output = [IO.Path]::GetFullPath($OutputDirectory).TrimEnd('\', '/')
if ([IO.Path]::GetDirectoryName($output) -ine $tempRoot) { throw 'OutputDirectory must be a direct TEMP child.' }
if (Test-Path -LiteralPath $output) { throw 'OutputDirectory must be fresh.' }
$scratch = Join-Path $output 'compile'

function Assert-NoReparse([string]$Path) {
    $cursor = [IO.Path]::GetFullPath($Path)
    while ($cursor) {
        if ((Test-Path -LiteralPath $cursor) -and
            ((Get-Item -LiteralPath $cursor -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            throw "Reparse point in output ancestry: $cursor"
        }
        $cursor = [IO.Path]::GetDirectoryName($cursor)
    }
}

Assert-NoReparse $output
New-Item -ItemType Directory -Path $scratch | Out-Null
$scratchAcl = Get-Acl -LiteralPath $scratch
$scratchAcl.SetOwner([Security.Principal.WindowsIdentity]::GetCurrent().User)
Set-Acl -LiteralPath $scratch -AclObject $scratchAcl
$utf8 = [Text.UTF8Encoding]::new($false)
$log = [Collections.Generic.List[string]]::new()
$children = [Collections.Generic.List[Diagnostics.Process]]::new()
$runs = @()
$fatal = $null
$cleanup = 'PENDING'
Write-Output "MINECART_DEATH output=$output"
$log.Add("issue=1219 source=$source baseline=$baselineCommit")
$log.Add('LIMITS: Complete product members; fixture native objects and cached cart lookup. Live Tick infrastructure is recorded without authority/transport/scene effects; unexpected endpoints throw. No game, Unity, native physics, resurrection, whole-product build or WINDOW pairing. Null player cannot clean an unavailable body. Execution role is reported by caller.')

function Invoke-Child([string]$Executable, [string[]]$Arguments, [string]$LogName) {
    $start = [Diagnostics.ProcessStartInfo]::new()
    $start.FileName = $Executable
    $start.WorkingDirectory = $scratch
    $start.UseShellExecute = $false
    $start.CreateNoWindow = $true
    $start.RedirectStandardOutput = $true
    $start.RedirectStandardError = $true
    foreach ($argument in $Arguments) { $start.ArgumentList.Add($argument) }
    $child = [Diagnostics.Process]::new()
    $child.StartInfo = $start
    if (!$child.Start()) { throw "Child did not start: $LogName" }
    $children.Add($child)
    $stdout = $child.StandardOutput.ReadToEndAsync()
    $stderr = $child.StandardError.ReadToEndAsync()
    $timedOut = !$child.WaitForExit(30000)
    if ($timedOut) { $child.Kill($true); $child.WaitForExit() }
    $text = $stdout.GetAwaiter().GetResult() + $stderr.GetAwaiter().GetResult()
    [IO.File]::WriteAllText((Join-Path $output ($LogName + '.log')), $text, $utf8)
    if ($timedOut) { throw "Child timeout: $LogName" }
    return [pscustomobject]@{ exitCode = $child.ExitCode; text = $text }
}

try {
    foreach ($library in @('Microsoft.CodeAnalysis.dll', 'Microsoft.CodeAnalysis.CSharp.dll')) {
        Add-Type -Path (Join-Path $PSHOME $library)
    }
    $members = @('TickMineCart', 'ReleaseLocalCartRole', 'EnterLocalCartPin', 'PinLocalPlayerToCart',
        'TickLocalMineCartRole', 'MineCartPassengerOffset', 'LocalCartKey', 'LocalCartSlot', 'MineCartHandle',
        'MineCartRoleNone', 'MineCartRoleDriver', 'MineCartRolePassenger', 'MineCartNoDriver',
        'cartLocalRole', 'cartLocalRoleCart', 'cartLocalDriverNative', 'cartLocalDriverSince',
        'cartRiders', 'cartDrivers', 'cartAuthoritativePose', 'cartPins', 'cartStaleTables')
    foreach ($variant in @('candidate', 'baseline')) {
        if ($variant -eq 'candidate') { $text = [IO.File]::ReadAllText($sourceFile) }
        else {
            $lines = & git -C $repository show ($baselineCommit + ':src/EtgMultiplayerMineCart.cs')
            if ($LASTEXITCODE -ne 0) { throw 'Cannot read baseline product source.' }
            $text = $lines -join "`n"
        }
        $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($text)
        if (@($tree.GetDiagnostics() | Where-Object Severity -eq 'Error').Count) { throw "$variant source parse error." }
        $owners = @($tree.GetRoot().DescendantNodes() | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and
            $_.Identifier.ValueText -ceq 'EtgMultiplayerPlugin'
        })
        if ($owners.Count -ne 1) { throw "$variant product class is not unique." }
        $parts = [Collections.Generic.List[string]]::new()
        foreach ($name in $members) {
            $nodes = @($owners[0].Members | Where-Object {
                if ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) {
                    @($_.Declaration.Variables | ForEach-Object { $_.Identifier.ValueText }) -ccontains $name
                } else { $_.PSObject.Properties['Identifier'] -and $_.Identifier.ValueText -ceq $name }
            })
            if ($nodes.Count -ne 1) { throw "$variant member is missing or ambiguous: $name" }
            $parts.Add($nodes[0].ToFullString())
        }
        $generated = Join-Path $scratch ($variant + '.cs')
        [IO.File]::WriteAllText($generated, ("using System;`nusing System.Collections.Generic;`nusing UnityEngine;`nnamespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {`n" + ($parts -join "`n") + "`n} }"), $utf8)
        $executable = Join-Path $scratch ($variant + '.exe')
        $compile = Invoke-Child $compiler @('-nologo', '-noconfig', '-utf8output', '-codepage:65001', '-langversion:5',
            '-optimize-', "-r:$framework/System.dll", "-r:$framework/System.Core.dll",
            "-out:$executable", $fixture, $generated) ($variant + '.compile')
        $runtime = $null
        if ($compile.exitCode -eq 0) { $runtime = Invoke-Child $executable @() ($variant + '.run') }
        $summary = if ($runtime) { [regex]::Match($runtime.text, '(?m)^SUMMARY cases=(\d+) checks=(\d+) failures=(\d+) unexpected=(\d+)') } else { $null }
        $failedLines = if ($runtime) { @($runtime.text -split '\r?\n' | Where-Object { $_ -match '^FAIL ' }) } else { @() }
        $targetFailures = @($failedLines | Where-Object { $_ -match '^FAIL ghost-slot\d-state\d/(falling-cleared|player-exception-cleared|cart-exception-cleared)$' })
        $red = $compile.exitCode -eq 0 -and $runtime -and $runtime.exitCode -eq 1 -and $summary.Success `
            -and $summary.Groups[4].Value -eq '0' -and $targetFailures.Count -gt 0 `
            -and @($failedLines | Where-Object { $_ -notmatch '^FAIL ghost-slot\d-state\d(?:-repeat|-revived-no-role)?/(falling-cleared|player-exception-cleared|cart-exception-cleared|two-deregistrations)$' }).Count -eq 0
        foreach ($target in @('falling-cleared', 'player-exception-cleared', 'cart-exception-cleared')) {
            $red = $red -and @($targetFailures | Where-Object { $_.EndsWith('/' + $target) }).Count -gt 0
        }
        $green = $compile.exitCode -eq 0 -and $runtime -and $runtime.exitCode -eq 0 -and $summary.Success `
            -and [int]$summary.Groups[1].Value -gt 0 -and [int]$summary.Groups[2].Value -gt 0 `
            -and $summary.Groups[3].Value -eq '0' -and $summary.Groups[4].Value -eq '0'
        $runs += [pscustomobject]@{ variant = $variant; green = [bool]$green; red = [bool]$red }
        $line = "$variant compile=$($compile.exitCode) runtime=$(if ($runtime) { $runtime.exitCode } else { 'NOT_RUN' }) green=$green expectedRed=$red"
        $log.Add($line)
        Write-Output $line
        if ($summary -and $summary.Success) { $log.Add($summary.Value); Write-Output $summary.Value }
        if ($compile.exitCode -ne 0) { Write-Output $compile.text }
        if ($runtime -and !$green -and !$red) { Write-Output $runtime.text }
    }
} catch {
    $fatal = $_.Exception.Message
    $log.Add("ERROR $fatal")
} finally {
    try {
        $scratchFull = [IO.Path]::GetFullPath($scratch)
        if ([IO.Path]::GetDirectoryName($output) -ine $tempRoot -or
            $scratchFull -ine (Join-Path $output 'compile')) { throw 'Unexpected cleanup target.' }
        Assert-NoReparse $scratchFull
        if ((Get-Acl -LiteralPath $scratchFull).Owner -ine [Security.Principal.WindowsIdentity]::GetCurrent().Name) {
            throw 'Scratch owner mismatch.'
        }
        $items = @(Get-ChildItem -LiteralPath $scratchFull -Recurse -Force)
        if (@($items | Where-Object { $_.Attributes -band [IO.FileAttributes]::ReparsePoint }).Count) { throw 'Reparse descendant.' }
        if (@($items | Where-Object { $_.Extension -notin @('.cs', '.exe') }).Count) { throw 'Unexpected scratch dependency.' }
        foreach ($child in $children) { if (!$child.HasExited) { throw 'Owned child is still running.' } }
        $consumers = @(Get-CimInstance Win32_Process | Where-Object {
            ($_.ExecutablePath -and $_.ExecutablePath.StartsWith($scratchFull + '\', [StringComparison]::OrdinalIgnoreCase)) -or
            ($_.CommandLine -and $_.CommandLine.IndexOf($scratchFull, [StringComparison]::OrdinalIgnoreCase) -ge 0)
        })
        if ($consumers.Count) { throw 'Scratch has active process consumers.' }
        Remove-Item -LiteralPath $scratchFull -Recurse -Force
        $cleanup = 'REMOVED'
    } catch { $cleanup = 'BLOCKED: ' + $_.Exception.Message }
    foreach ($child in $children) { $child.Dispose() }
}
$passed = !$fatal -and $runs.Count -eq 2 -and $runs[0].green -and $runs[1].red
$log.Add("RESULT $(if ($passed) { 'PASS' } else { 'FAIL' }) cleanup=$cleanup; retained=compiler/runtime/result logs only")
[IO.File]::WriteAllLines((Join-Path $output 'result.log'), $log, $utf8)
Write-Output $log[$log.Count - 1]
Write-Output "LOG $output/result.log"
if ($fatal) { Write-Output "ERROR $fatal" }
if (!$passed -or $cleanup -ne 'REMOVED') { exit 1 }
