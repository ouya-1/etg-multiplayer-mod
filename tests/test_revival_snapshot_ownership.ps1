param([switch]$TestOriginalOwnership)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$root = Split-Path $PSScriptRoot -Parent
$path = Join-Path $root 'src/EtgMultiplayerLifecycle.cs'
$before = (Get-FileHash -LiteralPath $path).Hash
$source = [IO.File]::ReadAllText($path)
$methods = ''
foreach ($boundary in @(
    @('        private void ProtectCoopPlayer(', '        private void DownLocalPlayer('),
    @('        private void RestoreCoopPlayer(', '        private void ApplyLocalCoopRevival('))) {
    $start = $source.IndexOf($boundary[0])
    $end = $source.IndexOf($boundary[1], [Math]::Max(0, $start))
    if ($start -lt 0 -or $end -le $start) { throw 'Revival source boundaries missing' }
    $methods += $source.Substring($start, $end - $start)
}
if ($TestOriginalOwnership) {
    $needle = 'bool ownsSnapshot = player.GetInstanceID() == coopProtectedPlayerId;'
    if (-not $methods.Contains($needle)) { throw 'Ownership mutation target missing' }
    $methods = $methods.Replace($needle, 'bool ownsSnapshot = true;')
}
$out = Join-Path $root ('build/revival-snapshot-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
if (Test-Path -LiteralPath $out) { throw 'Preserving existing evidence' }
$null = New-Item -ItemType Directory -Path $out
$harness = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'RevivalSnapshotOwnershipTests.cs'))
[IO.File]::WriteAllText((Join-Path $out 'Harness.cs'), $harness.Replace('// SOURCE_METHODS', $methods))
& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" -nologo -utf8output -langversion:5 "-out:$out/Harness.exe" (Join-Path $out 'Harness.cs')
if ($LASTEXITCODE -ne 0) { throw 'Harness compilation failed' }
$result = @(& (Join-Path $out 'Harness.exe'))
$exitCode = $LASTEXITCODE
$after = (Get-FileHash -LiteralPath $path).Hash
[ordered]@{
    sourceHashBefore = $before; sourceHashAfter = $after
    mutation = [bool]$TestOriginalOwnership; exitCode = $exitCode
    output = $result; nativeUnityExecution = $false
} | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $out 'result.json') -Encoding utf8
$result | Write-Output
Write-Output "Evidence: $out"
if ($before -ne $after) { throw 'Product source changed during test' }
if ($TestOriginalOwnership) {
    if ($exitCode -ne 1 -or $result -notcontains 'FAIL: replacement retains its own collision state') {
        throw 'Ownership mutation did not fail at the expected assertion'
    }
} elseif ($exitCode -ne 0) { throw 'Revival ownership regression failed' }
