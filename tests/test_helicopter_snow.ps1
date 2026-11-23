#requires -Version 7.0
param(
    [string]$SourceDirectory = (Join-Path (Split-Path -Parent $PSScriptRoot) 'src'),
    [string]$GameDirectory = 'C:/Program Files (x86)/Steam/steamapps/common/Enter the Gungeon',
    [Parameter(Mandatory)][string]$OutputDirectory,
    [ValidateSet('none', 'missing-install', 'wrong-floor', 'wrong-guid', 'wrong-room', 'duplicate-wait', 'stale-binding', 'reused-wait')]
    [string]$NegativeControl = 'none'
)
$ErrorActionPreference = 'Stop'
$sourceRoot = [IO.Path]::GetFullPath($SourceDirectory)
$output = [IO.Path]::GetFullPath($OutputDirectory).TrimEnd('\')
$tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\')
if ([IO.Path]::GetDirectoryName($output) -ne $tempRoot) { throw 'Output must be a fresh direct TEMP child.' }
if (Test-Path -LiteralPath $output) { throw 'Output already exists.' }
function Assert-OutputPath {
    $cursor = [IO.DirectoryInfo]::new($output)
    while ($null -ne $cursor) {
        if ($cursor.Exists -and ($cursor.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            throw "Reparse output ancestor: $($cursor.FullName)"
        }
        $cursor = $cursor.Parent
    }
}
Assert-OutputPath
$null = New-Item -ItemType Directory -Path $output
$owner = (Get-Acl -LiteralPath $output).Owner
Write-Output "HELICOPTER_SNOW_OUTPUT=$output"
$core = Join-Path $GameDirectory 'BepInEx/core'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$executable = Join-Path $output 'HelicopterSnowTests.exe'
$placementPath = Join-Path $output 'NativeEnemyPlacement.cs'
$bindingPath = Join-Path $output 'HelicopterSnowBinding.cs'
$nativePath = Join-Path $GameDirectory 'multiplayer_mod/decompiled/HelicopterSnowController.cs'
$scratch = @($placementPath, $bindingPath, $executable)
$result = [ordered]@{
    status = 'INCOMPLETE'; negativeControl = $NegativeControl; compileExit = $null; testExit = $null
    cleanup = 'NOT_RUN'; nativeUnityExecution = $false
    boundary = 'Real Harmony installation through production NativeEnemyPlacement and complete native HelicopterSnowController. Actual product binding registry and lookup execute. Network enemy records, Unity lifecycle, particles and realtime coroutine scheduling are fixtures; no game assembly is loaded.'
}
try {
    $placement = [IO.File]::ReadAllText((Join-Path $sourceRoot 'EtgMultiplayerNativeEnemyPlacement.cs'))
    $binding = [IO.File]::ReadAllText((Join-Path $sourceRoot 'EtgMultiplayerHelicopterSnow.cs'))
    $target = ''
    $replacement = ''
    $expected = ''
    switch ($NegativeControl) {
        'missing-install' { $target = 'InstallHelicopterSnowHooks(harmony);'; $expected = 'FAIL native particle receives authored vortex acceleration' }
        'wrong-floor' { $target = 'state.floor != floor || '; $expected = 'FAIL wrong floor cannot bind' }
        'wrong-guid' { $target = 'state.guid != "41ee1c8538e8474a82a74c4aff99c712" || '; $expected = 'FAIL wrong GUID cannot bind' }
        'wrong-room' { $target = 'if (actor.transform.position.GetAbsoluteRoom() != room) continue;'; $expected = 'FAIL other room cannot bind' }
        'duplicate-wait' { $target = 'plugin.StopCoroutine(previous);'; $expected = 'FAIL reenable cancels old pending coroutine before its next poll' }
        'stale-binding' { $target = 'HelicopterSnowBoss.SetValue(__instance, null);'; $expected = 'FAIL reenable clears previous live actor binding' }
        'reused-wait' {
            $binding = $binding.Replace('while (helper != null', 'WaitForSecondsRealtime retry = new WaitForSecondsRealtime(0.1f); while (helper != null')
            $target = 'yield return new WaitForSecondsRealtime(0.1f);'
            $replacement = 'yield return retry;'
            $expected = 'FAIL second retry respects native absolute realtime deadline'
        }
    }
    if ($target) {
        $text = if ($NegativeControl -eq 'missing-install') { $placement } else { $binding }
        if ([regex]::Matches($text, [regex]::Escape($target)).Count -ne 1) { throw 'Mutation anchor missing or ambiguous.' }
        $text = $text.Replace($target, $replacement)
        if ($NegativeControl -eq 'missing-install') { $placement = $text } else { $binding = $text }
    }
    [IO.File]::WriteAllText($placementPath, $placement)
    [IO.File]::WriteAllText($bindingPath, $binding)
    $arguments = @('/nologo', '/noconfig', '/utf8output', '/codepage:65001', '/langversion:5', '/optimize-',
        '/r:System.dll', '/r:System.Core.dll', "/r:$(Join-Path $core '0Harmony.dll')", "/out:$executable",
        $placementPath, $bindingPath, $nativePath, (Join-Path $PSScriptRoot 'HelicopterSnowTests.cs'))
    $compile = @(& $compiler @arguments 2>&1)
    $result.compileExit = $LASTEXITCODE
    $compile | Set-Content -LiteralPath (Join-Path $output 'compile.log') -Encoding utf8
    if ($result.compileExit -ne 0) { throw 'Helicopter snow fixture compilation failed; see compile.log.' }
    $testOutput = @(& $executable $core 2>&1)
    $result.testExit = $LASTEXITCODE
    $testOutput | Set-Content -LiteralPath (Join-Path $output 'test.log') -Encoding utf8
    $testOutput | Write-Output
    if (-not ($testOutput -match '^HELICOPTER-SNOW checks=')) { throw 'Missing completed fixture summary.' }
    if ($NegativeControl -ne 'none') {
        if ($result.testExit -eq 0 -or -not ($testOutput -contains $expected)) { throw 'Negative control escaped its intended assertion.' }
        $result.status = 'NEGATIVE_CONTROL_REFUTED'
    }
    else {
        if ($result.testExit -ne 0) { throw 'Helicopter snow fixture failed; see test.log.' }
        $result.status = 'PASS_OFFLINE_ONLY'
    }
}
catch { $result.status = 'FAILED'; $result.failure = $_.Exception.Message; throw }
finally {
    try {
        Assert-OutputPath
        if ((Get-Acl -LiteralPath $output).Owner -ne $owner) { throw 'Output owner changed.' }
        $consumers = @(Get-CimInstance Win32_Process | Where-Object {
            $_.ProcessId -ne $PID -and (($_.ExecutablePath -and $_.ExecutablePath.StartsWith($output + '\', [StringComparison]::OrdinalIgnoreCase)) -or
                ($_.CommandLine -and $_.CommandLine.Contains($output)))
        })
        if ($consumers.Count) { throw 'Output has active consumers.' }
        foreach ($path in $scratch) {
            if ([IO.Path]::GetDirectoryName([IO.Path]::GetFullPath($path)) -ne $output) { throw 'Scratch outside output.' }
            if (Test-Path -LiteralPath $path) { Remove-Item -LiteralPath $path -Force }
        }
        $result.cleanup = 'SCRATCH_REMOVED_LOGS_RETAINED'
    }
    catch { $result.cleanup = 'BLOCKED: ' + $_.Exception.Message }
    $result | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $output 'result.json') -Encoding utf8
}
