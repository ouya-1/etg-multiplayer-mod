param(
    [string]$BaseRef = '2c5e744a99b3f9b83795ea4913c613b913c92c6f'
)

function Resolve-EtgmSrc([string]$Root, [string]$FileName) {
    $dir = Join-Path $Root 'src'
    $hits = @(Get-ChildItem -LiteralPath $dir -Recurse -File -Filter $FileName -ErrorAction Stop |
        Where-Object { $_.Name -eq $FileName })
    if ($hits.Count -ne 1) { throw "Expected one $FileName under $dir, found $($hits.Count)" }
    return $hits[0].FullName
}

$ErrorActionPreference = 'Stop'
$project = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
$temp = [IO.Path]::GetFullPath([IO.Path]::GetTempPath())
$out = Join-Path $temp ('etgm-boss-children-857-' + [Guid]::NewGuid().ToString('N'))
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

# The output directory is fresh and owned by this invocation, outside build/ and local/.
$ancestor = Get-Item -LiteralPath $temp
while ($null -ne $ancestor) {
    if (($ancestor.Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0) {
        throw 'TEMP ancestry contains a reparse point.'
    }
    $ancestor = $ancestor.Parent
}
$null = New-Item -Path $out -ItemType Directory
Write-Output "Boss children #857 output: $out"

function Invoke-Child {
    param([string]$Name, [string]$Executable, [string[]]$Arguments, [string]$StdoutName = '')
    $stdout = Join-Path $out ($Name + '.stdout.txt')
    if ($StdoutName) { $stdout = Join-Path $out $StdoutName }
    $stderr = Join-Path $out ($Name + '.stderr.txt')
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
    $resolved = Invoke-Child 'base-ref' $git @('-C', $project, 'rev-parse', '--verify', ($BaseRef + '^{commit}'))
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
            @('-C', $project, 'show', ($result.base + ':src/' + $source.Source)) $source.Output
        if ($export.ExitCode -ne 0) { throw "Base source export failed: $($source.Source)" }
    }
    $fixture = Join-Path $PSScriptRoot '../BossChildrenWireTests.cs'
    $common = @('-nologo', '-noconfig', '-codepage:65001', '-langversion:5', '-target:exe',
        ('-reference:' + (Join-Path $framework 'System.dll')),
        ('-reference:' + (Join-Path $framework 'System.Core.dll')))
    $baseExe = Join-Path $out 'BaseBossChildrenWireTests.exe'
    $candidateExe = Join-Path $out 'BossChildrenWireTests.exe'
    $generated.Add($baseExe)
    $generated.Add($candidateExe)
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
        $root = Get-Item -LiteralPath $out
        if ($root.FullName -ne [IO.Path]::GetFullPath($out) `
            -or -not $root.FullName.StartsWith($temp, [StringComparison]::OrdinalIgnoreCase) `
            -or ($root.Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0) {
            throw 'Generated output path check failed; cleanup blocked.'
        }
        $owner = (Get-Acl -LiteralPath $out).Owner
        $identity = [Security.Principal.WindowsIdentity]::GetCurrent()
        if ($owner -ne $identity.Name -and $owner -ne $identity.User.Value) {
            throw 'Generated output owner check failed; cleanup blocked.'
        }
        foreach ($path in $generated) {
            if (Test-Path -LiteralPath $path) {
                $file = Get-Item -LiteralPath $path
                if ($file.DirectoryName -ne $root.FullName -or $file.PSIsContainer `
                    -or ($file.Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0) {
                    throw 'Generated file path check failed; cleanup blocked.'
                }
                Remove-Item -LiteralPath $path -Confirm:$false
            }
        }
        $result.cleanup = 'Removed only generated base source copies and executables; retained stdout/stderr and result.json. Repository inputs and Git base remain available.'
    }
    catch {
        $result.cleanup = 'blocked: ' + $_.Exception.Message
        $result.result = 'failed'
        throw
    }
    finally {
        $result | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $out 'result.json') -Encoding utf8
        Write-Output "Boss children #857 result: $(Join-Path $out 'result.json')"
    }
}
