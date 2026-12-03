param(
    [ValidateSet('None','GroundRetirement','Wire','GroundReplay','NativeGrant','Range','Room','Owner','Duplicate','ReplayBudget','AuthorityContent','ReplayScope','DropInjection','DistinctState','TracePosition','TraceBounds','TraceRepeat','PlacementBypass','PlacementReservations','PlacementRoom','PlacementClient','PlacementRetry','PlacementWire')]
    [string]$Mutation='None',
    [switch]$ExpectRegression
)
$ErrorActionPreference='Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 is required.' }
$project=Split-Path $PSScriptRoot -Parent
$out=Join-Path $project ('build\pedestal-'+(Get-Date -Format 'yyyyMMdd-HHmmss-fff')+'-'+$Mutation)
$null=New-Item -ItemType Directory -Path $out
$inputs=@('src/EtgMultiplayerPedestal.cs','src/EtgMultiplayerPickups.cs','src/EtgMultiplayerSharing.cs',
    'src/EtgMultiplayerWorldLoot.cs','src/EtgMultiplayerProtocol.cs','tests/PedestalTests.cs','tests/test_pedestal.ps1')
foreach($path in $inputs) { Copy-Item -LiteralPath (Join-Path $project $path) -Destination $out }
function Block([string]$source,[string]$pattern) {
    $match=[regex]::Match($source,$pattern)
    if(!$match.Success){throw "Missing source $pattern"}
    $open=$source.IndexOf('{',$match.Index);$depth=1;$end=$open+1
    while($depth -gt 0 -and $end -lt $source.Length) {
        if($source[$end] -eq '{'){$depth++}elseif($source[$end] -eq '}'){$depth--};$end++
    }
    if($depth -ne 0){throw "Unbalanced $pattern"}
    $source.Substring($match.Index,$end-$match.Index)
}
$pickup=Get-Content -LiteralPath (Join-Path $out 'EtgMultiplayerPickups.cs') -Raw
$state=Get-Content -LiteralPath (Join-Path $project 'src/EtgMultiplayerPickupState.cs') -Raw
$sharing=Get-Content -LiteralPath (Join-Path $out 'EtgMultiplayerSharing.cs') -Raw
$world=Get-Content -LiteralPath (Join-Path $out 'EtgMultiplayerWorldLoot.cs') -Raw
$pedestal=Get-Content -LiteralPath (Join-Path $out 'EtgMultiplayerPedestal.cs') -Raw
$protocol=Get-Content -LiteralPath (Join-Path $out 'EtgMultiplayerProtocol.cs') -Raw
$revision=[regex]::Match($protocol,'public const byte Revision = (\d+);').Groups[1].Value
$parts=@()
$parts+=Block $world '(?m)^        private sealed class PersonalLootTemplate\s*\{'
foreach($name in @('MaterializePersonalLoot','BackfillPersonalLootForLateJoins')) {
    $parts+=Block $world ("(?m)^        private void $name\([^)]*\)\s*\{")
}
foreach($name in @('NetPickup','LocalDrop','PendingDrop','PickupOutcome')) {
    $parts+=Block $pickup ("(?m)^        private sealed class $name\s*\{")
}
$parts+=Block $pickup '(?m)^        private struct PickupWait\s*\{'
$parts+=Block $state '(?m)^        private sealed class PickupState\s*\{'
foreach($name in @('PickupStateEncodedSize','TryMetronomeLayout','TryMetronomeGun','EncodePickupStateCore','DecodePickupStateCore')) {
    $parts+=Block $state ("(?m)^        private static [\w\[\]]+ $name\([^)]*\)\s*\{")
}
foreach($name in @('PickupHeaderSize','PickupSpawnLength','PickupRetryInterval','PickupWaitTtl','PickupSpawnRetryLimit',
    'PickupSpawnCapacity','PickupOutstandingCapacity','DeferredPickupOutcomesPerFrame','PickupOutcomeSweepPerTick',
    'MsgPickupSpawn','MsgPickupDrop','MsgPickupClaim','MsgPickupRemove','MsgPickupReject','pickupSpawnRetryAt','scratchPickupSpawns',
    'scratchPickupSnapshot','pickupOutcomeCursor','pickupOutcomeCapacityBlocked','PickupStateMinimum','MaxPickupStateBytes')) {
    $match=[regex]::Match("$pickup`n$state", "(?m)^        private [^=;\r\n]+\b$name\s*(?:=[^;]+)?;")
    if(!$match.Success){throw "Missing field $name"}
    $parts+=$match.Value
}
foreach($name in @('BuildPickupMessage','ReadPickupMessage','IsCompletePickupStatePacket','HandlePickupSpawn','DrainPendingPickupSpawns','TickSharedPickups',
    'CommitHostPickup','HasHostPickupCapacity','UnregisterPickup','HandlePickupClaim')) {
    $parts+=Block $pickup ("(?m)^        private (?:static )?[\w\[\]]+ $name\([^)]*\)\s*\{")
}
foreach($name in @('PublishPickupDefinition','ShowPublishedPickup')) {
    $parts+=Block $sharing ("(?m)^        private void $name\([^)]*\)\s*\{")
}
$retire=Block $pickup '(?m)^        private void UnregisterPickup\([^)]*\)\s*\{'
$clear=Block $pickup '(?m)^        private void ClearPickupState\([^)]*\)\s*\{'
$claim=Block $pickup '(?m)^        private bool ClaimIsInReach\([^)]*\)\s*\{'
$boss=Block $world '(?m)^        public static void BossPedestalContentsPostfix\([^)]*\)\s*\{'
$materialize=Block $world '(?m)^        private void MaterializePersonalLoot\([^)]*\)\s*\{'
$sendClaim=Block $pickup '(?m)^        private void SendPickupClaim\([^)]*\)\s*\{'
foreach($check in @(
    @($world.Contains('InstallPedestalHooks(harmony);'),'native hooks installed'),
    @($retire.Contains('RetirePedestalView(entry);'),'outcome retires native view'),
    @($clear.Contains('ClearPedestalViews();'),'floor reset clears native views'),
    @($claim.Contains('return PedestalClaimInReach(slot, entry);'),'host claim uses native pedestal range'),
    @($sendClaim.Contains('TracePedestalClaim(IsClient ? mySlot : 0, entry, "request");') -and
        $sendClaim.Contains('if (!entry.claimLogged)'),'request trace uses existing first-claim log gate'),
    @($boss.Contains('pedestal = __instance, pedestalVariant = variant'),'native host platform retained'),
    @(!$boss.Contains('CreateOwnedSharedPickup(') -and !$boss.Contains('Destroy('),'boss does not convert to ground or destroy base'),
    @($materialize.Contains('CreatePedestalPickup(') -and $materialize.Contains('personal = personal.CopyForAcquisition();'),'late joins get distinct logical reward state'),
    @(!$pedestal.Contains('.DoPickup(') -and !$pedestal.Contains('.Spawn(') -and !$pedestal.Contains('HandleSpawnBehavior('),'replica does not run native reward spawn/grant')
)) { if(!$check[0]) {throw "Integration contract: $($check[1])"} }
$methods=($parts -join "`n").Replace("`r`n","`n")
$pedestal=$pedestal.Replace("`r`n","`n")
$needle='';$replacement='';$expectedFailure=''
switch($Mutation) {
    'GroundRetirement' {$needle='if (entry.pedestalVariant == 0)';$replacement='if (true)';$expectedFailure='FAIL: foreign logical reward survives absent ground object'}
    'Wire' {$needle='packet[23] = entry.pedestalVariant;';$replacement='packet[23] = 0;';$expectedFailure='FAIL: definition preserves native pedestal variant'}
    'GroundReplay' {$needle='pair.Value[23] == 0';$replacement='true';$expectedFailure='FAIL: client definition uses pedestal record'}
    'NativeGrant' {$needle='|| (!plugin.pedestalPickups.ContainsKey(__instance) && !plugin.IsNetworkBossPedestal(__instance))';$replacement='|| true';$expectedFailure='FAIL: native direct grant suppressed'}
    'Range' {$needle='sqrMagnitude < 1f';$replacement='sqrMagnitude <= 1f';$expectedFailure='FAIL: native strict one unit range'}
    'Room' {$needle='|| data.GetAbsoluteRoomFromPosition(cell) != data.GetAbsoluteRoomFromPosition(target)';$replacement='';$expectedFailure='FAIL: adjacent room within radius rejected'}
    'Owner' {$needle='if (entry.claimed || (entry.owner != Guid.Empty && entry.owner != participantId)) return false;';$replacement='if (entry.claimed) return false;';$expectedFailure='FAIL: foreign view stays hidden'}
    'Duplicate' {$needle='if (!entry.pendingClaim)';$replacement='if (true)';$expectedFailure='FAIL: client waits for authority without duplicate claim'}
    'ReplayBudget' {$needle='int budget = 2, start';$replacement='int budget = 3, start';$expectedFailure='FAIL: view materialization bounded to two'}
    'AuthorityContent' {$needle='view.contents = contents;';$replacement='view.contents = null;';$expectedFailure='FAIL: late native view displays authoritative item'}
    'ReplayScope' {$needle='finally { configuringPedestalView = previous; }';$replacement='finally { }';$expectedFailure='FAIL: native failure resets replay scope'}
    'DropInjection' {$needle='packet[4] != MsgPickupSpawn && packet[23] != 0';$replacement='false';$expectedFailure='FAIL: client drop cannot inject pedestal descriptor'}
    'DistinctState' {$needle='personal = personal.CopyForAcquisition();';$replacement='personal = template.state;';$expectedFailure='FAIL: personal rewards have separate acquisition identities'}
    'TracePosition' {$needle='position.x.ToString("R", culture)';$replacement='position.y.ToString("R", culture)';$expectedFailure='FAIL: claim trace preserves position age and hitbox offset'}
    'TraceBounds' {$needle='bounds.min.x.ToString("R", culture)';$replacement='bounds.max.x.ToString("R", culture)';$expectedFailure='FAIL: claim trace records exact native boundary without admitting it'}
    'TraceRepeat' {$needle='if (!entry.rejectLogged)';$replacement='if (true)';$expectedFailure='FAIL: rejected claim diagnostic is bounded without suppressing replies'}
    'PlacementBypass' {$needle='slot != 0 && !TryPersonalPedestalPosition(template, out position)';$replacement='false';$expectedFailure='FAIL: personal pedestal positions do not tie after sharing'}
    'PlacementReservations' {$needle='reserved.Add(occupied);';$replacement='';$expectedFailure='FAIL: all logical private rewards reserve nonoverlapping public bounds'}
    'PlacementRoom' {$needle='data.GetAbsoluteRoomFromPosition(cell) != room';$replacement='false';$expectedFailure='FAIL: foreign-only floor patch rejected'}
    'PlacementClient' {$needle='if (IsClient || gm == null';$replacement='if (gm == null';$expectedFailure='FAIL: client cannot allocate reward positions'}
    'PlacementRetry' {$needle='slot != 0 && Time.unscaledTime < template.pedestalPlacementRetryAt';$replacement='false';$expectedFailure='FAIL: unavailable placement retries are throttled'}
    'PlacementWire' {$needle='personal, position, owner,';$replacement='personal, template.position, owner,';$expectedFailure='FAIL: personal pedestal positions do not tie after sharing'}
}
if($needle) {
    if(!$methods.Contains($needle) -and !$pedestal.Contains($needle)){throw "Mutation anchor missing: $Mutation"}
    $methods=$methods.Replace($needle,$replacement);$pedestal=$pedestal.Replace($needle,$replacement)
}
$template=Get-Content -LiteralPath (Join-Path $out 'PedestalTests.cs') -Raw
$template=$template.Replace('ProtocolRevision=100','ProtocolRevision='+$revision).Replace('/* METHODS */',$methods)
$generated=Join-Path $out 'Generated.cs';$runtime=Join-Path $out 'Runtime.cs'
$template | Set-Content -LiteralPath $generated -Encoding utf8BOM
$pedestal | Set-Content -LiteralPath $runtime -Encoding utf8BOM
$exe=Join-Path $out 'tests.exe'
& (Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe') /nologo /utf8output /langversion:5 "/out:$exe" $generated $runtime 2>&1 |
    Set-Content -LiteralPath (Join-Path $out 'compile.txt') -Encoding utf8NoBOM
if($LASTEXITCODE -ne 0){Get-Content -LiteralPath (Join-Path $out 'compile.txt');throw 'Pedestal harness compilation failed.'}
$output=@(& $exe 2>&1 | ForEach-Object {"$_"});$exit=$LASTEXITCODE
$output | Set-Content -LiteralPath (Join-Path $out 'output.txt') -Encoding utf8NoBOM
$passed=if($ExpectRegression){$exit -ne 0 -and $output -contains $expectedFailure}else{$exit -eq 0}
$inputs | ForEach-Object { $file=Get-Item -LiteralPath (Join-Path $out (Split-Path $_ -Leaf))
    [ordered]@{source=$_;name=$file.Name;bytes=$file.Length;sha256=(Get-FileHash -LiteralPath $file.FullName).Hash}
} | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $out 'source-manifest.json') -Encoding utf8NoBOM
[ordered]@{passed=$passed;mutation=$Mutation;expectedRegression=[bool]$ExpectRegression;expectedFailure=$expectedFailure
    exitCode=$exit;nativeUnityExecution=$false;output=$output;evidence=$out} | ConvertTo-Json -Depth 4 |
    Tee-Object -FilePath (Join-Path $out 'result.json')
if(!$passed){throw 'Pedestal regression gate failed.'}
