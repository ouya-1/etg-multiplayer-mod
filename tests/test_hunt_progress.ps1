param(
    [string]$Source = '',
    [Parameter(Mandatory)][string]$Out
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required.' }
$project = Split-Path -Parent $PSScriptRoot
if (-not $Source) { $Source = Join-Path $project 'src' }
$Source = (Resolve-Path -LiteralPath $Source).Path
$fixture = Join-Path $PSScriptRoot 'HuntProgressTests.cs'
$Out = [IO.Path]::GetFullPath($Out).TrimEnd('\')
$tempRoot = [IO.Path]::GetFullPath($env:TEMP).TrimEnd('\')
if (-not [string]::Equals([IO.Path]::GetDirectoryName($Out), $tempRoot, [StringComparison]::OrdinalIgnoreCase) -or
    ([IO.Path]::GetFileName($Out) -notlike 'etgm-hunt492-*' -and
        [IO.Path]::GetFileName($Out) -notlike 'etgm-hunt512-*')) {
    throw 'BLOCKED: output must be a new TEMP direct child named etgm-hunt492-* or etgm-hunt512-*.'
}
if (Test-Path -LiteralPath $Out) { throw 'BLOCKED: output already exists.' }
$outputChain = [Collections.Generic.List[object]]::new()
$directory = Get-Item -LiteralPath $tempRoot -Force
while ($null -ne $directory) {
    if (($directory.Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0) {
        throw "BLOCKED: output directory chain contains a reparse point: $($directory.FullName)"
    }
    $outputChain.Add([pscustomobject]@{ path = $directory.FullName;
        owner = (Get-Acl -LiteralPath $directory.FullName).Owner })
    $directory = $directory.Parent
}
Write-Output "HUNT_PROGRESS source=$Source fixture=$fixture out=$Out"
$null = New-Item -ItemType Directory -Path $Out
$outputOwner = (Get-Acl -LiteralPath $Out).Owner
$outputChain.Add([pscustomobject]@{ path = $Out; owner = $outputOwner })
$executable = Join-Path $Out 'HuntProgressTests.exe'
$childrenReturned = $true
$result = [ordered]@{ status = 'INCOMPLETE'; source = $Source; fixture = $fixture; output = $Out;
    outputOwner = $outputOwner; compileExit = $null; testExit = $null; nativeExecution = $false;
    boundary = 'Complete actual Hunt, Protocol, Policy and ReliableStream with this worktree fixture; native ordinary/statue task completion, transport, clocks and peer/session owners are stand-ins.' }
try {
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    $arguments = @('/nologo', '/noconfig', '/utf8output', '/codepage:65001', '/langversion:5', '/optimize-',
        '/reference:System.dll', '/reference:System.Core.dll',
        "/out:$executable", (Join-Path $Source 'EtgMultiplayerHuntProgress.cs'),
        (Join-Path $Source 'EtgMultiplayerProtocol.cs'), (Join-Path $Source 'EtgMultiplayerTransportPolicy.cs'),
        (Join-Path $Source 'EtgMultiplayerReliableStream.cs'), $fixture)
    $result.compileCommand = @($compiler) + $arguments
    $childrenReturned = $false
    $compile = @(& $compiler @arguments 2>&1)
    $result.compileExit = $LASTEXITCODE
    $childrenReturned = $true
    [IO.File]::WriteAllLines((Join-Path $Out 'compile.log'), [string[]]$compile, [Text.UTF8Encoding]::new($false))
    if ($result.compileExit -ne 0) { throw 'Fixture compilation failed; see compile.log.' }
    $childrenReturned = $false
    $output = @(& $executable 2>&1)
    $result.testExit = $LASTEXITCODE
    $childrenReturned = $true
    [IO.File]::WriteAllLines((Join-Path $Out 'test.log'), [string[]]$output, [Text.UTF8Encoding]::new($false))
    $result.checks = @($output | Where-Object { $_ -match '^(PASS|FAIL) ' }).Count
    $result.failures = @($output | Where-Object { $_ -match '^FAIL ' })
    if ($result.testExit -ne 0 -or $result.failures.Count -ne 0 -or $result.checks -ne 84) {
        throw 'Fixture failed; see test.log.'
    }
    $result.status = 'PASS_OFFLINE_NOT_NATIVE'
    Write-Output ("HUNT_PROGRESS checks={0} failures={1} out={2}" -f $result.checks, $result.failures.Count, $Out)
}
catch {
    $result.failure = $_.Exception.Message
    throw
}
finally {
    $result.cleanup = @()
    $result.childrenReturned = $childrenReturned
    try {
        foreach ($entry in $outputChain) {
            $directory = Get-Item -LiteralPath $entry.path -Force
            if (-not $directory.PSIsContainer -or
                ($directory.Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0 -or
                (Get-Acl -LiteralPath $entry.path).Owner -ne $entry.owner) {
                throw "Output directory chain changed; generated EXE retained: $($entry.path)"
            }
        }
        # Both native calls above are owned foreground calls. Never delete on an unknown child state.
        if (-not $childrenReturned) { throw 'Owned compiler/test terminal state is unknown.' }
        $consumers = @(Get-CimInstance -ClassName Win32_Process -Filter "Name='HuntProgressTests.exe'" |
            Where-Object { -not $_.ExecutablePath -or
                [string]::Equals($_.ExecutablePath, $executable, [StringComparison]::OrdinalIgnoreCase) })
        if ($consumers.Count -ne 0) { throw 'Generated EXE has an active or unresolved consumer.' }
        if (Test-Path -LiteralPath $executable) {
            $leaf = Get-Item -LiteralPath $executable -Force
            if ($leaf.PSIsContainer -or ($leaf.Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0 -or
                (Get-Acl -LiteralPath $executable).Owner -ne $outputOwner) {
                throw 'Generated EXE ownership or reparse check failed.'
            }
            Remove-Item -LiteralPath $executable -Force -Confirm:$false
            $result.cleanup += 'HuntProgressTests.exe'
        }
        $result.cleanupStatus = 'COMPLETE'
    }
    catch {
        $result.cleanupStatus = 'BLOCKED'
        $result.cleanupFailure = $_.Exception.Message
        throw
    }
    finally {
        $result | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $Out 'result.json') -Encoding utf8NoBOM
    }
}
