#requires -Version 7.0
param(
    [string]$SourceDirectory = '',
    [ValidateSet('Candidate', 'Baseline', 'PrefixHook', 'WrongResourceArgument', 'WrongPositionArgument', 'AttachedCapture', 'NoDust', 'NoBurst', 'NoBlink', 'NoStealth', 'WrongStoredZ', 'WrongCacheField', 'WrongFailureKey', 'WrongCacheStore', 'MissingFieldEquality', 'WrongReplayX', 'HostOnly', 'WrongPrimary', 'NoDuplicateGate', 'PlacementCandidate', 'PlacementBeforeFix', 'PlacementMissing')]
    [string]$Variant = 'Candidate',
    [string]$BaselineRevision = '8437eb87441ee3425a113518ee240a8abcd7e7be',
    [Parameter(Mandatory)][string]$OutputDirectory
)
$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
if (-not $SourceDirectory) { $SourceDirectory = Join-Path $project 'src' }
$OutputDirectory = [IO.Path]::GetFullPath($OutputDirectory)
$tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\') + '\'
if (-not $OutputDirectory.StartsWith($tempRoot, [StringComparison]::OrdinalIgnoreCase)) { throw 'Output must be inside TEMP.' }
if (Test-Path -LiteralPath $OutputDirectory) { throw 'OutputDirectory already exists.' }
$ancestor = [IO.DirectoryInfo]::new($OutputDirectory)
while ($null -ne $ancestor) {
    if ($ancestor.Exists -and ($ancestor.Attributes -band [IO.FileAttributes]::ReparsePoint)) { throw 'Reparse output ancestor.' }
    $ancestor = $ancestor.Parent
}
[void][Reflection.Assembly]::LoadFrom((Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll'))
[void][Reflection.Assembly]::LoadFrom((Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll'))
$options = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion(
    [Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
function Compact($node) { return [regex]::Replace($node.ToString(), '\s+', '') }
$sources = @{}
foreach ($filename in @('EtgMultiplayerPlayerItemPoof.cs', 'EtgMultiplayerPlayerItemPoofWire.cs')) {
    $sources[$filename] = if ($Variant -eq 'Baseline') {
        $baseline = @(& git -C $project show ($BaselineRevision + ':src/' + $filename)) -join "`n"
        if ($LASTEXITCODE -ne 0) { throw 'Cannot read baseline product.' }
        $baseline
    } else { [IO.File]::ReadAllText((Join-Path $SourceDirectory $filename)) }
}
$filename = 'EtgMultiplayerPlayerItemPoof.cs'
if ($Variant -notin @('Candidate', 'Baseline', 'PlacementCandidate')) {
    $from, $to = switch ($Variant) {
        PrefixHook { 'postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "PlayerItemPoofPostfix")'; 'prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "PlayerItemPoofPostfix")' }
        WrongResourceArgument { 'plugin.CapturePlayerItemPoof(__instance, effect, __result.transform.position)'; 'plugin.CapturePlayerItemPoof(__instance, __result, __result.transform.position)' }
        WrongPositionArgument { 'plugin.CapturePlayerItemPoof(__instance, effect, __result.transform.position)'; 'plugin.CapturePlayerItemPoof(__instance, effect, __instance.transform.position)' }
        AttachedCapture { 'if (!attached && !useHitbox)'; 'if (attached && !useHitbox)' }
        NoDust { 'new[] { "DustUpVFX", "BurstVFX" }'; 'new[] { "BurstVFX" }' }
        NoBurst { 'new[] { "DustUpVFX", "BurstVFX" }'; 'new[] { "DustUpVFX" }' }
        NoBlink { '{ typeof(BlinkPassiveItem), new[] { "BlinkpoofVfx" } },'; '' }
        NoStealth { '{ typeof(ConsumableStealthItem), new[] { "poofVfx" } },'; '' }
        WrongStoredZ { 'record.z = position.z;'; 'record.z = 0f;' }
        WrongCacheField { 'new KeyValuePair<int, string>(itemId, field)'; 'new KeyValuePair<int, string>(itemId, string.Empty)' }
        WrongFailureKey { 'playerItemPoofLookupFailure.TryGetValue(key, out failure)'; 'playerItemPoofLookupFailure.TryGetValue(new KeyValuePair<int, string>(itemId, string.Empty), out failure)' }
        WrongCacheStore { 'playerItemPoofPrefabs[key] = resolved;'; 'playerItemPoofPrefabs[new KeyValuePair<int, string>(itemId, string.Empty)] = resolved;' }
        MissingFieldEquality { 'if (value == null || !ReferenceEquals(value, effect)) continue;'; 'if (value == null) continue;' }
        WrongReplayX { 'new Vector3(record.x, record.y, record.z)'; 'new Vector3(record.y, record.y, record.z)' }
        HostOnly { 'if (!plugin.hosting && !plugin.IsClient) return;'; 'if (!plugin.hosting || plugin.IsClient) return;' }
        WrongPrimary { '!ReferenceEquals(gm.PrimaryPlayer, __instance)'; 'ReferenceEquals(gm.PrimaryPlayer, __instance)' }
        NoDuplicateGate { 'unchecked((int)(record.eventSeq - highest)) <= 0'; 'unchecked((int)(record.eventSeq - highest)) < 0' }
        PlacementBeforeFix { "GameObject instance = SpawnManager.SpawnVFX(prefab);`n                    instance.transform.position = new Vector3(record.x, record.y, record.z);"; 'SpawnManager.SpawnVFX(prefab, new Vector3(record.x, record.y, record.z), Quaternion.identity);' }
        PlacementMissing { 'instance.transform.position = new Vector3(record.x, record.y, record.z);'; ';' }
    }
    if ([regex]::Matches($sources[$filename], [regex]::Escape($from)).Count -ne 1) { throw 'Mutation site not unique.' }
    $sources[$filename] = $sources[$filename].Replace($from, $to)
}
$methods = @{}
$fields = @{}
foreach ($filename in $sources.Keys) {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($sources[$filename], $options)
    $errors = @($tree.GetDiagnostics() | Where-Object Severity -eq 'Error')
    if ($errors.Count) { throw ($errors -join "`n") }
    $root = [Microsoft.CodeAnalysis.CSharp.CSharpExtensions]::GetCompilationUnitRoot($tree, [Threading.CancellationToken]::None)
    foreach ($method in @($root.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] })) {
        $methods[$method.Identifier.ValueText] = $method
    }
    foreach ($field in @($root.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] })) {
        foreach ($variable in $field.Declaration.Variables) { $fields[$variable.Identifier.ValueText] = $field }
    }
}
$postfix = $methods['PlayerItemPoofPostfix']
$postfixBody = if ($null -ne $postfix) { Compact $postfix.Body } else { '' }
$capture = Compact $methods['CapturePlayerItemPoof']
$resolve = Compact $methods['PlayerItemPoofPrefab']
$replay = Compact $methods['PlayerItemPoofReplay']
$sourceList = Compact $fields['playerItemPoofSources']
$rows = [Collections.Generic.List[object]]::new()
function Check([string]$name, [bool]$passed) { $rows.Add([pscustomobject]@{name=$name;passed=$passed}) }
if ($Variant.StartsWith('Placement', [StringComparison]::Ordinal)) {
    Check 'native-pool-callbacks-before-final-position' ($replay.Contains('GameObjectinstance=SpawnManager.SpawnVFX(prefab);instance.transform.position=newVector3(record.x,record.y,record.z);') -and
        ([regex]::Matches($replay, 'SpawnManager\.SpawnVFX\(').Count -eq 1))
} else {
Check 'same-native-five-parameter-entry-postfix-only' ((Compact $methods['InstallPlayerItemPoofHooks']).Contains(
    'postfix:newHarmonyMethod(typeof(EtgMultiplayerPlugin),"PlayerItemPoofPostfix")') -and
    -not (Compact $methods['InstallPlayerItemPoofHooks']).Contains('prefix:') -and
    (Compact $methods['InstallPlayerItemPoofHooks']).Contains('new[]{typeof(GameObject),typeof(Vector3),typeof(bool),typeof(bool),typeof(bool)}'))
Check 'postfix-captures-original-resource-final-instance-position' ($postfixBody.Contains('plugin.CapturePlayerItemPoof(__instance,effect,__result.transform.position);'))
Check 'detached-non-hitbox-without-offset-recalculation' ($postfixBody.Contains('if(!attached&&!useHitbox)') -and
    -not ($postfixBody -match 'alreadyMiddleCenter|offset|PlaceAtPositionByAnchor|QuantizeFloor|WorldCenter'))
Check 'macho-two-fields-and-both-legacy-sources' ($sourceList.Contains('{typeof(MachoBraceItem),new[]{"DustUpVFX","BurstVFX"}}') -and
    $sourceList.Contains('{typeof(BlinkPassiveItem),new[]{"BlinkpoofVfx"}}') -and
    $sourceList.Contains('{typeof(ConsumableStealthItem),new[]{"poofVfx"}}') -and
    $sourceList.Contains('{typeof(TeleporterPrototypeItem),new[]{"TelefragVFXPrefab"}}') -and
    ([regex]::Matches($sourceList, 'typeof\(').Count -eq 4))
Check 'three-coordinate-values-from-completed-position' ($capture.Contains('record.x=position.x;record.y=position.y;record.z=position.z;') -and
    -not ($capture -match 'WorldCenter|WorldBottom|offset|QuantizeFloor|PlaceAtPositionByAnchor'))
Check 'resource-and-failure-cache-types-use-item-field' ((Compact $fields['playerItemPoofPrefabs']).Contains('Dictionary<KeyValuePair<int,string>,GameObject>') -and
    (Compact $fields['playerItemPoofLookupFailure']).Contains('Dictionary<KeyValuePair<int,string>,string>'))
Check 'cache-lookup-key-contains-actual-field' ($resolve.Contains('KeyValuePair<int,string>key=newKeyValuePair<int,string>(itemId,field);') -and
    $resolve.Contains('playerItemPoofPrefabs.TryGetValue(key,outcached)'))
Check 'failure-cache-does-not-poison-other-field' ($resolve.Contains('playerItemPoofLookupFailure.TryGetValue(key,outfailure)') -and
    $resolve.Contains('playerItemPoofLookupFailure[key]=e.GetType().Name;') -and
    $resolve.Contains('playerItemPoofLookupFailure[key]="field"+field+"empty";') -and
    $replay.Contains(('newKeyValuePair<int,string>(' + $(if ($replay.Contains('FromWirePickupId(')) {'localId'} else {'(int)record.itemId'}) + ',record.field),outfailure')))
Check 'resolved-prefab-stored-under-same-field' ($resolve.Contains('playerItemPoofPrefabs[key]=resolved;'))
Check 'source-match-and-receiver-lookup-remain-field-bound' ((Compact $methods['PlayerItemPoofMatch']).Contains('if(value==null||!ReferenceEquals(value,effect))continue;') -and
    (Compact $methods['PlayerItemPoofMatch']).Contains('playerItemPoofSources.TryGetValue(item.GetType(),outallowed)') -and
    $resolve.Contains('playerItemPoofSources.TryGetValue(template.GetType(),outallowed)&&Array.IndexOf(allowed,field)>=0'))
Check 'observer-replays-one-original-prefab-at-recorded-point' ($replay.Contains('GameObjectinstance=SpawnManager.SpawnVFX(prefab);instance.transform.position=newVector3(record.x,record.y,record.z);') -and
    ([regex]::Matches($replay, 'SpawnManager\.SpawnVFX\(').Count -eq 1) -and
    -not ($replay -match 'DoEffect|HandleProjectileFired|ApplyDamage|PostEvent|StartCoroutine|\.parent='))
Check 'both-role-source-and-local-primary-ownership-preserved' ($postfixBody.Contains('if(!plugin.hosting&&!plugin.IsClient)return;') -and
    $postfixBody.Contains('if(plugin.IsClient&&plugin.mySlot<=0)return;') -and
    $postfixBody.Contains('!ReferenceEquals(gm.PrimaryPlayer,__instance)'))
Check 'same-owner-event-dedupe-and-self-skip-preserved' ($replay.Contains('playerItemPoofSeen.TryGetValue(ownerSlot,outhighest)&&unchecked((int)(record.eventSeq-highest))<=0') -and
    (Compact $methods['HandlePlayerItemPoof']).Contains('if(ownerSlot==mySlot){playerItemPoofOwnSlot+=records.Length;return;}'))
Check 'existing-wire-layout-and-transport-kept' ((Compact $fields['Message']).Contains('Message=0xD8;') -and
    (Compact $fields['RecordSize']).Contains('RecordSize=48;') -and
    (Compact $methods['TickPlayerItemPoof']).Contains('TrySendWorldPacketToPeer(packet,manualPeer)') -and
    (Compact $methods['HandlePlayerItemPoofUplink']).Contains('PlayerItemPoofReplay(records,ownerSlot);if(!BroadcastWorldPacket(data))'))
}
$failed = @($rows | Where-Object { -not $_.passed })
$result = [ordered]@{
    mode = 'Static'; variant = $Variant; sourceDirectory = [IO.Path]::GetFullPath($SourceDirectory)
    baselineRevision = $BaselineRevision; checks = $rows.Count; failures = @($failed | ForEach-Object { $_.name }); results = @($rows)
    languageVersion = 'CSharp5'; compilerInvoked = $false; typeBindingExecuted = $false; clrProductExecuted = $false
    nativeExecuted = $false; windowUsed = $false
    boundary = 'Parse/AST only. No native spawn, pool, position, shader, pixels, frame timing, network, CLR model or gameplay acceptance.'
}
$null = New-Item -ItemType Directory -Path $OutputDirectory
$result | ConvertTo-Json -Depth 7 | Set-Content -LiteralPath (Join-Path $OutputDirectory 'result.json') -Encoding utf8NoBOM
Write-Output ('MACHO-BRACE-VFX-' + $Variant + ' checks=' + $rows.Count + ' failures=' + $failed.Count + ' compiler=false CLR=false native=false')
if ($failed.Count) { exit 1 }
exit 0
