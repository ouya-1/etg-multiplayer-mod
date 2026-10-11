$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$source = Join-Path $PSScriptRoot 'ProbeSandboxPathObservation.cs'
$before = (Get-FileHash -LiteralPath $source).Hash
Add-Type -LiteralPath $source
$checks = 0
function Check([bool]$value, [string]$label) {
    if (-not $value) { throw "FAIL: $label" }
    $script:checks++
}
$directory = (Resolve-Path -LiteralPath $PSScriptRoot).Path
$observation = [ProbeSandboxPathObservation]::Observe($directory)
Check ($observation.succeeded -and $observation.finalNtPath.StartsWith('\Device\')) 'directory native path observed'
Check ($observation.path -ceq $directory -and $observation.win32Error -eq 0 -and
    $null -eq $observation.errorStage) 'successful observation retains path and no error'
$file = [ProbeSandboxPathObservation]::Observe($source)
Check ($file.succeeded -and $file.finalNtPath.EndsWith('\ProbeSandboxPathObservation.cs')) 'file metadata observed'
$missingPath = Join-Path $directory ('missing-' + [Guid]::NewGuid().ToString('N'))
$missing = [ProbeSandboxPathObservation]::Observe($missingPath)
Check (-not $missing.succeeded -and $missing.win32Error -in @(2,3) -and
    $missing.errorStage -eq 'open' -and $null -eq $missing.finalNtPath) 'missing path preserves native error'
Check (-not (Test-Path -LiteralPath $missingPath)) 'observation did not create missing path'
for ($i = 0; $i -lt 100; $i++) {
    Check ([ProbeSandboxPathObservation]::Observe($source).succeeded) 'repeated read-only observation'
}
Check ((Get-FileHash -LiteralPath $source).Hash -eq $before) 'source unchanged'
Write-Output "SANDBOX-PATH checks=$checks failures=0 nativeUnityExecution=false"
