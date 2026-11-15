param([switch]$SkipMutations)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 is required.' }
$project = Split-Path $PSScriptRoot -Parent
$out = Join-Path $project ('build\enemy-presence-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$null = New-Item -ItemType Directory -Path $out
foreach ($path in @('src\EtgMultiplayerMod.cs','src\EtgMultiplayerWorld.cs','src\EtgMultiplayerProtocol.cs',
    'tests\RealPlayCombat.cs','tests\EnemyPresenceTests.cs','tests\test_enemy_presence.ps1')) {
    Copy-Item -LiteralPath (Join-Path $project $path) -Destination $out
}
$mod = Get-Content -LiteralPath (Join-Path $out 'EtgMultiplayerMod.cs') -Raw
$world = Get-Content -LiteralPath (Join-Path $out 'EtgMultiplayerWorld.cs') -Raw
$template = Get-Content -LiteralPath (Join-Path $out 'EnemyPresenceTests.cs') -Raw
function Block([string]$source, [string]$pattern) {
    $match = [regex]::Match($source, $pattern)
    if (-not $match.Success) { throw "Missing source: $pattern" }
    $open = $source.IndexOf('{', $match.Index); $end = $open + 1; $depth = 1
    while ($end -lt $source.Length -and $depth -gt 0) {
        if ($source[$end] -eq '{') { $depth++ }
        elseif ($source[$end] -eq '}') { $depth-- }
        $end++
    }
    if ($depth -ne 0) { throw "Unbalanced source: $pattern" }
    $source.Substring($match.Index, $end - $match.Index)
}
$parts = @()
foreach ($name in @('EnemyState','EnemySample')) {
    $parts += Block $mod "(?m)^        private sealed class $name\s*\{"
}
$parts += Block $world '(?m)^        private sealed class PendingEnemyPose\s*\{'
foreach ($name in @('ApplyEnemyPresence','GetEnemySample','IsEnemySampleNewer','HandleEnemySnap')) {
    $parts += Block $mod "(?m)^        private (?:static )?\w+ $name\([^)]*\)\s*\{"
}
$flags = [regex]::Matches($mod, '(?m)^        private const byte EnemySnap(?:Flag\w+|DefinedFlags)\s*=[^;]+;')
if ($flags.Count -ne 9) { throw 'Expected eight flags and their defined mask.' }
$parts += @($flags | ForEach-Object { $_.Value })
$recordSize = [regex]::Match($mod, '(?m)^        private const int EnemySnapshotRecordSize\s*=[^;]+;')
if (-not $recordSize.Success) { throw 'Missing current snapshot record size.' }
$parts += $recordSize.Value
$encoder = [regex]::Match($mod, '(?s)                bool inactive = !a\.gameObject\.activeInHierarchy;.*?pkt\[off \+ 6\] = .*?;')
if (-not $encoder.Success) { throw 'Missing actual host encoder.' }
$pending = Block $mod '(?m)^            if \(pendingEnemyPoses.TryGetValue\(id, out pose\)\)'
$tick = Block $mod '(?m)^        private void TickEnemyGhosts\(float dt\)'
if ($tick -notmatch 'if \(st.lastPacket < -50f\) continue;[^\r\n]*\r?\n\s*ApplyEnemyPresence\(st\);') {
    throw 'Tick must repair presence after the first-snapshot guard.'
}
$protocol = Get-Content -LiteralPath (Join-Path $out 'EtgMultiplayerProtocol.cs') -Raw
if ($protocol -notmatch 'public const byte Revision = [1-9][0-9]*;') { throw 'Missing negotiated wire revision.' }
$combat = Block (Get-Content -LiteralPath (Join-Path $out 'RealPlayCombat.cs') -Raw) '(?m)^    private List<AIActor> CombatEnemies\(RoomHandler room\)'
foreach ($name in @('Microsoft.CodeAnalysis.dll', 'Microsoft.CodeAnalysis.CSharp.dll')) {
    Add-Type -Path (Join-Path $PSHOME $name)
}
$combatRoot = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText("class FixtureCombat { $combat }").GetRoot()
$filterConditions = @('actor == null', '!actor.gameObject.activeInHierarchy', 'actor.healthHaver == null',
    'actor.healthHaver.IsDead', 'actor.IsGone', 'actor.CompanionOwner != null || actor.GetComponent<CompanionController>() != null')
$filter = @($combatRoot.DescendantNodes() | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and
    $filterConditions -ccontains $_.Condition.ToString()
} | ForEach-Object { '(' + $_.Condition.ToString() + ')' })
if ($filter.Count -ne $filterConditions.Count) { throw 'Missing actual combat eligibility predicates.' }
$generated = $template.Replace('/* PRODUCT */', ($parts -join "`n")).
    Replace('/* ENCODER */', $encoder.Value).Replace('/* PENDING */', "PendingEnemyPose pose;`n" + $pending).
    Replace('/* COMBAT FILTER */', ($filter -join ' || '))
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
function Run-Case([string]$name, [string]$source, [string]$expected = '') {
    $file = Join-Path $out "$name.cs"; $exe = Join-Path $out "$name.exe"
    $source | Set-Content -LiteralPath $file -Encoding utf8BOM
    $compile = & $compiler /nologo /utf8output /langversion:5 "/out:$exe" $file 2>&1
    $compile | Set-Content -LiteralPath (Join-Path $out "$name-compile.txt") -Encoding utf8NoBOM
    if ($LASTEXITCODE -ne 0) { throw "Compile failed $name : $compile" }
    $output = @(& $exe 2>&1 | ForEach-Object { "$_" }); $exit = $LASTEXITCODE
    $output | Set-Content -LiteralPath (Join-Path $out "$name-output.txt") -Encoding utf8NoBOM
    if ($expected) {
        if ($exit -eq 0 -or -not ($output | Where-Object { $_.StartsWith("FAIL $expected") })) {
            throw "Mutation not detected: $name : $output"
        }
    } elseif ($exit -ne 0) { throw "Baseline failed: $output" }
    [ordered]@{ name = $name; exitCode = $exit; expectedFailure = $expected; output = $output }
}
$results = @((Run-Case 'baseline' $generated))
if (-not $SkipMutations) {
    $mutations = @(
        @('encode','a.IsGone ? EnemySnapFlagGone : 0','0','encoder preserves independent authority bits'),
        @('decode','s.gone = (flags & EnemySnapFlagGone) != 0;','s.gone = false;','live presence round trip'),
        @('live','st.gone = s.gone;','st.gone = false;','live presence round trip'),
        @('pending','pose.gone = s.gone;','pose.gone = false;','pending pose carries gone'),
        @('adopt','st.gone = pose.gone;','st.gone = false;','late spawn adopts native presence'),
        @('apply','state.actor.IsGone = state.gone;','state.actor.IsGone = false;','live presence round trip'),
        @('conflate','state.actor.IsGone = state.gone;','state.actor.IsGone = !state.hittable;','live presence round trip'),
        @('client','!IsClient || state == null','state == null','host state is never overwritten'),
        @('floor','state.floor != myFloor || ','','old floor is never applied'),
        @('unsampled','state.lastPacket < -50f','false','no sample preserves native state'),
        @('stale','if (!IsEnemySampleNewer(s.seq, st.sampleSeq))','if (false)','stale sample cannot resurrect'),
        @('pending-stale','if (!IsEnemySampleNewer(s.seq, pose.seq))','if (false)','pending stale cannot clear gone'),
        @('spawn-apply','ApplyEnemyPresence(st);','/* omitted */','late spawn adopts native presence'),
        @('inactive-encode','inactive ? EnemySnapFlagInactive : 0','0','inactive authority is not published as active'),
        @('inactive-decode','s.inactive = (flags & EnemySnapFlagInactive) != 0;','s.inactive = false;','live activity round trip'),
        @('inactive-live','st.inactive = s.inactive;','st.inactive = false;','live activity round trip'),
        @('inactive-pending','pose.inactive = s.inactive;','pose.inactive = false;','pending carries activity'),
        @('inactive-adopt','st.inactive = pose.inactive;','st.inactive = false;','pending spawn adopts inactivity'),
        @('inactive-apply','body.SetActive(!state.inactive);','body.SetActive(true);','live activity round trip'),
        @('inactive-hittable','bool hittable = !inactive &&','bool hittable =','encoder preserves independent authority bits'),
        @('inactive-hierarchy','bool inactive = !a.gameObject.activeInHierarchy;','bool inactive = !a.gameObject.activeSelf;','inactive parent is authoritative'),
        @('inactive-guard','spawningDummy = true;','spawningDummy = false;','activation uses replica spawn guard'),
        @('inactive-restore','spawningDummy = previousSpawningDummy;','spawningDummy = false;','nested spawn guard is restored'),
        @('inactive-collision','state.collisionPrimed = false;','state.collisionPrimed = true;','activity restores scope and reprimes collision'),
        @('inactive-idempotent','body.activeSelf == state.inactive','true','unchanged activity does not repeat lifecycle'),
        @('inactive-combat','!actor.gameObject.activeInHierarchy','false','inactive native object excluded from combat')
    )
    foreach ($m in $mutations) {
        if (-not $generated.Contains($m[1])) { throw "Mutation anchor missing: $($m[0])" }
        $results += Run-Case $m[0] ($generated.Replace($m[1], $m[2])) $m[3]
    }
}
Get-ChildItem -LiteralPath $out -File | ForEach-Object {
    [ordered]@{ name = $_.Name }
} | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $out 'manifest.json') -Encoding utf8NoBOM
[ordered]@{ passed = $true; nativeUnityExecution = $false; tickWiringChecked = $true
    cases = $results; evidence = $out } | ConvertTo-Json -Depth 6 |
    Tee-Object -FilePath (Join-Path $out 'result.json')
