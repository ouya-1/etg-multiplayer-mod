param([switch]$SkipMutations, [string]$Out = '')
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 is required.' }
$project = Split-Path $PSScriptRoot -Parent
$tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\')
if ($Out) {
    $Out = [IO.Path]::GetFullPath($Out).TrimEnd('\')
    if ([IO.Path]::GetDirectoryName($Out) -ne $tempRoot) { throw 'Output must be a direct TEMP child.' }
} else { $Out = Join-Path $project ('build\enemy-presence-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff')) }
if (Test-Path -LiteralPath $Out) { throw "Output already exists: $Out" }
$ancestorPath = Split-Path -Parent $Out
while (-not (Test-Path -LiteralPath $ancestorPath)) { $ancestorPath = Split-Path -Parent $ancestorPath }
$ancestor = Get-Item -LiteralPath $ancestorPath
while ($null -ne $ancestor) {
    if ($ancestor.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Output has a reparse ancestor.' }
    $ancestor = $ancestor.Parent
}
Write-Output "ENEMY-PRESENCE output=$Out; retain logs/result, remove registered source copies and executables."
$null = New-Item -ItemType Directory -Path $out
$owner = (Get-Acl -LiteralPath $Out).Owner
$generatedFiles = [Collections.Generic.List[string]]::new()
$cases = [Collections.Generic.List[object]]::new()
$result = [ordered]@{ passed = $false; status = 'blocked'; nativeUnityExecution = $false
    tickWiringChecked = $false; cases = $cases; evidence = $Out; skipMutations = [bool]$SkipMutations
    cleanup = 'not-started' }
$runnerExit = 1
try {
foreach ($path in @('src\EtgMultiplayerMod.cs','src\EtgMultiplayerWorld.cs','src\EtgMultiplayerProtocol.cs',
    'tests\RealPlayCombat.cs','tests\EnemyPresenceTests.cs','tests\test_enemy_presence.ps1')) {
    $copy = Join-Path $Out (Split-Path -Leaf $path)
    $generatedFiles.Add($copy)
    Copy-Item -LiteralPath (Join-Path $project $path) -Destination $copy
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
$parts += Block $world '(?m)^        private void ParseDeathRecords\([^)]*\)\s*\{'
$combatSource = Get-Content -LiteralPath (Join-Path $project 'src/EtgMultiplayerCombat.cs') -Raw
$parts += Block $combatSource '(?m)^        private void ConfigureEnemyHitCollider\([^)]*\)\s*\{'
$transmogrify = Get-Content -LiteralPath (Join-Path $project 'src/EtgMultiplayerEnemyTransmogrify.cs') -Raw
$swap = Block $transmogrify '(?m)^        private void SwapOrMaterializeTransmogrifiedReplica\([^)]*\)\s*\{'
if (!$swap.Contains('ConfigureEnemyHitCollider(existing);') -or !$swap.Contains('ConfigureEnemyHitCollider(st);') -or
    !$swap.Contains('st.clientTerminal = pendingDeathDescriptors.ContainsKey(newEntityId);') -or
    $swap.IndexOf('st.clientTerminal =') -ge $swap.IndexOf('ApplyPendingEnemyPoseAfterSpawn(')) {
    throw 'Both transmogrify paths must preserve terminal collision state and prime it before pending pose adoption.'
}
$deathProfiles = Get-Content -LiteralPath (Join-Path $project 'src/EtgMultiplayerEnemyDeathProfiles.cs') -Raw
$parts += Block $deathProfiles '(?m)^    internal struct EnemyDeathDescriptor\s*\{'
$deathConstants = [regex]::Matches($deathProfiles, '(?m)^        public const \w+ \w+ = [^;]+;').Value
$parts += 'private static class EnemyDeathProfiles {' + ($deathConstants -join "`n") + '}'
foreach ($name in @('ApplyEnemyPresence','GetEnemySample','IsEnemySampleNewer','HandleEnemySnap',
    'ApplyEnemySnapSample','ApplyPendingEnemyPoseAfterSpawn','ApplyEnemyTerminal')) {
    $parts += Block $mod "(?m)^        private (?:static )?\w+ $name\([^)]*\)\s*\{"
}
$flags = [regex]::Matches($mod, '(?m)^        private const byte EnemySnap(?:Flag\w+|DefinedFlags)\s*=[^;]+;')
if ($flags.Count -ne 9) { throw 'Expected eight flags and their defined mask.' }
$parts += @($flags | ForEach-Object { $_.Value })
$recordSize = [regex]::Match($mod, '(?m)^        private const int EnemySnapshotRecordSize\s*=[^;]+;')
if (-not $recordSize.Success) { throw 'Missing current snapshot record size.' }
$parts += $recordSize.Value
$encoder = [regex]::Match($mod, '(?s)                bool inactive = !a\.gameObject\.activeInHierarchy;.*?byte snapFlags = .*?;')
if (-not $encoder.Success) { throw 'Missing actual host encoder.' }
$tick = Block $mod '(?m)^        private void TickEnemyGhosts\(float dt\)'
if ($tick -notmatch 'if \(st.lastPacket < -50f\) continue;[^\r\n]*\r?\n\s*ApplyEnemyPresence\(st\);') {
    throw 'Tick must repair presence after the first-snapshot guard.'
}
$terminal = Block $mod '(?m)^        private void HandleEnemyRemove\(byte\[\] data\)'
if ($terminal.IndexOf('ApplyEnemyTerminal(state, terminalStarted);') -lt 0 -or
    $terminal.IndexOf('ApplyEnemyTerminal(state, terminalStarted);') -gt $terminal.IndexOf('NoteClientRoomClearTerminal(') -or
    $terminal.IndexOf('ApplyEnemyTerminal(state, terminalStarted);') -gt $terminal.IndexOf('QueueEnemyDeathVisuals(')) {
    throw 'Removal must shut down collision before terminal cleanup and presentation routing.'
}
$result.tickWiringChecked = $true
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
    Replace('/* ENCODER */', $encoder.Value).
    Replace('/* COMBAT FILTER */', ($filter -join ' || '))
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
function Run-Case([string]$name, [string]$source, [string]$expected = '') {
    $file = Join-Path $out "$name.cs"; $exe = Join-Path $out "$name.exe"
    $generatedFiles.Add($file)
    $generatedFiles.Add($exe)
    $case = [ordered]@{ name = $name; compileExit = $null; exitCode = $null; expectedFailure = $expected; output = @() }
    $cases.Add($case)
    $source | Set-Content -LiteralPath $file -Encoding utf8BOM
    $dependencies = @('EtgMultiplayerProjectileWire.cs', 'EtgMultiplayerEnemySnapWire.cs', 'EtgMultiplayerEnemyGunPoseWire.cs') |
        ForEach-Object { Join-Path $project "src/$_" }
    $compile = & $compiler /nologo /utf8output /langversion:5 "/out:$exe" $file @dependencies 2>&1
    $case.compileExit = $LASTEXITCODE
    $compile | Set-Content -LiteralPath (Join-Path $out "$name-compile.txt") -Encoding utf8NoBOM
    if ($case.compileExit -ne 0) { throw "Compile failed $name : $compile" }
    $output = @(& $exe 2>&1 | ForEach-Object { "$_" }); $exit = $LASTEXITCODE
    $case.exitCode = $exit
    $case.output = $output
    $output | Set-Content -LiteralPath (Join-Path $out "$name-output.txt") -Encoding utf8NoBOM
    if ($expected) {
        if ($exit -eq 0 -or -not ($output | Where-Object { $_.StartsWith("FAIL $expected") })) {
            throw "Mutation not detected: $name : $output"
        }
    } elseif ($exit -ne 0) { throw "Baseline failed: $output" }
}
Run-Case 'baseline' $generated
if (-not $SkipMutations) {
    $mutations = @(
        @('encode','a.IsGone ? EnemySnapFlagGone : 0','0','encoder preserves independent authority bits'),
        @('decode','s.gone = (flags & EnemySnapFlagGone) != 0;','s.gone = false;','live presence round trip'),
        @('live','state.gone = state.clientTerminal || sample.gone;','state.gone = false;','live presence round trip'),
        @('pending','pose.gone = s.gone;','pose.gone = false;','pending pose carries gone'),
        @('adopt','state.gone = state.clientTerminal || pose.gone;','state.gone = false;','late spawn adopts native presence'),
        @('terminal-descriptor','if (!graced && enemyStates.TryGetValue(id, out state)) ApplyEnemyTerminal(state, terminalStarted);','','descriptor immediately stops gameplay and collision'),
        @('terminal-pose','state.hittable = !state.clientTerminal && sample.hittable;','state.hittable = sample.hittable;','newer pose preserves terminal shutdown and visual sample'),
        @('terminal-swap','state.clientTerminal || pendingDeathDescriptors.ContainsKey(state.wireId)','pendingDeathDescriptors.ContainsKey(state.wireId)','transmogrified actor inherits the terminal latch after descriptor expiry'),
        @('terminal-pending','state.clientTerminal || pendingDeathDescriptors.ContainsKey(state.wireId)','state.clientTerminal','pending pose cannot arm a terminal spawn'),
        @('apply','state.actor.IsGone = state.gone;','state.actor.IsGone = false;','live presence round trip'),
        @('conflate','state.actor.IsGone = state.gone;','state.actor.IsGone = !state.hittable;','live presence round trip'),
        @('client','!IsClient || state == null','state == null','host state is never overwritten'),
        @('floor','state.floor != myFloor || ','','old floor is never applied'),
        @('unsampled','state.lastPacket < -50f','false','no sample preserves native state'),
        @('stale','if (state.hasSampleSeq && !IsEnemySampleNewer(sample.seq, state.sampleSeq))','if (false)','stale sample cannot resurrect'),
        @('pending-stale','if (!IsEnemySampleNewer(s.seq, pose.seq))','if (false)','pending stale cannot clear gone'),
        @('spawn-apply','                ApplyEnemyPresence(state);','','late spawn adopts native presence'),
        @('inactive-encode','inactive ? EnemySnapFlagInactive : 0','0','inactive authority is not published as active'),
        @('inactive-decode','s.inactive = (flags & EnemySnapFlagInactive) != 0;','s.inactive = false;','live activity round trip'),
        @('inactive-live','state.inactive = sample.inactive;','state.inactive = false;','live activity round trip'),
        @('inactive-pending','pose.inactive = s.inactive;','pose.inactive = false;','pending carries activity'),
        @('inactive-adopt','state.inactive = pose.inactive;','state.inactive = false;','pending spawn adopts inactivity'),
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
        Run-Case $m[0] ($generated.Replace($m[1], $m[2])) $m[3]
    }
}
$result.passed = $true
$result.status = 'passed'
$runnerExit = 0
} catch {
    $result.error = $_.Exception.Message
    Write-Output "ENEMY-PRESENCE blocked: $($result.error)"
} finally {
    try {
        $ancestor = Get-Item -LiteralPath $Out
        while ($null -ne $ancestor) {
            if ($ancestor.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Output has a reparse ancestor.' }
            $ancestor = $ancestor.Parent
        }
        if ((Get-Acl -LiteralPath $Out).Owner -ne $owner) { throw 'Output owner changed.' }
        $prefix = $Out + '\'
        $consumers = @(Get-CimInstance Win32_Process | Where-Object { $_.ProcessId -ne $PID -and
            (($_.ExecutablePath -and $_.ExecutablePath.StartsWith($prefix, [StringComparison]::OrdinalIgnoreCase)) -or
             ($_.CommandLine -and $_.CommandLine.IndexOf($prefix, [StringComparison]::OrdinalIgnoreCase) -ge 0)) })
        if ($consumers.Count -gt 0) { throw 'Output has active consumers.' }
        foreach ($path in $generatedFiles) {
            if (-not (Test-Path -LiteralPath $path)) { continue }
            $absolute = (Resolve-Path -LiteralPath $path).Path
            if ([IO.Path]::GetDirectoryName($absolute) -ne $Out) { throw 'Generated path outside output.' }
            $item = Get-Item -LiteralPath $absolute
            if ($item.PSIsContainer -or ($item.Attributes -band [IO.FileAttributes]::ReparsePoint)) { throw 'Generated path is not a regular file.' }
            if ((Get-Acl -LiteralPath $absolute).Owner -ne $owner) { throw 'Generated owner changed.' }
            Remove-Item -LiteralPath $absolute -Confirm:$false
        }
        $result.cleanup = 'Removed registered source copies, generated case sources and executables; retained compile/output logs and result.json.'
    } catch {
        $runnerExit = 1
        $result.passed = $false
        $result.status = 'blocked'
        $result.cleanup = "blocked: $($_.Exception.Message)"
    }
    $result | ConvertTo-Json -Depth 6 | Tee-Object -FilePath (Join-Path $Out 'result.json')
}
exit $runnerExit
