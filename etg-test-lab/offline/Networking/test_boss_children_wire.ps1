param(
    [string]$BaseRef = '2c5e744a99b3f9b83795ea4913c613b913c92c6f', [string]$Out = ''
)

function Resolve-EtgmSrc([string]$Root, [string]$FileName) {
    $dir = Join-Path $Root 'src'
    $hits = @(Get-ChildItem -LiteralPath $dir -Recurse -File -Filter $FileName -ErrorAction Stop |
        Where-Object { $_.Name -eq $FileName })
    if ($hits.Count -ne 1) { throw "Expected one $FileName under $dir, found $($hits.Count)" }
    return $hits[0].FullName
}

$ErrorActionPreference = 'Stop'

function Assert-RunParent {
    if (-not [IO.Path]::IsPathFullyQualified($run) -or $run.StartsWith('\\') -or
        [IO.Path]::GetDirectoryName($run) -ine $temp) { throw 'Expected a direct local TEMP child.' }
    for ($a = Get-Item -LiteralPath $temp -Force; $null -ne $a; $a = $a.Parent) {
        if ($a.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Linked TEMP ancestry.' }
    }
}
function Get-RunSid([string]$path) {
    (Get-Acl -LiteralPath $path).GetOwner([Security.Principal.SecurityIdentifier]).Value
}
function Get-OwnedEntries([string[]]$allowedNames) {
    Assert-RunParent
    $root = Get-Item -LiteralPath $run -Force
    if (-not $root.PSIsContainer -or ($root.Attributes -band [IO.FileAttributes]::ReparsePoint) -or
        $root.FullName -ine $run -or $root.CreationTimeUtc -ne $created -or (Get-RunSid $run) -cne $owner) {
        throw 'Scratch root identity changed.'
    }
    $items = @(Get-ChildItem -LiteralPath $run -Force)
    foreach ($item in $items) {
        if ($item.PSIsContainer -or ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) -or
            $item.Name -cnotin $allowedNames -or (Get-RunSid $item.FullName) -cne $owner) {
            throw "Unexpected scratch entry: $($item.Name)"
        }
    }
    $items
}

$project = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
$temp = [IO.Path]::TrimEndingDirectorySeparator([IO.Path]::GetTempPath())
$keep = -not [string]::IsNullOrWhiteSpace($Out)
if ($keep -and -not [IO.Path]::IsPathFullyQualified($Out)) { throw 'Absolute output required.' }
$run = if ($keep) { [IO.Path]::TrimEndingDirectorySeparator([IO.Path]::GetFullPath($Out)) } else { Join-Path $temp ('etgm-boss-children-857-' + [guid]::NewGuid().ToString('N')) }
$out = $run
$csc = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$framework = Split-Path -Parent $csc
$git = (Get-Command git -CommandType Application -TotalCount 1).Source
$processes = [Collections.Generic.List[object]]::new()
$generated = [Collections.Generic.List[string]]::new()
$stages = [Collections.Generic.List[object]]::new()
$result = [ordered]@{
    result = 'failed'
    base = $BaseRef
    project = $project
    output = $out
    boundary = 'Full Wire, actual Protocol and ReliableStream; offline only, no native Boss reproduction or TTL claim.'
    baselineContract = 'Only old single-pending completion assertion uses baseline mode; all original validation cases remain.'
    stages = $stages
    cleanup = 'not started'
    error = $null
}

Assert-RunParent
if (Test-Path -LiteralPath $run) { throw 'Output already exists.' }
$null = New-Item -ItemType Directory -Path $run
$created = (Get-Item -LiteralPath $run -Force).CreationTimeUtc
$owner = Get-RunSid $run
$identity = [Security.Principal.WindowsIdentity]::GetCurrent()
if ($owner -cne $identity.Owner.Value -and $owner -cne $identity.User.Value) { throw 'Generated output does not belong to this process token.' }
$allowed = [Collections.Generic.List[string]]::new()
Write-Output "Boss children #857 output: $out"

function Invoke-Child {
    param([string]$Name, [string]$Executable, [string[]]$Arguments, [string]$StdoutName = '')
    $stdout = Join-Path $out ($Name + '.stdout.txt')
    if ($StdoutName) { $stdout = Join-Path $out $StdoutName }
    $stderr = Join-Path $out ($Name + '.stderr.txt')
    $allowed.Add([IO.Path]::GetFileName($stdout)); $allowed.Add([IO.Path]::GetFileName($stderr))
    $quoted = @($Arguments | ForEach-Object { '"' + $_ + '"' })
    $process = Start-Process -FilePath $Executable -ArgumentList $quoted -WorkingDirectory $project `
        -RedirectStandardOutput $stdout -RedirectStandardError $stderr -NoNewWindow -PassThru
    $owned = [pscustomobject]@{ Process = $process; Path = $Executable; Started = $process.StartTime }
    $processes.Add($owned)
    $stage = [ordered]@{
        name = $Name; executable = $Executable; arguments = $Arguments
        timeoutMs = 30000; exitCode = $null; stdout = $stdout; stderr = $stderr
    }
    $stages.Add($stage)
    if (-not $process.WaitForExit(30000)) { throw "$Name exceeded 30000ms." }
    $process.WaitForExit()
    $stage.exitCode = $process.ExitCode
    return [pscustomobject]@{ ExitCode = $process.ExitCode; Stdout = $stdout; Stderr = $stderr }
}

try {
    $resolved = Invoke-Child 'base-ref' $git @('--no-optional-locks', '--no-lazy-fetch', '--no-replace-objects', '-C', $project, 'rev-parse', '--verify', ($BaseRef + '^{commit}'))
    if ($resolved.ExitCode -ne 0) { throw 'Cannot resolve the requested base commit.' }
    $result.base = [IO.File]::ReadAllText($resolved.Stdout).Trim()
    $baseSources = @(
        [pscustomobject]@{ Source = 'EtgMultiplayerBossChildrenWire.cs'; Output = 'BaseBossChildrenWire.cs' },
        [pscustomobject]@{ Source = 'EtgMultiplayerProtocol.cs'; Output = 'BaseProtocol.cs' },
        [pscustomobject]@{ Source = 'EtgMultiplayerReliableStream.cs'; Output = 'BaseReliableStream.cs' }
    )
    foreach ($source in $baseSources) {
        $path = Join-Path $out $source.Output
        $generated.Add($path)
        $export = Invoke-Child ('base-' + [IO.Path]::GetFileNameWithoutExtension($source.Output)) $git `
            @('--no-optional-locks', '--no-lazy-fetch', '--no-replace-objects', '-C', $project, 'show', '--no-ext-diff', '--no-textconv', ($result.base + ':src/' + $source.Source)) $source.Output
        if ($export.ExitCode -ne 0) { throw "Base source export failed: $($source.Source)" }
    }
    $fixture = Join-Path $PSScriptRoot '../../support/BossChildrenWireTests.cs'
    $common = @('-nologo', '-noconfig', '-codepage:65001', '-langversion:5', '-target:exe',
        ('-reference:' + (Join-Path $framework 'System.dll')),
        ('-reference:' + (Join-Path $framework 'System.Core.dll')))
    $baseExe = Join-Path $out 'BaseBossChildrenWireTests.exe'
    $candidateExe = Join-Path $out 'BossChildrenWireTests.exe'
    $generated.Add($baseExe)
    $generated.Add($candidateExe)
    $allowed.Add([IO.Path]::GetFileName($baseExe)); $allowed.Add([IO.Path]::GetFileName($candidateExe))
    $baseCompile = Invoke-Child 'base-compile' $csc ($common + @(('-out:' + $baseExe),
        (Join-Path $out 'BaseBossChildrenWire.cs'), (Join-Path $out 'BaseProtocol.cs'),
        (Join-Path $out 'BaseReliableStream.cs'), $fixture))
    if ($baseCompile.ExitCode -ne 0) { throw 'Base full-source compilation failed; negative control is blocked.' }
    $baseRun = Invoke-Child 'base-run' $baseExe @('--single-pending-baseline')
    $baseStdout = [IO.File]::ReadAllText($baseRun.Stdout)
    $baseStderr = [IO.File]::ReadAllText($baseRun.Stderr)
    if ($baseRun.ExitCode -ne 1 -or -not $baseStdout.Contains('BOSS_CHILDREN_WIRE VALIDATION PASS') `
        -or -not $baseStderr.Contains('BOSS_CHILDREN_WIRE FAIL 50/60ms overlap completes frame 0 at 60ms')) {
        throw 'Base negative control did not preserve validation then fail on the specific 50/60ms overlap.'
    }
    $candidateCompile = Invoke-Child 'candidate-compile' $csc ($common + @(('-out:' + $candidateExe),
        (Resolve-EtgmSrc $project 'EtgMultiplayerBossChildrenWire.cs'),
        (Resolve-EtgmSrc $project 'EtgMultiplayerProtocol.cs'),
        (Resolve-EtgmSrc $project 'EtgMultiplayerReliableStream.cs'), $fixture))
    if ($candidateCompile.ExitCode -ne 0) { throw 'Candidate full-source compilation failed.' }
    $candidateRun = Invoke-Child 'candidate-run' $candidateExe @('--candidate')
    if ($candidateRun.ExitCode -ne 0 `
        -or -not ([IO.File]::ReadAllText($candidateRun.Stdout)).Contains('BOSS_CHILDREN_WIRE PASS checks=')) {
        throw 'Candidate Boss children wire cases failed.'
    }
    $result.result = 'passed'
    Write-Output 'BOSS_CHILDREN_WIRE passed; base negative control failed at the expected overlap assertion.'
}
catch {
    $result.error = $_.Exception.Message
    throw
}
finally {
    $mayWriteResult = $false
    try {
        foreach ($owned in $processes) {
            $owned.Process.Refresh()
            if (-not $owned.Process.HasExited) {
                $live = Get-Process -Id $owned.Process.Id -ErrorAction Stop
                if ($live.StartTime -ne $owned.Started -or $live.Path -ne $owned.Path) {
                    throw 'Live process no longer matches this invocation; cleanup blocked.'
                }
                Stop-Process -Id $live.Id -Force -Confirm:$false
                if (-not $owned.Process.WaitForExit(5000)) { throw 'Owned child did not exit; cleanup blocked.' }
            }
        }

        $items = @(Get-OwnedEntries $allowed.ToArray())
        if ($keep) {
            foreach ($item in $items) {
                if ($item.FullName -cin $generated) { [IO.File]::Delete($item.FullName) }
            }
            $resultPath = Join-Path $out 'result.json'
            $mayWriteResult = $true
            $result.cleanup = 'Removed owned source copies and executables; retained requested stdout/stderr and result.'
        } else {
            foreach ($item in $items) { [IO.File]::Delete($item.FullName) }
            [IO.Directory]::Delete($run,$false)
            $result.cleanup = 'Removed owned temporary output.'
            Write-Output ($result | ConvertTo-Json -Depth 8 -Compress)
        }
    }
    catch {
        $result.cleanup = 'blocked: ' + $_.Exception.Message
        $result.result = 'failed'
        throw
    }
    finally {
        if ($mayWriteResult) {
            $stream = [IO.File]::Open($resultPath, [IO.FileMode]::CreateNew, [IO.FileAccess]::Write)
            try {
                $bytes = [Text.Encoding]::UTF8.GetBytes(($result | ConvertTo-Json -Depth 8) + [Environment]::NewLine)
                $stream.Write($bytes, 0, $bytes.Length)
            } finally { $stream.Dispose() }
            Write-Output "Boss children #857 result: $resultPath"
        }
    }
}
