$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$project = Split-Path -Parent $PSScriptRoot
$run = Join-Path $project ('build/boss-child-outlines-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$null = New-Item -ItemType Directory -Path $run
$source = Join-Path $project 'src/EtgMultiplayerBossChildren.cs'
$fixture = Join-Path $PSScriptRoot 'BossChildOutlineTests.cs'
Copy-Item -LiteralPath $source, $fixture, $PSCommandPath -Destination $run
$text = Get-Content -LiteralPath (Join-Path $run 'EtgMultiplayerBossChildren.cs') -Raw
function Extract([string]$Pattern) {
    $matches = [regex]::Matches($text, $Pattern)
    if ($matches.Count -ne 1) { throw "Extraction mismatch: $Pattern" }
    $matches[0].Value
}
$part = Extract '(?ms)^        private sealed class BossChildView\s*\{.*?^        \}'
$method = Extract '(?ms)^        private static void SetBossChildOutlineVisibility\(.*?^        \}'
$tick = Extract '(?ms)^        private void TickBossChildren\(\).*?^        \}'
if (-not $tick.Contains('SetBossChildOutlineVisibility(part, shown);') -or
    $tick.Contains('ToggleOutlineRenderers') -or $tick.Contains('GetComponentsInChildren')) {
    throw 'Tick must use the owned outline cache without hierarchy scans'
}
$code = 'using UnityEngine; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {' + $part + $method + '} }'
$csc = "$env:WINDIR/Microsoft.NET/Framework64/v4.0.30319/csc.exe"
function Run-Case([string]$Name, [string]$Code, [string]$Expected = '') {
    $file = Join-Path $run "$Name.cs"
    $exe = Join-Path $run "$Name.exe"
    [IO.File]::WriteAllText($file, $Code)
    & $csc -nologo -codepage:65001 -langversion:5 "-out:$exe" $file (Join-Path $run 'BossChildOutlineTests.cs') 2>&1 |
        Set-Content -LiteralPath (Join-Path $run "$Name-compile.log")
    if ($LASTEXITCODE -ne 0) { throw "Compilation failed: $Name" }
    $output = & $exe 2>&1 | Out-String
    $exitCode = $LASTEXITCODE
    $output | Set-Content -LiteralPath (Join-Path $run "$Name.log")
    if ($Expected) {
        if ($exitCode -eq 0 -or -not $output.Contains($Expected)) { throw "Mutant survived: $Name" }
        Write-Host "MUTATION-REJECTED $Name"
    } elseif ($exitCode -ne 0) { throw $output } else { Write-Host $output.Trim() }
}
Run-Case 'baseline' $code
$managed = Join-Path (Split-Path -Parent $project) 'EtG_Data/Managed'
$references = @('mscorlib.dll', 'System.dll', 'System.Core.dll', 'Assembly-CSharp.dll',
    'Assembly-CSharp-firstpass.dll', 'UnityEngine.dll', 'UnityEngine.CoreModule.dll',
    'UnityEngine.PhysicsModule.dll', 'UnityEngine.Physics2DModule.dll') |
    ForEach-Object { '-r:' + (Join-Path $managed $_) }
& $csc -noconfig -nologo -nostdlib+ -langversion:5 -target:library `
    "-out:$(Join-Path $run 'real-engine-api.dll')" @references (Join-Path $run 'baseline.cs') 2>&1 |
    Set-Content -LiteralPath (Join-Path $run 'real-engine-api-compile.log')
if ($LASTEXITCODE -ne 0) { throw 'Boss child outline real engine API compilation failed' }
Write-Host 'REAL-ENGINE-API-COMPILE PASS nativeUnityExecution=False'
$mutations = @(
    @('rescan', 'part.outlineOwner != part.sprite', 'true', 'FAIL one hierarchy scan per view'),
    @('no-replacement', 'part.outlineOwner != part.sprite', 'part.replicaOutlineChildren == null', 'FAIL view replacement refreshes cache'),
    @('exclude-inactive', '<tk2dBaseSprite>(true)', '<tk2dBaseSprite>(false)', 'FAIL inactive outlines included'),
    @('touch-ordinary', 'child != null && child.IsOutlineSprite', 'child != null', 'FAIL nonoutline and native source unchanged'),
    @('hide-ignored', 'child.renderer.enabled = shown;', 'child.renderer.enabled = true;', 'FAIL visibility every frame'),
    @('wrong-owner', 'part.sprite.GetComponentsInChildren', 'part.source.GetComponentsInChildren', 'FAIL all owned outlines shown')
)
foreach ($m in $mutations) {
    if (-not $code.Contains($m[1])) { throw "Mutation target missing: $($m[0])" }
    Run-Case $m[0] $code.Replace($m[1], $m[2]) $m[3]
}
Get-ChildItem -LiteralPath $run -File | Where-Object Extension -in '.cs', '.ps1' |
    Get-FileHash | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $run 'inputs.json')
Write-Output "BOSS-CHILD-OUTLINE-EVIDENCE $run"
