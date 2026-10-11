$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 is required.' }
$project = Split-Path $PSScriptRoot -Parent
$script = Join-Path $project 'tools\prune_build_runtime.ps1'
$out = Join-Path $project ('build\runtime-prune-test-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$null = New-Item -ItemType Directory -Path $out
Copy-Item -LiteralPath $script,$PSCommandPath -Destination $out
$script = Join-Path $out 'prune_build_runtime.ps1'
$script:checks = 0
function Check([bool]$Condition, [string]$Label) {
    $script:checks++
    if (-not $Condition) { throw "FAIL: $Label" }
}
function Put([string]$Path, [string]$Text = 'same-core-bytes') {
    $null = New-Item -ItemType Directory -Path (Split-Path $Path -Parent) -Force
    [IO.File]::WriteAllText($Path, $Text)
}
function Fixture([string]$Name) {
    $game = Join-Path $out $Name
    $root = Join-Path $game 'project'
    $build = Join-Path $root 'build'
    $file = Join-Path $build 'real-play-20260930-100000-000\A\BepInEx\core\BepInEx.dll'
    $source = Join-Path $game 'BepInEx\core\BepInEx.dll'
    Put $source
    Put $file
    $plan = (& $script -ProjectRoot $root | ConvertFrom-Json).plan
    return @{ root = $root; build = $build; file = $file; source = $source; plan = $plan }
}
function Reject([hashtable]$Fixture, [string]$Pattern) {
    $rejected = $false
    try { $null = & $script -ProjectRoot $Fixture.root -ApplyPlan $Fixture.plan }
    catch { $rejected = $_.Exception.Message -match $Pattern }
    Check $rejected "reject $Pattern"
    Check (Test-Path -LiteralPath $Fixture.file) 'preflight failure deletes nothing'
}

$f = Fixture 'normal'
Check (Test-Path -LiteralPath $f.file) 'planning is nondestructive'
$batch = Split-Path (Split-Path (Split-Path (Split-Path $f.file -Parent) -Parent) -Parent) -Parent
$protected = @(
    (Join-Path $batch 'A\player.log'),
    (Join-Path $batch 'A\save\SlotA.save'),
    (Join-Path $batch 'A\BepInEx\plugins\EtgMultiplayerMod.dll'),
    (Join-Path $batch 'real-save-backup\SlotA.save'),
    (Join-Path $batch 'inputs\fixture.cs'),
    (Join-Path $batch 'result.json'),
    (Join-Path $f.build 'real-play-20261001-100000-000\A\BepInEx\core\BepInEx.dll')
)
foreach ($file in $protected) { Put $file }
$plan = & $script -ProjectRoot $f.root | ConvertFrom-Json
Check ($plan.count -eq 1) 'only old identical dependency is a candidate'
$result = & $script -ProjectRoot $f.root -ApplyPlan $plan.plan | ConvertFrom-Json
Check ($result.status -eq 'COMPLETE' -and $result.deletedCount -eq 1) 'apply records one deletion'
Check (-not (Test-Path -LiteralPath $f.file)) 'candidate removed'
Check (Test-Path -LiteralPath $f.source) 'retained source unchanged'
foreach ($file in $protected) { Check (Test-Path -LiteralPath $file) "retain $file" }
$receipt = Get-Content -LiteralPath $result.result -Raw | ConvertFrom-Json
Check ($receipt.deletedLogicalBytes -eq 15 -and $receipt.deleted[0].source -eq $f.source) 'receipt has exact bytes and rebuild source'

$f = Fixture 'target-drift'
Put $f.file 'changed'
Reject $f 'Preflight identity changed'
$f = Fixture 'source-drift'
Put $f.source 'changed'
Reject $f 'Preflight identity changed'
$f = Fixture 'duplicate'
$p = Get-Content -LiteralPath $f.plan -Raw | ConvertFrom-Json
$p.candidates = @($p.candidates[0], $p.candidates[0]); $p.count = 2
$p | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath $f.plan -Encoding utf8NoBOM
Reject $f 'Duplicate target'
$f = Fixture 'escape'
$p = Get-Content -LiteralPath $f.plan -Raw | ConvertFrom-Json
$p.candidates[0].path = $f.source
$p | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath $f.plan -Encoding utf8NoBOM
Reject $f 'Path escaped intended root'
$f = Fixture 'protected'
$p = Get-Content -LiteralPath $f.plan -Raw | ConvertFrom-Json
$p.candidates[0].path = Join-Path $f.build 'real-play-20260930-100000-000\A\player.log'
Put $p.candidates[0].path
$p | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath $f.plan -Encoding utf8NoBOM
Reject $f 'Protected runtime content'
$f = Fixture 'junction'
$p = Get-Content -LiteralPath $f.plan -Raw | ConvertFrom-Json
$link = Join-Path $f.build 'real-play-20260929-100000-000'
$null = New-Item -ItemType Junction -Path $link -Target (Split-Path $f.source -Parent)
$p.candidates[0].path = Join-Path $link 'BepInEx.dll'
$p | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath $f.plan -Encoding utf8NoBOM
Reject $f 'Reparse path refused'
Check (Test-Path -LiteralPath $f.source) 'junction source remains intact'

[ordered]@{ status = 'PASS'; checks = $script:checks; evidence = $out
    nativeGameLaunched = $false } | ConvertTo-Json |
    Tee-Object -FilePath (Join-Path $out 'result.json')
