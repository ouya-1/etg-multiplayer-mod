param([string]$PreviousManifest, [switch]$Mutations)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$project = Split-Path -Parent $PSScriptRoot
$run = Join-Path $project ('build/rescue-hud-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$inputs = Join-Path $run 'inputs'
$null = New-Item -ItemType Directory -Path $inputs
$previous = if ($PreviousManifest) { @(Get-Content -LiteralPath $PreviousManifest -Raw | ConvertFrom-Json) } else { @() }
$manifest = foreach ($name in @('src/EtgMultiplayerLifecycle.cs','src/EtgMultiplayerNames.cs','src/EtgMultiplayerHud.cs',
    'tests/RescueHudTests.cs','tests/test_rescue_hud.ps1')) {
    $source = Join-Path $project $name
    if ($PreviousManifest -and $name.StartsWith('src/')) {
        $match = @($previous | Where-Object { $_.source -eq $source })
        if ($match.Count -ne 1) { throw "Previous source missing: $source" }
        $source = $match[0].snapshot
        if ((Get-FileHash -LiteralPath $source).Hash -ne $match[0].sha256) { throw "Previous source hash: $source" }
    }
    $target = Join-Path $inputs (Split-Path $name -Leaf)
    Copy-Item -LiteralPath $source -Destination $target
    [pscustomobject]@{source=$source; sha256=(Get-FileHash -LiteralPath $target).Hash}
}
$parts = [Collections.Generic.List[string]]::new()
$parts.Add('using System; using System.Collections.Generic; using UnityEngine; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {')
foreach ($item in @(
    @('EtgMultiplayerLifecycle.cs','CoopHudRects'),
    @('EtgMultiplayerLifecycle.cs','DrawCoopLife'),
    @('EtgMultiplayerNames.cs','DrawRescueHints'),
    @('EtgMultiplayerHud.cs','WorldToHud'),
    @('EtgMultiplayerHud.cs','FitHudLabel'))) {
    $source = Get-Content -LiteralPath (Join-Path $inputs $item[0]) -Raw
    $matches = [regex]::Matches($source, '(?ms)^        (?:private|internal) [^\r\n]*\b' + $item[1] + '\([^)]*\).*?^        \}')
    if ($matches.Count -eq 0 -and -not ($PreviousManifest -and $item[1] -eq 'CoopHudRects')) { throw "Extraction missing: $($item[1])" }
    foreach ($match in $matches) { $parts.Add($match.Value) }
}
$parts.Add('} }')
$original = $parts -join "`r`n"
function Test-Compiled([string]$Name,[string]$Source,[bool]$Mutated) {
    $file=Join-Path $run "$Name.cs"
    $exe=Join-Path $run "$Name.exe"
    [IO.File]::WriteAllText($file,$Source)
    & "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" -nologo -utf8output -langversion:5 "-out:$exe" `
        $file (Join-Path $inputs 'RescueHudTests.cs') 2>&1 | Set-Content -LiteralPath (Join-Path $run "$Name-compile.log")
    if ($LASTEXITCODE -ne 0) { throw "HUD compilation failed: $run" }
    $result=@(& $exe)
    $exit=$LASTEXITCODE
    $result | Set-Content -LiteralPath (Join-Path $run "$Name.log")
    if ($Mutated) {
        if ($exit -eq 0 -or -not ($result -match '^FAIL:')) { throw "Mutation survived: $Name" }
    } elseif ($exit -ne 0) { throw "HUD regression failed: $run" }
    $result
}
$baseline=@(Test-Compiled baseline $original $false)
$baseline
$count=0
if ($Mutations) {
    foreach ($pair in @(
        @('y + 24f * scale','y + 20f * scale'),
        @('y + 32f * scale','y + 24f * scale'),
        @('pixels.xMax - width','pixels.xMax'),
        @('Screen.height - pixels.yMax','0f'),
        @('progress.width *= Mathf.Clamp01(pair.Value.progress / RescueDuration);','progress.width *= 1f;'),
        @('GUI.DrawTexture(progress, Texture2D.whiteTexture);',''),
        @('FitHudLabel(DisplayName(pair.Key))','DisplayName(pair.Key)'),
        @('if (localDowned)','if (false)'))) {
        if (-not $original.Contains($pair[0])) { throw "Missing HUD mutation anchor: $($pair[0])" }
        $null=Test-Compiled ("mutation-" + (++$count)) ($original.Replace($pair[0],$pair[1])) $true
    }
}
[pscustomobject]@{passed=$true; baseline=$baseline; mutations=$count; nativeUnityExecution=$false; sourceManifest=@($manifest)} |
    ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $run 'summary.json') -Encoding utf8
Write-Output "EVIDENCE $run"
