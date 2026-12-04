#requires -Version 7.0
param(
    [string]$SourceDirectory = (Join-Path (Split-Path -Parent $PSScriptRoot) 'src'),
    [string]$OutputDirectory = (Join-Path $env:TEMP ('h3-lifecycle-' + [guid]::NewGuid().ToString('N')))
)
$ErrorActionPreference = 'Stop'
$output = [IO.Path]::GetFullPath($OutputDirectory).TrimEnd('\')
$tempRoot = [IO.Path]::GetFullPath($env:TEMP).TrimEnd('\')
if ([IO.Path]::GetDirectoryName($output) -ne $tempRoot -or (Test-Path -LiteralPath $output)) {
    throw 'Output must be a fresh direct TEMP child.'
}
function Assert-PlainAncestors([string]$Path) {
    $cursor = $Path
    while ($cursor) {
        if ((Test-Path -LiteralPath $cursor) -and
            ((Get-Item -LiteralPath $cursor -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            throw "Reparse ancestor: $cursor"
        }
        $cursor = [IO.Path]::GetDirectoryName($cursor)
    }
}
Assert-PlainAncestors $output
foreach ($assembly in 'Microsoft.CodeAnalysis.dll', 'Microsoft.CodeAnalysis.CSharp.dll') {
    Add-Type -Path (Join-Path $PSHOME $assembly)
}
function Read-Method([string]$File, [string]$Name) {
    $root = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText(
        [IO.File]::ReadAllText((Join-Path $SourceDirectory $File))).GetRoot()
    $methods = @($root.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $_.Identifier.ValueText -ceq $Name
    })
    if ($methods.Count -ne 1) { throw "Method missing or ambiguous: $Name" }
    return $methods[0].ToString()
}
foreach ($capture in @(
    @('ReplayRemoteReloadScenePlacedObject', 'entry.floor = IsClient ? myFloor : hostFloorCounter;'),
    @('ReplayRemoteReloadSceneSpawnRoutine', 'int startFloor = IsClient ? myFloor : hostFloorCounter;'),
    @('ReplayRemoteReloadSceneDigRoutine', 'int startFloor = IsClient ? myFloor : hostFloorCounter;')
)) {
    if (-not (Read-Method 'EtgMultiplayerWeapons.cs' $capture[0]).Contains($capture[1])) {
        throw "Client floor capture missing: $($capture[0])"
    }
}
$methods = (Read-Method 'EtgMultiplayerWeapons.cs' 'ReloadSceneRoutineCurrent') + "`n" +
    (Read-Method 'EtgMultiplayerWeapons.cs' 'ReloadSceneIdentityCurrent') + "`n" +
    (Read-Method 'EtgMultiplayerTeleporterPrototype.cs' 'EnterRemoteTeleporterEye')
$null = New-Item -ItemType Directory -Path $output
$owner = (Get-Acl -LiteralPath $output).Owner
$scratch = [Collections.Generic.List[string]]::new()
$results = [Collections.Generic.List[object]]::new()
Write-Output "H3_LIFECYCLE_OUTPUT=$output"
try {
    foreach ($control in 'none', 'reload-host-counter', 'eye-epoch') {
        $memberText = $methods
        if ($control -eq 'reload-host-counter') {
            $memberText = $memberText.Replace('(IsClient ? myFloor : hostFloorCounter)', 'hostFloorCounter')
        }
        if ($control -eq 'eye-epoch') {
            if (-not $memberText.Contains('epoch != sessionEpoch')) { throw 'Missing eye epoch mutation.' }
            $memberText = $memberText.Replace('epoch != sessionEpoch', 'false')
        }
        $generated = Join-Path $output ($control + '.cs')
        $executable = Join-Path $output ($control + '.exe')
        $scratch.Add($generated)
        $scratch.Add($executable)
        [IO.File]::WriteAllText($generated, "using System; using System.Collections; using Dungeonator; using UnityEngine; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin { $memberText } }", [Text.UTF8Encoding]::new($false))
        $compile = @(& "$env:WINDIR/Microsoft.NET/Framework64/v4.0.30319/csc.exe" /nologo /langversion:5 /utf8output "/out:$executable" $generated (Join-Path $PSScriptRoot 'H3LifecycleTests.cs') 2>&1)
        $compile | Set-Content -LiteralPath (Join-Path $output ($control + '-compile.log')) -Encoding utf8
        if ($LASTEXITCODE -ne 0) { throw "Compile failed: $control" }
        $testOutput = @(& $executable 2>&1)
        $testExit = $LASTEXITCODE
        $testOutput | Set-Content -LiteralPath (Join-Path $output ($control + '-test.log')) -Encoding utf8
        $summary = @($testOutput | Where-Object { $_ -match '^H3_LIFECYCLE checks=\d+ failures=\d+$' })
        if ($summary.Count -ne 1) { throw "Missing summary: $control" }
        if ($control -eq 'none') {
            if ($testExit -ne 0 -or $summary[0] -notmatch 'failures=0$') { throw 'Positive regression failed.' }
        } else {
            $expected = if ($control -eq 'eye-epoch') { 'FAIL eye respects lifetime True/1' } else { 'FAIL reload current floor accepted True' }
            if ($testExit -ne 1 -or $testOutput -cnotcontains $expected) { throw "Named mutation escaped: $control" }
        }
        $results.Add([ordered]@{control=$control;exit=$testExit;summary=$summary[0]})
        Write-Output "$control $($summary[0]) EXPECTED"
    }
} finally {
    Assert-PlainAncestors $output
    if ((Get-Acl -LiteralPath $output).Owner -ne $owner) { throw 'Output ownership changed.' }
    $consumers = @(Get-CimInstance Win32_Process | Where-Object {
        $_.ProcessId -ne $PID -and $_.CommandLine -and $_.CommandLine.Contains($output)
    })
    if ($consumers.Count) { throw 'Output still has active consumers.' }
    foreach ($path in $scratch) {
        if ([IO.Path]::GetDirectoryName([IO.Path]::GetFullPath($path)) -ne $output) { throw 'Scratch outside output.' }
        Assert-PlainAncestors $path
        if (Test-Path -LiteralPath $path) { Remove-Item -LiteralPath $path }
    }
    $results | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $output 'result.json') -Encoding utf8
}
