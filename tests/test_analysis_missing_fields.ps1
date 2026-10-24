#Requires -Version 7.0
param([string]$Root = '.')
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path -LiteralPath $Root).Path
$path = Join-Path $root 'tests/analyze_probe_experience.ps1'
$text = [IO.File]::ReadAllText($path)
$start = $text.IndexOf('$script:MissingFrameFields', [StringComparison]::Ordinal)
$end = $text.IndexOf('function FrameSummary', [StringComparison]::Ordinal)
if ($start -lt 0 -or $end -le $start) { throw 'FrameField helper block not found.' }
$invariant = [Globalization.CultureInfo]::InvariantCulture
. ([scriptblock]::Create($text.Substring($start, $end - $start)))
$checks = 0
function Check([bool]$condition, [string]$message) {
    if (-not $condition) { throw ('FAIL ' + $message) }
    $script:checks++
}
$partial = [pscustomobject]@{
    count=3; fpsFromMeanInterval=60.0; p95=16.0; p99=17.0; max=20.0; over100Ms=0
}
$marker = FrameText $partial 'over50Ms' 'int'
Check ($marker -eq '<missing:over50Ms>') 'missing property is an explicit reading, not a throw'
Check (@($script:MissingFrameFields) -contains 'over50Ms') 'missing property is recorded'
$dict = [ordered]@{count=1; over50Ms=4}
Check ((FrameText $dict 'over50Ms' 'int') -eq '4') 'dictionary key remains readable'
Check ((FrameText $null 'over50Ms' 'int') -eq 'null') 'null frame remains explicit unknown'
$out = Join-Path $root ('build/analysis-missing-field-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$null = New-Item -ItemType Directory -Path $out
$result = [pscustomobject]@{schema=1; status='PASS'; checks=$checks; missing=@($script:MissingFrameFields); nativeExecution=$false}
$result | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $out 'result.json') -Encoding utf8NoBOM
Write-Output ('ANALYSIS-MISSING-FIELD PASS checks=' + $checks + ' out=' + $out)
