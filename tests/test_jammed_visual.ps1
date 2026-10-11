param(
    [ValidateSet('None','FalseSuccess','ValueOnly','NoTickRepair','NoScopeReset','NoRestore','NoOverride','NoThrottle','NoTtl')]
    [string]$Mutation = 'None',
    [switch]$ExpectRegression
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 is required.' }
$project = Split-Path $PSScriptRoot -Parent
$out = Join-Path $project ('build\jammed-visual-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff') + '-' + $Mutation)
$null = New-Item -ItemType Directory -Path $out
foreach ($path in @((Join-Path $project 'src\EtgMultiplayerJammed.cs'), (Join-Path $PSScriptRoot 'JammedVisualTests.cs'), $PSCommandPath)) {
    Copy-Item -LiteralPath $path -Destination $out
}
$source = Get-Content -LiteralPath (Join-Path $out 'EtgMultiplayerJammed.cs') -Raw
function Block([string]$pattern, [switch]$Optional) {
    $match = [regex]::Match($source, $pattern)
    if (-not $match.Success) { if ($Optional) { return '' }; throw "Missing source: $pattern" }
    $open = $source.IndexOf('{', $match.Index)
    $depth = 1; $end = $open + 1
    while ($depth -gt 0 -and $end -lt $source.Length) {
        if ($source[$end] -eq '{') { $depth++ }
        elseif ($source[$end] -eq '}') { $depth-- }
        $end++
    }
    if ($depth -ne 0) { throw "Unbalanced source: $pattern" }
    $source.Substring($match.Index, $end - $match.Index)
}
$parts = @((Block '(?m)^        private sealed class JammedMirror\s*\{'))
foreach ($name in @('ApplyJammedMirror','MirrorJammedShader','ClearJammedMirrors','TickJammedClient')) {
    $parts += Block ("(?m)^        private (?:static )?(?:void|bool) $name\([^)]*\)\s*\{")
}
foreach ($name in @('JammedVisualCurrent','PrepareJammedShader')) {
    $parts += Block ("(?m)^        private (?:static )?bool $name\([^)]*\)\s*\{") -Optional
}
$methods = $parts -join "`n"
$needle = ''; $replacement = ''
$expectedFailure = 'FAIL: missing sprite remains pending'
switch ($Mutation) {
    'FalseSuccess' { $needle = 'if (!PrepareJammedShader(actor, mirror)) return;'; $replacement = 'if (!PrepareJammedShader(actor, mirror)) { mirror.applied = true; return; }' }
    'ValueOnly' { $needle = '&& JammedVisualCurrent(actor, mirror)'; $replacement = ''; $expectedFailure = 'FAIL: same state repairs material drift' }
    'NoTickRepair' { $needle = 'if (now >= mirror.nextVisualCheck)'; $replacement = 'if (!mirror.applied && now >= mirror.nextVisualCheck)'; $expectedFailure = 'FAIL: tick repairs applied state without new packet' }
    'NoScopeReset' {
        $needle = "mirror.shaderCaptured = false; // New native sprite owns its own baseline.`n                mirror.originalShader = null;"
        $replacement = '/* mutant: keep old baseline while still following the replacement sprite */'
        $expectedFailure = 'FAIL: replacement does not inherit old shader'
    }
    'NoRestore' { $needle = 'material.shader = mirror.originalShader;'; $replacement = '{ /* mutant: preserve control flow but omit restoration */ }'; $expectedFailure = 'FAIL: dejam restores original shader' }
    'NoOverride' { $needle = 'sprite.usesOverrideMaterial = true;'; $replacement = '{ /* mutant: omit material ownership */ }'; $expectedFailure = 'FAIL: late sprite recovers' }
    'NoThrottle' { $needle = 'mirror.nextVisualCheck = Time.unscaledTime + 0.5f;'; $replacement = 'mirror.nextVisualCheck = Time.unscaledTime;'; $expectedFailure = 'FAIL: failed visual retry is throttled' }
    'NoTtl' { $needle = 'now - mirror.storedAt > JammedMirrorTtl'; $replacement = 'false'; $expectedFailure = 'FAIL: missing actor expires even while pending' }
}
if ($needle) {
    $methods = $methods.Replace("`r`n", "`n")
    if (-not $methods.Contains($needle)) { throw "Mutation anchor missing: $Mutation" }
    $methods = $methods.Replace($needle, $replacement)
}
$template = Get-Content -LiteralPath (Join-Path $out 'JammedVisualTests.cs') -Raw
$generated = Join-Path $out 'Generated.cs'
$template.Replace('/* METHODS */', $methods) | Set-Content -LiteralPath $generated -Encoding utf8BOM
$exe = Join-Path $out 'tests.exe'
& (Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe') /nologo /utf8output /langversion:5 "/out:$exe" $generated
if ($LASTEXITCODE -ne 0) { throw 'Jammed visual harness compilation failed.' }
$output = & $exe 2>&1
$exit = $LASTEXITCODE
$output | Set-Content -LiteralPath (Join-Path $out 'output.txt') -Encoding utf8NoBOM
$passed = if ($ExpectRegression) { $exit -ne 0 -and @($output | ForEach-Object { "$_" }) -contains $expectedFailure } else { $exit -eq 0 }
Get-ChildItem -LiteralPath $out -File | ForEach-Object {
    [ordered]@{ name = $_.Name; bytes = $_.Length; sha256 = (Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash }
} | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $out 'manifest.json') -Encoding utf8NoBOM
[ordered]@{ passed = $passed; expectedRegression = [bool]$ExpectRegression; mutation = $Mutation; exitCode = $exit
    expectedFailure = $(if ($ExpectRegression) { $expectedFailure } else { $null })
    nativeUnityExecution = $false; evidence = $out; output = @($output) } |
    ConvertTo-Json -Depth 4 | Tee-Object -FilePath (Join-Path $out 'result.json')
if (-not $passed) { throw 'Jammed visual test did not meet expected outcome.' }
