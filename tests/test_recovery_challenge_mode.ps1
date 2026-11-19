param([Parameter(Mandatory)][string]$OutputDirectory,
    [string]$SourceDirectory = (Join-Path (Split-Path -Parent $PSScriptRoot) 'src'))

$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'POWERSHELL_7_REQUIRED' }
$sourceRoot = (Resolve-Path -LiteralPath $SourceDirectory).Path
if (Test-Path -LiteralPath (Join-Path $sourceRoot 'src')) { $sourceRoot = Join-Path $sourceRoot 'src' }
$output = [IO.Path]::GetFullPath($OutputDirectory).TrimEnd('\')
$tempRoot = [IO.Path]::GetFullPath($env:TEMP).TrimEnd('\')
if ([IO.Path]::GetDirectoryName($output) -ine $tempRoot) { throw 'Output must be a direct TEMP child.' }
for ($ancestor = $tempRoot; $ancestor; $ancestor = Split-Path -Parent $ancestor) {
    if ((Get-Item -LiteralPath $ancestor -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Reparse output ancestor.' }
}
if (Test-Path -LiteralPath $output) { throw 'Output already exists' }
$null = New-Item -ItemType Directory -Path $output
$owner = (Get-Acl -LiteralPath $output).Owner
Write-Output "RECOVERY_CHALLENGE_OUTPUT $output"
$generated = Join-Path $output 'RecoveryChallengeProduct.cs'
$executable = Join-Path $output 'RecoveryChallengeModeTests.exe'
try {
$source = [IO.File]::ReadAllText((Join-Path $sourceRoot 'EtgMultiplayerRecoveryState.cs'))
$members = @('recoveryChallengeNoneKnown','recoveryChallengeChangeDepth','CaptureRecoveryChallengeMode',
    'InvalidateRecoveryChallengeMode','RecoveryChallengeChangeBegin','RecoveryChallengeChangeFinished',
    'RecoveryChallengeSceneLoaded','InstallRecoveryChallengeHooks')
$bodies = foreach ($name in $members) {
    $pattern = if ($name.StartsWith('recoveryChallenge')) { '(?m)^        private static (bool|int) ' + $name + ';' }
        else { '(?s)        private static [^\r\n]+ ' + $name + '\([^\r\n]*\)\s*\{.*?\r?\n        \}' }
    $match = [regex]::Match($source, $pattern)
    if (-not $match.Success) { throw ('Product member missing: ' + $name) }
    $match.Value
}
$wrapper = "using System;`nnamespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {`n" + ($bodies -join "`n") + "`n} }`n"
[IO.File]::WriteAllText($generated, $wrapper, [Text.UTF8Encoding]::new($false))
$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
& $compiler -nologo -utf8output -codepage:65001 -langversion:5 "-out:$executable" $generated (Join-Path $PSScriptRoot 'RecoveryChallengeModeTests.cs')
if ($LASTEXITCODE -ne 0) { throw 'Recovery challenge compile failed.' }
$result = @(& $executable)
$testExit = $LASTEXITCODE
$result | Tee-Object -FilePath (Join-Path $output 'test.log') | Write-Output
if ($testExit -ne 0 -or @($result | Where-Object { $_ -match '^checks=\d+ failures=0$' }).Count -ne 1) {
    throw 'Recovery challenge lifecycle test failed.'
}
[ordered]@{ passed=$true; nativeUnityExecution=$false; source=$sourceRoot; summary=$result;
    scope='Actual cache, lifecycle callbacks and hook installation with fixture Harmony registry and scene events; no native patch application.' } |
    ConvertTo-Json | Set-Content -LiteralPath (Join-Path $output 'result.json') -Encoding utf8NoBOM
} finally {
    for ($ancestor = $output; $ancestor; $ancestor = Split-Path -Parent $ancestor) {
        if ((Get-Item -LiteralPath $ancestor -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Cleanup reparse ancestor.' }
    }
    if ((Get-Acl -LiteralPath $output).Owner -ne $owner) { throw 'Output owner changed.' }
    $active = @(Get-CimInstance Win32_Process | Where-Object {
        $_.ProcessId -ne $PID -and ($_.ExecutablePath -like "$output\*" -or ($_.CommandLine -and $_.CommandLine.Contains($output)))
    })
    if ($active.Count) { throw 'Output has an active consumer.' }
    foreach ($path in @($generated, $executable)) {
        if (Test-Path -LiteralPath $path) {
            if ([IO.Path]::GetDirectoryName([IO.Path]::GetFullPath($path)) -ine $output -or
                ((Get-Item -LiteralPath $path -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) -or
                (Get-Acl -LiteralPath $path).Owner -ne $owner) { throw 'Generated output ownership changed.' }
            Remove-Item -LiteralPath $path -Force
        }
    }
    Write-Output 'RECOVERY_CHALLENGE_CLEANUP removed owned generated source/executable; retained results'
}
exit 0
