$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$root = Split-Path -Parent $PSScriptRoot
$out = Join-Path $root ('build/pause-menu-rows-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$null = New-Item -ItemType Directory -Path $out
$keys = [IO.File]::ReadAllText((Join-Path $root 'src\EtgMultiplayerKeyOptions.cs'))
$checks = 0
if (-not $keys.Contains('control.transform.localScale = prefab.transform.localScale;')) {
    throw 'Key option rows no longer copy the native prefab local scale'
}
$checks++
[ordered]@{ passed = $true; nativeUnityExecution = $false; wiringChecks = $checks } |
    ConvertTo-Json | Set-Content -LiteralPath (Join-Path $out 'result.json') -Encoding utf8
Write-Output "PAUSE-MENU-ROWS PASS checks=$checks $out (source wiring; rendered size needs the native pause photo)"
