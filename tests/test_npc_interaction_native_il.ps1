param(
    [Parameter(Mandatory)][string]$GameDirectory,
    [Parameter(Mandatory)][string]$ProductPath,
    [string]$OutputDirectory = (Join-Path (Split-Path $PSScriptRoot -Parent) ('build/npc-native-il-' + [guid]::NewGuid().ToString('N')))
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$project = [IO.Path]::GetFullPath((Split-Path -Parent $PSScriptRoot))
$game = (Resolve-Path -LiteralPath $GameDirectory).Path
$product = (Resolve-Path -LiteralPath $ProductPath).Path
$out = [IO.Path]::GetFullPath($OutputDirectory).TrimEnd('\')
$build = Join-Path $project 'build'
if ([IO.Path]::GetDirectoryName($out) -ne $build) { throw 'OUTPUT_MUST_BE_DIRECT_BUILD_CHILD' }
if (Test-Path -LiteralPath $out) { throw 'OUTPUT_EXISTS' }
$ancestor = [IO.DirectoryInfo]::new($out)
while ($null -ne $ancestor) {
    if ($ancestor.Exists -and ($ancestor.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
        throw "OUTPUT_REPARSE_ANCESTOR: $($ancestor.FullName)"
    }
    $ancestor = $ancestor.Parent
}
$native = Join-Path $game 'EtG_Data/Managed/Assembly-CSharp.dll'
$cecil = Join-Path $game 'BepInEx/core/Mono.Cecil.dll'
$test = Join-Path $PSScriptRoot 'NpcInteractionNativeIlTests.cs'
$playMaker = Join-Path $game 'EtG_Data/Managed/PlayMaker.dll'
$protocol = Join-Path $project 'src/EtgMultiplayerProtocol.cs'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
foreach ($path in @($native, $product, $cecil, $test, $playMaker, $protocol, $compiler)) {
    if (-not (Test-Path -LiteralPath $path -PathType Leaf)) { throw "INPUT_MISSING: $path" }
}
$revision = [regex]::Match([IO.File]::ReadAllText($protocol), 'public const byte Revision = (\d+);').Groups[1].Value
if (-not $revision) { throw 'Missing current protocol revision' }
Write-Output "NPC_NATIVE_IL_OUTPUT=$out"
$null = New-Item -ItemType Directory -Path $out
$owner = (Get-Acl -LiteralPath $out).Owner
$exe = Join-Path $out 'NpcInteractionNativeIlTests.exe'
$cecilCopy = Join-Path $out 'Mono.Cecil.dll'
$scratch = @($exe, $cecilCopy)
$result = [ordered]@{
    gameDirectory = $game
    productPath = $product
    compileExit = $null
    exitCode = $null
    checks = $null
    failures = $null
    passed = $false
    nativeUnityExecution = $false
    harmonyPatchExecution = $false
    failure = $null
    cleanup = 'NOT_RUN'
}
try {
    Copy-Item -LiteralPath $cecil -Destination $cecilCopy
    $compile = & $compiler -nologo -noconfig -utf8output -langversion:5 -r:System.dll -r:System.Core.dll "-r:$cecilCopy" "-out:$exe" $test 2>&1 | Out-String
    $result.compileExit = $LASTEXITCODE
    $compile | Set-Content -LiteralPath (Join-Path $out 'compile.log') -Encoding utf8
    if ($result.compileExit -ne 0) { throw "NPC native IL fixture compilation failed: $compile" }
    $log = & $exe $native $product $playMaker $revision 2>&1 | Out-String
    $result.exitCode = $LASTEXITCODE
    $log | Set-Content -LiteralPath (Join-Path $out 'test.log') -Encoding utf8
    Write-Output $log.TrimEnd()
    $summary = [regex]::Match($log, '(?m)^NPC-NATIVE-IL checks=(\d+) failures=(\d+) nativeUnityExecution=false\r?$')
    if (-not $summary.Success) { throw 'NPC_NATIVE_IL_SUMMARY_MISSING' }
    $result.checks = [int]$summary.Groups[1].Value
    $result.failures = [int]$summary.Groups[2].Value
    if ($result.exitCode -ne 0 -or $result.failures -ne 0) { throw "NPC native IL checks failed: $out" }
    $result.passed = $true
} catch {
    $result.failure = $_.Exception.Message
    throw
} finally {
    try {
        if ((Get-Acl -LiteralPath $out).Owner -ne $owner) { throw 'OUTPUT_OWNER_CHANGED' }
        $cursor = $out
        while ($cursor) {
            if ((Get-Item -LiteralPath $cursor -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) {
                throw 'OUTPUT_REPARSE_ANCESTOR'
            }
            $cursor = [IO.Path]::GetDirectoryName($cursor)
        }
        $consumers = @(Get-CimInstance Win32_Process -ErrorAction Stop | Where-Object {
            $_.ProcessId -ne $PID -and
            (($_.ExecutablePath -and $_.ExecutablePath.StartsWith($out + '\', [StringComparison]::OrdinalIgnoreCase)) -or
             ($_.CommandLine -and $_.CommandLine.IndexOf($out, [StringComparison]::OrdinalIgnoreCase) -ge 0))
        })
        if ($consumers.Count) { throw 'OUTPUT_HAS_LIVE_CONSUMER' }
        foreach ($path in $scratch) {
            if ([IO.Path]::GetDirectoryName([IO.Path]::GetFullPath($path)) -ne $out) { throw 'SCRATCH_OUTSIDE_OUTPUT' }
            if (Test-Path -LiteralPath $path) {
                if ((Get-Item -LiteralPath $path -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'SCRATCH_REPARSE' }
                if ((Get-Acl -LiteralPath $path).Owner -ne $owner) { throw 'SCRATCH_OWNER_CHANGED' }
            }
        }
        foreach ($path in $scratch) {
            if (Test-Path -LiteralPath $path) { Remove-Item -LiteralPath $path -Force -Confirm:$false }
        }
        $result.cleanup = 'SCRATCH_REMOVED_LOGS_RETAINED'
    } catch {
        $result.cleanup = 'BLOCKED: ' + $_.Exception.Message
        throw
    } finally {
        $result | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $out 'result.json') -Encoding utf8
    }
}
Write-Host "NPC-NATIVE-IL $out"
