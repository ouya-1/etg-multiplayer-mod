param(
    [Parameter(Mandatory = $true)][string]$SourceRoot,
    [string]$OriginalRef = 'fa921829fae1da5fa02beca6c9cdc3d59030a2c6'
)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

# Invoke with the designated PowerShell 7 -NoProfile, outer timeout 120000ms.
# Each compiler/executable child has a 30000ms timeout. No native or product build.
# Positive and negative use this one fixture. Negative sources are real git show
# fa921829, not edited text; compilation failure never counts as the negative red.
$SourceRoot = [IO.Path]::GetFullPath($SourceRoot)
$fixture = Join-Path $PSScriptRoot 'GoopRefusedInstallTests.cs'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not [IO.File]::Exists($compiler)) { throw "C# 5 compiler unavailable: $compiler" }
$originalCommit = & git -C $SourceRoot rev-parse --verify "$OriginalRef^{commit}"
if ($LASTEXITCODE -ne 0) { throw "OriginalRef unavailable: $OriginalRef" }
$originalCommit = ($originalCommit -join '').Trim()
$currentCommit = & git -C $SourceRoot rev-parse HEAD
if ($LASTEXITCODE -ne 0) { throw 'SourceRoot is not the candidate git worktree' }
$currentCommit = ($currentCommit -join '').Trim()
$tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath())
$output = Join-Path $tempRoot ('etgm-goop852-' + [Guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($output)
Write-Output "OUTPUT=$output"
$generated = [Collections.Generic.List[string]]::new()
$children = [Collections.Generic.List[Diagnostics.Process]]::new()
$results = [Collections.Generic.List[object]]::new()
$utf8 = [Text.UTF8Encoding]::new($false)
$cleanup = 'not-run'
$status = 'blocked'
$exitCode = 1

function Get-Member([string]$Source, [string]$Signature) {
    $start = $Source.IndexOf($Signature, [StringComparison]::Ordinal)
    if ($start -lt 0 -or $Source.IndexOf($Signature, $start + $Signature.Length,
        [StringComparison]::Ordinal) -ge 0) { throw "Missing/ambiguous member: $Signature" }
    # Brace tokens ignore comments, normal/verbatim strings and character literals.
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
function Get-Fields([string[]]$Sources, [string]$UsedBy) {
    # Include actual field declarations referenced by the slices/fixture and their
    # declaration dependencies (array-size constants etc.), without copying state logic.
    $declarations = [Collections.Generic.List[object]]::new()
    foreach ($source in $Sources) {
        foreach ($match in [regex]::Matches($source,
            '(?m)^[ \t]*private[ \t]+[^;{}\r\n]*(?:\r?\n[ \t]+[^;{}\r\n]*)*;[ \t]*\r?$')) {
            $field = [regex]::Match($match.Value,
                '^\s*private\s+(?:(?:const|static|readonly)\s+)*(?:[\w.]+(?:<[^\r\n;=]+>)?(?:\[\])?)\s+(?<names>\w+(?:\s*,\s*\w+)*)\s*(?:=[\s\S]*)?;\s*$')
            if ($field.Success) {
                $declarations.Add([pscustomobject]@{ text = $match.Value;
                    names = @($field.Groups['names'].Value -split '\s*,\s*') })
            }
        }
    }
    $selected = [Collections.Generic.List[string]]::new()
    do {
        $added = $false
        foreach ($declaration in $declarations) {
            if ($selected.Contains($declaration.text)) { continue }
            foreach ($name in $declaration.names) {
                if ([regex]::IsMatch($UsedBy, '\b' + [regex]::Escape($name) + '\b')) {
                    $selected.Add($declaration.text)
                    $UsedBy += "`n" + $declaration.text
                    $added = $true
                    break
                }
            }
        }
    } while ($added)
    return $selected.ToArray()
}
function Write-Generated([string]$Path, [string]$Text) {
    [IO.File]::WriteAllText($Path, $Text, $utf8)
    $generated.Add($Path)
}
function Run-Child([string]$File, [string[]]$Arguments, [string]$Name) {
    $stdout = Join-Path $output ($Name + '.stdout.log')
    $stderr = Join-Path $output ($Name + '.stderr.log')
    $options = @{ FilePath = $File; PassThru = $true; WorkingDirectory = $output;
        RedirectStandardOutput = $stdout; RedirectStandardError = $stderr }
    if ($Arguments.Count -gt 0) { $options.ArgumentList = $Arguments }
    $process = Start-Process @options
    $children.Add($process)
    if (-not $process.WaitForExit(30000)) {
        Stop-Process -Id $process.Id -Force -Confirm:$false
        $process.WaitForExit()
        throw "Child timeout after 30000ms: $Name"
    }
    $process.WaitForExit()
    return [pscustomobject]@{ name = $Name; file = $File; arguments = @($Arguments);
        timeoutMs = 30000; exitCode = $process.ExitCode; stdout = $stdout; stderr = $stderr }
}

try {
    $names = @('EtgMultiplayerGoop.cs', 'EtgMultiplayerGoopBaseline.cs',
        'EtgMultiplayerGoopWire.cs', 'EtgMultiplayerProtocol.cs',
        'EtgMultiplayerReliableStream.cs', 'EtgMultiplayerTransport.cs')
    $goopMethods = @('private void NoteGoopDefinitionNeed()', 'private byte GoopDefinitionWant()',
        'private void TickGoopRequest()', 'private bool GoopBaselineWantAllowed(float now)',
        'private void RequestGoopBaseline(string reason)', 'private void PublishGoopBaselineCut(ulong opCut)',
        'private ulong MinGoopUnresolved()', 'private void RequestGoopReplay(string reason)',
        'private void TickGoopRepair()', 'private uint GoopCut()')
    $baselineMembers = @('private sealed class GoopBaselineChunk', 'private static class GoopBaselineBudgetMath',
        'private void GoopBaselineReportStep()', 'private void TickGoopBaselineInstall()',
        'private void TickGoopBaselineWatchdog()', 'private void HandleGoopBaselineBegin(byte[] packet)',
        'private void AbandonGoopBaselineAssembly()', 'private void ResetGoopBaselineInstallLedger()',
        'private void MarkGoopBaselineVerified(uint baselineId)', 'private void GoopBaselineReleaseClaim()',
        'private void GoopBaselineResetCommit()')
    $fixtureText = [IO.File]::ReadAllText($fixture)
    foreach ($mode in @('current', 'original')) {
        $source = @{}
        foreach ($name in $names) {
            if ($mode -eq 'current') {
                $source[$name] = [IO.File]::ReadAllText((Join-Path $SourceRoot ('src\' + $name)))
            } else {
                $lines = & git -C $SourceRoot show ($originalCommit + ':src/' + $name)
                if ($LASTEXITCODE -ne 0) { throw "git show failed: $name" }
                $source[$name] = $lines -join "`n"
            }
            Write-Generated (Join-Path $output ($mode + '.input.' + $name)) $source[$name]
        }
        $members = [Collections.Generic.List[string]]::new()
        foreach ($signature in $goopMethods) { $members.Add((Get-Member $source['EtgMultiplayerGoop.cs'] $signature)) }
        if ($source['EtgMultiplayerGoop.cs'].Contains('private struct PendingGoopOp')) {
            $members.Add((Get-Member $source['EtgMultiplayerGoop.cs'] 'private struct PendingGoopOp'))
        }
        foreach ($signature in $baselineMembers) { $members.Add((Get-Member $source['EtgMultiplayerGoopBaseline.cs'] $signature)) }
        $fieldSources = @($source['EtgMultiplayerGoop.cs'], $source['EtgMultiplayerGoopBaseline.cs'])
        if ($mode -eq 'current' -and (Test-Path -LiteralPath (Join-Path $SourceRoot 'src/EtgMultiplayerGoopCausality.cs'))) {
            $causality = [IO.File]::ReadAllText((Join-Path $SourceRoot 'src/EtgMultiplayerGoopCausality.cs'))
            $members.Add((Get-Member $causality 'private struct GoopCellCreation'))
            $fieldSources += $causality
        }
        $usedBy = ($members -join "`n") + "`n" + $fixtureText
        $fields = @(Get-Fields -Sources $fieldSources -UsedBy $usedBy)
        $slice = "using System; using System.Collections.Generic; using UnityEngine;`n" +
            "namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {`n" +
            ($fields -join "`n") + "`n" + ($members -join "`n") + "`n} }"
        $slicePath = Join-Path $output ($mode + '.slice.cs')
        Write-Generated $slicePath $slice
        $fixturePath = Join-Path $output ($mode + '.fixture.cs')
        Write-Generated $fixturePath $fixtureText
        $exe = Join-Path $output ($mode + '.exe')
        $generated.Add($exe)
        $arguments = @('/nologo', '/noconfig', '/utf8output', '/codepage:65001', '/langversion:5',
            '/target:exe', '/r:System.dll', '/r:System.Core.dll', ('/out:"' + $exe + '"'),
            ('"' + $fixturePath + '"'), ('"' + $slicePath + '"'))
        foreach ($name in @('EtgMultiplayerGoopWire.cs', 'EtgMultiplayerProtocol.cs',
            'EtgMultiplayerReliableStream.cs', 'EtgMultiplayerTransport.cs')) {
            $arguments += '"' + (Join-Path $output ($mode + '.input.' + $name)) + '"'
        }
        $compile = Run-Child $compiler $arguments ($mode + '.compile')
        $results.Add($compile)
        if ($compile.exitCode -eq 0) {
            $results.Add((Run-Child $exe @() ($mode + '.run')))
        }
    }
    $currentCompile = @($results | Where-Object name -eq 'current.compile')
    $originalCompile = @($results | Where-Object name -eq 'original.compile')
    $currentRun = @($results | Where-Object name -eq 'current.run')
    $originalRun = @($results | Where-Object name -eq 'original.run')
    $compiled = $currentCompile.Count -eq 1 -and $currentCompile[0].exitCode -eq 0 -and
        $originalCompile.Count -eq 1 -and $originalCompile[0].exitCode -eq 0
    $currentPassed = $compiled -and $currentRun.Count -eq 1 -and $currentRun[0].exitCode -eq 0
    $originalFailed = $compiled -and $originalRun.Count -eq 1 -and $originalRun[0].exitCode -eq 1
    if ($originalFailed) {
        $originalFailed = [IO.File]::ReadAllText($originalRun[0].stdout).Contains(
            'FAIL refused-install-repair-sends-baseline')
    }
    if (-not $compiled) { $status = 'blocked' }
    elseif ($currentPassed -and $originalFailed) { $status = 'passed'; $exitCode = 0 }
    else { $status = 'failed' }
} catch {
    [IO.File]::WriteAllText((Join-Path $output 'runner.stderr.log'), $_.ToString(), $utf8)
    $status = 'blocked'
} finally {
    # Only this invocation's generated source copies and executables are disposable.
    # Preserve raw/result. Never touch local/build/formal/decompiled or actual inputs.
    try {
        foreach ($child in $children) {
            if (-not $child.HasExited) {
                Stop-Process -Id $child.Id -Force -Confirm:$false
                $child.WaitForExit()
            }
            if (-not $child.HasExited) { throw 'Cleanup blocked: owned child not terminal' }
        }
        $cursor = [IO.DirectoryInfo]::new($output)
        while ($null -ne $cursor) {
            if (($cursor.Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0) {
                throw "Cleanup blocked by reparse ancestor: $($cursor.FullName)"
            }
            $cursor = $cursor.Parent
        }
        if ([IO.Path]::GetDirectoryName($output).TrimEnd('\') -ne $tempRoot.TrimEnd('\') -or
            -not [IO.Path]::GetFileName($output).StartsWith('etgm-goop852-')) {
            throw 'Cleanup output ownership/path mismatch'
        }
        $identity = [Security.Principal.WindowsIdentity]::GetCurrent()
        $owner = (Get-Acl -LiteralPath $output).Owner
        if ($owner -ne $identity.Name -and $owner -ne $identity.User.Value) {
            throw 'Cleanup blocked by output ACL owner mismatch'
        }
        $users = @(Get-CimInstance Win32_Process | Where-Object {
            ($_.ExecutablePath -and $_.ExecutablePath.StartsWith($output + '\', [StringComparison]::OrdinalIgnoreCase)) -or
            ($_.CommandLine -and $_.CommandLine.Contains($output))
        })
        if ($users.Count -gt 0) { throw 'Cleanup blocked by live output consumer' }
        foreach ($path in $generated) {
            if ([IO.Path]::GetDirectoryName([IO.Path]::GetFullPath($path)) -ne $output) {
                throw "Cleanup path not owned: $path"
            }
            if ([IO.File]::Exists($path)) {
                if (([IO.File]::GetAttributes($path) -band [IO.FileAttributes]::ReparsePoint) -ne 0) {
                    throw "Cleanup leaf is a reparse point: $path"
                }
                $leafOwner = (Get-Acl -LiteralPath $path).Owner
                if ($leafOwner -ne $identity.Name -and $leafOwner -ne $identity.User.Value) {
                    throw "Cleanup leaf ACL owner mismatch: $path"
                }
            }
        }
        foreach ($path in $generated) {
            if ([IO.File]::Exists($path)) { Remove-Item -LiteralPath $path -Force -Confirm:$false }
        }
        $cleanup = 'removed invocation-owned generated source copies/executables; retained raw logs/result'
    } catch {
        $cleanup = 'blocked: ' + $_.ToString()
        $status = 'blocked'
        $exitCode = 1
    }
    $record = [ordered]@{ sourceRoot = $SourceRoot; baselineHead = $currentCommit;
        currentInput = 'actual SourceRoot/src and this same fixture, including staged candidate edits';
        originalInput = 'git show full real baseline source files'; originalRef = $originalCommit;
        fixture = $fixture; status = $status; commands = @($results); cleanup = $cleanup;
        boundary = 'native report input/queue, Unity, definition fingerprint/catalog, SendWorldPacket/SDK and diagnostics are explicit stubs; full Wire/Protocol/ReliableStream/Transport and real state transitions';
        notRun = @('complete product compile', 'full ClearGoopState/floor-change dispatcher',
            'host delivery', 'native write/coverage/frequency', 'Unity/Steam/pixels') }
    [IO.File]::WriteAllText((Join-Path $output 'result.json'), ($record | ConvertTo-Json -Depth 6), $utf8)
    Write-Output ($record | ConvertTo-Json -Depth 6)
}
exit $exitCode
