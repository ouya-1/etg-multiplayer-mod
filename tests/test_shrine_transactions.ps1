#requires -Version 7.0
param(
    [Parameter(Mandatory)][string]$Source,
    [Parameter(Mandatory)][string]$Out,
    [Parameter(Mandatory)][string]$BepInExCore,
    [switch]$ExpectFailure,
    [switch]$ChestSenderOnly,
    [switch]$ReplayQueues2105,
    [string]$SourceRevision = '',
    [ValidateSet('None', 'NoGlassHide', 'NoGlassPlay', 'WrongGlassVerdict', 'EarlySpentReturn', 'NoGlassActiveGate',
        'NoMirror', 'NoCrystal', 'NoAccept', 'WrongOrder', 'WrongEmitter', 'WrongPrayerPrefab', 'WrongOffset', 'WrongAnchor',
        'NoParent', 'NoHeight', 'NoAttach', 'NoQuantize', 'NoFeedbackGate', 'AlwaysConsume', 'GhostNoRetry', 'PrematureAttempt',
        'ClientChestReroll', 'LocalChestInitialization', 'NoLateChestDelivery', 'PrematureChestRelay')]
    [string]$Mutation = 'None'
)
$ErrorActionPreference = 'Stop'
$Source = (Resolve-Path -LiteralPath $Source).Path
$BepInExCore = (Resolve-Path -LiteralPath $BepInExCore).Path
$Out = [IO.Path]::GetFullPath($Out)
$tempRoot = [IO.DirectoryInfo]::new([IO.Path]::GetTempPath())
$leaf = [IO.DirectoryInfo]::new($Out)
if ($null -eq $leaf.Parent -or $leaf.Parent.FullName.TrimEnd('\') -ine $tempRoot.FullName.TrimEnd('\')) { throw 'Out must be a fresh direct TEMP child.' }
if (Test-Path -LiteralPath $Out) { throw "Refusing to overwrite evidence: $Out" }
$ancestor = $leaf
while ($null -ne $ancestor) {
    if ($ancestor.Exists -and ($ancestor.Attributes -band [IO.FileAttributes]::ReparsePoint)) { throw 'Reparse output ancestor.' }
    $ancestor = $ancestor.Parent
}
$names = @('EtgMultiplayerShrines.cs', 'EtgMultiplayerShrineRules.cs', 'EtgMultiplayerShrineMeta.cs',
    'EtgMultiplayerShrineTransactions.cs', 'EtgMultiplayerShrineChestResults.cs')
$rules = if ($SourceRevision) {
    $lines = & git -C (Split-Path -Parent $Source) show "${SourceRevision}:src/EtgMultiplayerShrineRules.cs"
    if ($LASTEXITCODE -ne 0) { throw "Cannot read ${SourceRevision}:src/EtgMultiplayerShrineRules.cs" }
    $lines -join "`n"
} else { [IO.File]::ReadAllText((Join-Path $Source 'EtgMultiplayerShrineRules.cs')) }
if ($rules.Contains('PacketSlice')) { $names += 'EtgMultiplayerPacketSlice.cs' }
$inputs = @(foreach ($name in $names) { Join-Path $Source $name })
$inputs += Join-Path $Source 'EtgMultiplayerPlayerPresentation.cs'
$inputs += Join-Path $PSScriptRoot 'ShrineTransactionTests.cs'
$inputs += Join-Path $PSScriptRoot 'ShrineChestResultTests.cs'
if ($ReplayQueues2105) { $inputs += Join-Path $PSScriptRoot 'ReplayQueues2105Tests.cs' }
$libraries = @('0Harmony.dll', 'Mono.Cecil.dll', 'MonoMod.RuntimeDetour.dll', 'MonoMod.Utils.dll')
$inputs += @(foreach ($name in $libraries) { Join-Path $BepInExCore $name })
foreach ($path in $inputs) { if (-not (Test-Path -LiteralPath $path -PathType Leaf)) { throw "Missing input: $path" } }
$null = New-Item -ItemType Directory -Path $Out
$ownedSid = (Get-Acl -LiteralPath $Out).GetOwner([Security.Principal.SecurityIdentifier]).Value
$registered = @()
$expectedCase = ''
$result = [ordered]@{
    mutation=$Mutation; expectedCase=''; status='INCOMPLETE'; source=$Source; sourceRevision=$SourceRevision; out=$Out; bepInExCore=$BepInExCore
    expectedFailure=[bool]$ExpectFailure; compilerInvoked=$false; compileExit=$null; clrProductExecuted=$false; testExit=$null
    nativeUnityExecution=$false; harmonyExecution=$false; projection='complete five shrine product files plus actual GhostBody/cache/BodySpriteFor AST; component discovery and native chest are fixture boundaries'
    boundary='fixture Unity objects/component discovery, native costs/effects/conversations, clock, identity registry and transport; actual body cache executes but does not establish a native late-component lifecycle; no Unity/Wwise/native or dual-end acceptance'
    codecRevision=255
    caseCoverage=$(if ($ChestSenderOnly) { 'three sender cases: no provisional relay, actual sent shape, completed duplicate and late audience' }
        else { '190 existing transaction cases and shrine chest result cases; late audience gets world results only; original transaction target identities remain frozen' })
    feedbackBoundary='Peace/YV and standard same-ghost late sprite remain pending in actual null body cache; normal cache removal/replacement permits completion; not native late-component evidence'
    invocation=[ordered]@{command=$MyInvocation.Line; cwd=$PWD.Path; windir=$env:WINDIR}
    inputs=$inputs; cleanup='not started'; retained=@('compile.log', 'test.log', 'result.json')
}
[IO.File]::WriteAllText((Join-Path $Out 'compile.log'), '')
[IO.File]::WriteAllText((Join-Path $Out 'test.log'), '')
try {
    foreach ($path in $inputs) {
        $snapshot = Join-Path $Out (Split-Path -Leaf $path)
        $registered += $snapshot
        if ($SourceRevision -and [IO.Path]::GetDirectoryName($path) -ieq $Source) {
            $file = [IO.Path]::GetFileName($path)
            $lines = @(& git -C (Split-Path -Parent $Source) show "${SourceRevision}:src/$file")
            if ($LASTEXITCODE -ne 0) { throw "Cannot read ${SourceRevision}:src/$file" }
            [IO.File]::WriteAllText($snapshot, ($lines -join [Environment]::NewLine))
        } else {
            Copy-Item -LiteralPath $path -Destination $snapshot
        }
    }
    if ($Mutation -ne 'None') {
        $mutationFile = switch ($Mutation) {
            ClientChestReroll { 'EtgMultiplayerShrines.cs' }
            LocalChestInitialization { 'EtgMultiplayerShrineChestResults.cs' }
            NoLateChestDelivery { 'EtgMultiplayerShrineChestResults.cs' }
            default { 'EtgMultiplayerShrineTransactions.cs' }
        }
        $path = Join-Path $Out $mutationFile
        $text = [IO.File]::ReadAllText($path).Replace("`r`n", "`n")
        $from, $to, $expectedCase = switch ($Mutation) {
            PrematureChestRelay {
                'RetainShrineDelivery(key, lease, state, null, source, false);'
                'byte[] outcome = transaction.outcome == ShrineOutcome.None ? null : ShrineRules.BuildUse(ProtocolRevision, (byte)request.requesterSlot, request.shrineId, request.txn, transaction.cell.x, transaction.cell.y, ShrineRules.UseOutcomeRelay | ShrineRules.UseOutcomeHostDecided, (byte)transaction.outcome, request.requesterBinding); RetainShrineDelivery(key, lease, state, outcome, source, false);'
                'chest-sender-before-materialization'
            }
            ClientChestReroll { 'IsClient ? SpawnShrineChestResult(entry.chestResult, room)'; 'IsClient ? gm.RewardManager.SpawnTotallyRandomChest(entry.cell)'; 'chest-result-before-state-departed-owner-and-repeat' }
            LocalChestInitialization { 'if (result == null) return false;'; 'return false;'; 'chest-result-special-0' }
            NoLateChestDelivery { 'if (original) continue;'; 'continue;'; 'chest-result-late-audience-uses-original-host-object' }
            NoGlassHide { 'advanced.ShatterSpriteDisable.renderer.enabled = false;'; ';'; 'glass-spent-state-hides-without-event' }
            NoGlassPlay { 'advanced.ShatterSystem.GetComponent<ParticleSystem>().Play();'; ';'; 'glass-granted-first-event-and-duplicate' }
            WrongGlassVerdict { 'accepted.verdict == ShrineVerdict.Granted && !advanced.ShatterSystem.activeSelf'; 'accepted.verdict == ShrineVerdict.Spent && !advanced.ShatterSystem.activeSelf'; 'glass-spent-state-hides-without-event' }
            NoGlassActiveGate { '&& !advanced.ShatterSystem.activeSelf'; ''; 'glass-native-played-system-is-not-restarted' }
            EarlySpentReturn { 'accepted.stateDone = previous.stateDone;'; 'accepted.stateDone = previous.stateDone; return accepted.stateDone;'; 'glass-repeat-before-granted-keeps-first-event' }
            NoMirror { 'AkSoundEngine.PostEvent("Play_OBJ_mirror_shatter_01", advanced.gameObject);'; ';'; 'glass-prayer-original-geometry-and-audio' }
            NoCrystal { 'AkSoundEngine.PostEvent("Play_OBJ_crystal_shatter_01", advanced.gameObject);'; ';'; 'glass-prayer-original-geometry-and-audio' }
            NoAccept { "AkSoundEngine.PostEvent(`"Play_OBJ_crystal_shatter_01`", advanced.gameObject);`n                    AkSoundEngine.PostEvent(`"Play_OBJ_shrine_accept_01`", advanced.gameObject);"; 'AkSoundEngine.PostEvent("Play_OBJ_crystal_shatter_01", advanced.gameObject);'; 'glass-prayer-original-geometry-and-audio' }
            WrongOrder { "AkSoundEngine.PostEvent(`"Play_OBJ_mirror_shatter_01`", advanced.gameObject);`n                    AkSoundEngine.PostEvent(`"Play_OBJ_crystal_shatter_01`", advanced.gameObject);"; "AkSoundEngine.PostEvent(`"Play_OBJ_crystal_shatter_01`", advanced.gameObject);`n                    AkSoundEngine.PostEvent(`"Play_OBJ_mirror_shatter_01`", advanced.gameObject);"; 'glass-prayer-original-geometry-and-audio' }
            WrongEmitter { 'AkSoundEngine.PostEvent("Play_OBJ_mirror_shatter_01", advanced.gameObject);'; 'AkSoundEngine.PostEvent("Play_OBJ_mirror_shatter_01", advanced.ShatterSystem);'; 'glass-prayer-original-geometry-and-audio' }
            WrongPrayerPrefab { 'SpawnManager.SpawnVFX(advanced.onPlayerVFX)'; 'SpawnManager.SpawnVFX(advanced.ShatterSystem)'; 'glass-prayer-original-geometry-and-audio' }
            WrongOffset { 'body.WorldCenter.ToVector3ZUp() + advanced.playerVFXOffset'; 'body.WorldCenter.ToVector3ZUp() + Vector3.zero'; 'glass-prayer-original-geometry-and-audio' }
            WrongAnchor { 'tk2dBaseSprite.Anchor.MiddleCenter'; 'tk2dBaseSprite.Anchor.LowerCenter'; 'glass-prayer-original-geometry-and-audio' }
            NoParent { 'effect.transform.parent = ghost.transform;'; ';'; 'glass-prayer-original-geometry-and-audio' }
            NoHeight { 'sprite.HeightOffGround = 0.2f;'; ';'; 'glass-prayer-original-geometry-and-audio' }
            NoAttach { 'body.AttachRenderer(sprite);'; ';'; 'glass-prayer-original-geometry-and-audio' }
            NoQuantize { 'sprite.transform.localPosition = sprite.transform.localPosition.QuantizeFloor(0.0625f);'; ';'; 'glass-prayer-original-geometry-and-audio' }
            NoFeedbackGate { 'if (!accepted.stateFeedbackAttempted)'; 'if (true)'; 'glass-late-body-defers-only-prayer' }
            AlwaysConsume { 'if (!accepted.stateAttempted)'; 'if (true)'; 'glass-late-body-defers-only-prayer' }
            GhostNoRetry { 'if (body == null) return false;'; 'if (body == null) return true;'; 'glass-late-body-defers-only-prayer' }
            PrematureAttempt { 'GameObject ghost;'; 'GameObject ghost; entry.attempted = true;'; 'glass-late-body-defers-only-prayer' }
        }
        if ([regex]::Matches($text, [regex]::Escape($from)).Count -ne 1) { throw 'Mutation site not unique.' }
        $text = $text.Replace($from, $to)
        [IO.File]::WriteAllText($path, $text)
        $ExpectFailure = $true
        $result.expectedFailure = $true
        $result.expectedCase = $expectedCase
    }
    [void][Reflection.Assembly]::LoadFrom((Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll'))
    [void][Reflection.Assembly]::LoadFrom((Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll'))
    $presentation = [IO.File]::ReadAllText((Join-Path $Out 'EtgMultiplayerPlayerPresentation.cs'))
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($presentation)
    $nodes = @($tree.GetRoot().DescendantNodes())
    $members = @()
    foreach ($name in @('GhostBody', 'ghostBodies', 'GhostBodyFor', 'BodySpriteFor')) {
        $matches = @($nodes | Where-Object {
            ($_.GetType().Name -in @('ClassDeclarationSyntax', 'MethodDeclarationSyntax') -and $_.Identifier.ValueText -ceq $name) -or
            ($_.GetType().Name -ceq 'FieldDeclarationSyntax' -and @($_.Declaration.Variables | Where-Object { $_.Identifier.ValueText -ceq $name }).Count -eq 1)
        })
        if ($matches.Count -ne 1) { throw ('Body cache AST member not unique: ' + $name) }
        $members += $presentation.Substring($matches[0].SpanStart, $matches[0].Span.Length)
    }
    $cacheSource = Join-Path $Out 'ShrineBodyCache.cs'
    $registered += $cacheSource
    [IO.File]::WriteAllText($cacheSource, "using System.Collections.Generic; using UnityEngine; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {`n" + ($members -join "`n") + "`n} }")
    $result.bodyCacheMembers = @('GhostBody', 'ghostBodies', 'GhostBodyFor', 'BodySpriteFor')
    $csc = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    $exe = Join-Path $Out 'shrine-transactions.exe'
    $registered += $exe
    $framework = Split-Path -Parent $csc
    $defines = 'SHRINE_BODY_CACHE;SHRINE_CHEST_RESULTS'
    if ($ChestSenderOnly) { $defines += ';SHRINE_CHEST_SENDER_ONLY' }
    if ($ReplayQueues2105) { $defines += ';REPLAY_SHRINE_2105' }
    $arguments = @('/nologo', '/noconfig', '/utf8output', '/langversion:5', "/define:$defines", '/optimize-', "/out:$exe",
        "/reference:$(Join-Path $framework 'System.dll')", "/reference:$(Join-Path $framework 'System.Core.dll')",
        "/reference:$(Join-Path $Out '0Harmony.dll')")
    $arguments += $cacheSource
    $arguments += @(foreach ($name in $names + @('ShrineTransactionTests.cs', 'ShrineChestResultTests.cs')) { Join-Path $Out $name })
    if ($ReplayQueues2105) { $arguments += '/main:EtgMultiplayer.ReplayQueues2105Entry', (Join-Path $Out 'ReplayQueues2105Tests.cs') }
    $result.compileCommand = @($csc) + $arguments
    $result.compilerInvoked = $true
    $compile = @(& $csc @arguments 2>&1)
    $result.compileExit = $LASTEXITCODE
    [IO.File]::WriteAllText((Join-Path $Out 'compile.log'), (($compile | ForEach-Object { $_.ToString() }) -join "`n"))
    if ($result.compileExit -ne 0) { throw "Compilation failed: $Out\compile.log" }
    $result.clrProductExecuted = $true
    $result.harmonyExecution = $true
    $output = @(& $exe 2>&1)
    $result.testExit = $LASTEXITCODE
    [IO.File]::WriteAllText((Join-Path $Out 'test.log'), (($output | ForEach-Object { $_.ToString() }) -join "`n"))
    $result.checks = @($output | Where-Object { $_ -match '^(PASS|FAIL) ' }).Count
    $result.failures = @($output | Where-Object { $_ -match '^FAIL ' })
    $result.summary = @($output | Where-Object { $_ -match '^SHRINE-TRANSACTIONS ' })
    if ($expectedCase -and @($result.failures | Where-Object { $_.StartsWith('FAIL ' + $expectedCase + ' ::') }).Count -ne 1) { throw 'Expected glass-shrine assertion was not reached.' }
    if ($result.checks -eq 0 -or $result.summary.Count -ne 1 -or $result.testExit -ne [int][bool]$ExpectFailure -or ([bool]$ExpectFailure -ne ($result.failures.Count -gt 0))) {
        throw "Unexpected product path outcome: $Out\test.log"
    }
    $result.status = if ($ExpectFailure) { 'PASS_NEGATIVE_CONTROL_NOT_NATIVE' } else { 'PASS_OFFLINE_PRODUCT_PATHS_NOT_NATIVE' }
    Write-Output ("SHRINE_TRANSACTIONS checks={0} failures={1} expectedFailure={2} out={3}" -f $result.checks, $result.failures.Count, [bool]$ExpectFailure, $Out)
}
catch {
    $result.failure = $_.Exception.ToString()
    $result.status = 'FAILED_OR_BLOCKED'
    throw
}
finally {
    # Only this run's registered direct-leaf disposable copies are removed; raw logs/results remain.
    $ancestor = [IO.DirectoryInfo]::new($Out)
    while ($null -ne $ancestor) {
        if ($ancestor.Exists -and ($ancestor.Attributes -band [IO.FileAttributes]::ReparsePoint)) { throw 'Cleanup blocked: reparse ancestor.' }
        $ancestor = $ancestor.Parent
    }
    $actualOwner = (Get-Acl -LiteralPath $Out).GetOwner([Security.Principal.SecurityIdentifier]).Value
    $live = @(Get-CimInstance Win32_Process | Where-Object {
        $process = $_
        ($process.ExecutablePath -and $process.ExecutablePath.StartsWith($Out + '\', [StringComparison]::OrdinalIgnoreCase)) -or
        @($registered | Where-Object { $process.CommandLine -and $process.CommandLine.IndexOf($_, [StringComparison]::OrdinalIgnoreCase) -ge 0 }).Count -gt 0
    } | Where-Object ProcessId -ne $PID)
    if ($actualOwner -ne $ownedSid -or $live.Count) {
        $result.cleanup = 'BLOCKED: owner mismatch or live output consumer; disposable inputs retained'
        $result.status = 'BLOCKED'
    } else {
        foreach ($path in $registered) {
            $file = [IO.FileInfo]::new($path)
            if ($file.DirectoryName -ine $Out) { throw 'Cleanup blocked: non-direct registered leaf.' }
            if (-not $file.Exists) { continue }
            if (($file.Attributes -band [IO.FileAttributes]::ReparsePoint) -or
                (Get-Acl -LiteralPath $path).GetOwner([Security.Principal.SecurityIdentifier]).Value -ne $ownedSid) { throw 'Cleanup blocked: leaf owner/reparse.' }
        }
        foreach ($path in $registered) { if (Test-Path -LiteralPath $path -PathType Leaf) { Remove-Item -LiteralPath $path -Force -Confirm:$false } }
        $result.cleanup = 'Removed registered source/fixture/reference copies and executable; retained raw compile/test logs and result. No local/, game/config/assets or .codegraph touched.'
    }
    [IO.File]::WriteAllText((Join-Path $Out 'result.json'), ($result | ConvertTo-Json -Depth 12))
    if ($result.status -eq 'BLOCKED') { throw $result.cleanup }
}
