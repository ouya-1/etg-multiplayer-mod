param([string]$Output)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required.' }
$project = Split-Path -Parent $PSScriptRoot
$game = Split-Path -Parent $project
if (-not $Output) { $Output = Join-Path $project ('local/lease-visual-inputs-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff')) }
if (Test-Path -LiteralPath $Output) { throw 'Fresh output directory required.' }
[void](New-Item -ItemType Directory -Path $Output)
$ownedPattern = '^EtgMultiplayer(ReplicaParts|EnemyVisuals|EnemyReplicaLifecycle|BossPresentationLifetime|BeholsterCharge.*|MeduziMuzzle|CannonbalrogEyes|CannonbalrogSmoke.*|MineFlayerTrail.*|MineFlayerVisuals|MimicBeam.*|BashelliskDeath.*|DemonWallDeath.*|StatueEye.*|StatueTrail.*)\.cs$'
$testPattern = 'Beholster|BossDeath|BossStatue|ReplicaPart|Mimic|Statue|MineFlayer|Meduzi|Cannonbalrog|Lease|Bashellisk|DemonWall|ReplicaLifecycle'
$sourceDir = Join-Path $Output 'before-src'
$testDir = Join-Path $Output 'before-tests'
[void](New-Item -ItemType Directory -Path $sourceDir,$testDir)
$source = @(Get-ChildItem -LiteralPath (Join-Path $project 'src') -File -Filter '*.cs' | Sort-Object Name | ForEach-Object {
    $owned = $_.Name -match $ownedPattern
    if ($owned) { Copy-Item -LiteralPath $_.FullName -Destination (Join-Path $sourceDir $_.Name) }
    [ordered]@{path=('src/' + $_.Name);sha256=(Get-FileHash -LiteralPath $_.FullName).Hash;owned=$owned;length=$_.Length}
})
$tests = @(Get-ChildItem -LiteralPath $PSScriptRoot -File | Where-Object { $_.Name -match $testPattern } | Sort-Object Name | ForEach-Object {
    Copy-Item -LiteralPath $_.FullName -Destination (Join-Path $testDir $_.Name)
    [ordered]@{path=('tests/' + $_.Name);sha256=(Get-FileHash -LiteralPath $_.FullName).Hash;length=$_.Length}
})
$auditRoot = Join-Path $project 'local/sync-audit-20261009-000500'
$names = 'summary.txt','index.json','audit-validation.json','findings.jsonl','reviewed-coverage.jsonl','mechanisms.json','test-plan.json','timing-budget.json'
$auditHashes = @($names | ForEach-Object {
    $p = Join-Path $auditRoot $_
    [ordered]@{name=$_;sha256=(Get-FileHash -LiteralPath $p).Hash;length=(Get-Item -LiteralPath $p).Length}
})
function SmallJson([string]$name) {
    $path = Join-Path $auditRoot $name
    if ((Get-Item -LiteralPath $path).Length -gt 2MB) { throw ('Bounded JSON input exceeded: ' + $name) }
    Get-Content -LiteralPath $path -Raw | ConvertFrom-Json
}
$index = SmallJson 'index.json'
$validation = SmallJson 'audit-validation.json'
$mechanisms = SmallJson 'mechanisms.json'
$plan = SmallJson 'test-plan.json'
$timing = SmallJson 'timing-budget.json'
$group = @($mechanisms.groups | Where-Object { $_.allocation.ownership -eq 'lease-aware-visual' })
if ($group.Count -ne 1) { throw 'Lease mechanism not uniquely identified.' }
$selectedGroup = [ordered]@{}
foreach ($p in $group[0].PSObject.Properties) {
    if ($p.Name -eq 'candidatePopulation') { $selectedGroup.candidatePopulationCount = @($p.Value).Count }
    else { $selectedGroup[$p.Name] = $p.Value }
}
$reviews = @(Get-Content -LiteralPath (Join-Path $auditRoot 'reviewed-coverage.jsonl') | ForEach-Object {
    if ($_ -match 'wall-death-geometry|lease-aware-visual|Meduzi|Cannonbalrog|Bashellisk|MimicBeam|MineFlayer|Statue') { $_ | ConvertFrom-Json }
})
$findings = @(Get-Content -LiteralPath (Join-Path $auditRoot 'findings.jsonl') | ForEach-Object {
    if ($_ -match 'wall|lease|Meduzi|Cannonbalrog|Bashellisk|MimicBeam|MineFlayer|Statue|material|particle|trail') { $_ | ConvertFrom-Json }
})
$selected = [ordered]@{mechanism=$selectedGroup;cases=@($plan.cases | Where-Object mechanism -eq 'lease-aware-visual');
    reviews=$reviews;findings=$findings;validationChecks=$validation.checks;validationCounts=$validation.counts;
    completionCeiling=$validation.completionCeiling;timingEdges=$timing.edges;measurementsPerformed=$timing.measurementsPerformed;nativeProbe=$timing.nativeProbe;
    auditIndexHash=(Get-FileHash -LiteralPath (Join-Path $auditRoot 'index.json')).Hash}
$selected | ConvertTo-Json -Depth 30 | Set-Content -LiteralPath (Join-Path $Output 'selected-audit-inputs.json') -Encoding utf8NoBOM
$protected = @(Get-ChildItem -LiteralPath (Join-Path $game 'EtG_Data/Managed'),(Join-Path $game 'BepInEx/core') -File -Filter '*.dll' | ForEach-Object {
    [ordered]@{path=$_.FullName;sha256=(Get-FileHash -LiteralPath $_.FullName).Hash;length=$_.Length}
})
$installed = Join-Path $game 'BepInEx/plugins/EtgMultiplayerMod.dll'
$protected += [ordered]@{path=$installed;sha256=(Get-FileHash -LiteralPath $installed).Hash;length=(Get-Item -LiteralPath $installed).Length}
$protocolPath = Join-Path $project 'src/EtgMultiplayerProtocol.cs'
$protocolText = Get-Content -LiteralPath $protocolPath -Raw
$protocolLines = @($protocolText -split '\r?\n' | Where-Object { $_ -match 'const.*(Revision|Version)' })
$variants = @(
    [ordered]@{name='detached body parts';chain='host Body samples -> BossPartsWire -> admission -> detached sprite pose + selective existing hitbox -> expiry/remove/floor';risk='actor reuse, stale render and hitboxes, replacement definition';exception='existing shared-head hitbox is not pure cosmetic and must retain guarded hit authority, not native AI cloning'},
    [ordered]@{name='Beholster charge';chain='native PlayVfx capture -> bounded source lease -> wire -> controlled sprite -> end/expiry';risk='pool identity/reuse, late join';exception='unsupported authored pools fail closed'},
    [ordered]@{name='Meduzi muzzle';chain='native VFXPool scope -> exact SpawnVFX -> finalizer -> charge transport -> sprite lifecycle';risk='pool reuse and interrupted/nested scope';exception='single authored root sprite only'},
    [ordered]@{name='Cannonbalrog eyes';chain='named flash/loop pool -> live roots -> charge wire -> independent eyes/end';risk='two independent named resources and owner replacement';exception='ambiguous duplicate names rejected'},
    [ordered]@{name='Cannonbalrog smoke';chain='native particle capture -> particle identity/codec/sender -> assembler -> external-displacement replay -> finish';risk='reorder, whole snapshots, particle incarnation and terminal loss';exception='unsupported particle/resource modes fail closed'},
    [ordered]@{name='MineFlayer trail';chain='native captured trail samples -> host/sender/wire -> replay mesh -> expiry/end';risk='detached transform, pool reuse, mesh lifetime';exception='cannot infer trail from body animation'},
    [ordered]@{name='Statue eyes and trail';chain='separate authored eye sprite and trail resource -> transport -> explicit pose/mesh/end';risk='lease teardown after owner removal and recovery';exception='battle eyes not proved by intro or body sprite'},
    [ordered]@{name='Mimic beam';chain='host sampled geometry -> id+sequence assembler -> resource-resolved replica mesh -> terminal';risk='multi-generation fragmentation/loss/conflict';exception='existing candidate must be regression protected, not rewritten'},
    [ordered]@{name='Bashellisk death material';chain='captured renderer/material instances + catalog -> wire -> resource resolution -> owned material -> terminal';risk='override identity and unused slots';exception='truly unused empty material slots permitted'},
    [ordered]@{name='DemonWall death';chain='captured part resource + geometry -> wire -> resource resolution -> transform-before-mesh -> terminal';risk='shadow resource resolution separate from geometry';exception='geometry order does not establish resource catalog correctness'}
)
$matrix = [ordered]@{createdAt=(Get-Date -Format o);task='task_f88837d50b08';dispatch='ctx_d7e573caba2d';phase='input-freeze-before-product-edits';
    overallGroups=@($mechanisms.groups | ForEach-Object { [ordered]@{name=$_.allocation.ownership;owner=$(if ($_.allocation.ownership -eq 'lease-aware-visual') { 'this-worker' } else { 'coordinator-or-other-worker' });status='not implicitly closed by visual scope'} });
    variants=$variants;faults=@('reorder','loss','conflicting duplicate','sequence wrap','expiry','budget saturation','pool reuse','owner disappearance','floor transition','recovery');
    authority='Host selects resources and state; new visual replicas must not clone native AI/damage/collision/event components; retain and separately characterize existing authorized hitbox exceptions';
    nativeBoundary='Unity runtime, true pooling, actual GPU mesh/material/particle behavior and gameplay are not executed';
    implementationBoundary='Only owned product files and dedicated tests; shared Mod/World/Protocol/tooling integration is proposed to coordinator';
    protocolImpact='none planned; current input identities recorded; any wire semantic change requires coordinator revision';
    budget='Retain existing per-family caps, expiry and bounded sender budgets; derive exact values from product tests, no native performance claim';
    validation='actual-product execution, paired failing original/fixed assertions, candidate mutation suites, read-only real API compile and metadata probes';
    rollback='reverse only confirmed owned deltas plus coordinator-approved integrations, never unrelated sources or installed/native files';
    originalAuditCases=@($selected.cases).Count}
$matrix | ConvertTo-Json -Depth 12 | Set-Content -LiteralPath (Join-Path $Output 'implementation-matrix.json') -Encoding utf8NoBOM
[ordered]@{createdAt=(Get-Date -Format o);project=$project;task='task_f88837d50b08';dispatch='ctx_d7e573caba2d';
    protocolLines=$protocolLines;sources=$source;tests=$tests;audit=$auditHashes;protected=$protected;
    script=[ordered]@{path=$PSCommandPath;sha256=(Get-FileHash -LiteralPath $PSCommandPath).Hash};
    command=$MyInvocation.Line;gameLaunch=$false;deploy=$false;nativeExecution=$false
} | ConvertTo-Json -Depth 10 | Set-Content -LiteralPath (Join-Path $Output 'inputs.json') -Encoding utf8NoBOM
Write-Output ('LEASE-VISUAL-FREEZE ' + $Output)
Write-Output ('sources=' + $source.Count + '; owned=' + @($source | Where-Object owned).Count + '; tests=' + $tests.Count + '; protected=' + $protected.Count + '; plannedCases=' + @($selected.cases).Count)
$protocolLines
$selectedGroup | ConvertTo-Json -Depth 8
