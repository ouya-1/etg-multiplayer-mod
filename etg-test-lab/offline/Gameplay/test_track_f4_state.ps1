#requires -Version 7.0
# F4: compare the actual cache declarations and logic against the frozen pre-move
# revision, then execute the real reset / repeat-input methods with small engine
# stand-ins. No Unity, framework compiler installation or disk output needed.
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
$base = '38454ccdb330697ac6c433d12ff0c0762404e3f3'
Add-Type -AssemblyName Microsoft.CodeAnalysis.CSharp
$options = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion(
    [Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
function Read-Plugin([string]$text) {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($text, $options)
    $errors = @($tree.GetDiagnostics() | Where-Object Severity -eq Error)
    if ($errors.Count) { throw ($errors -join [Environment]::NewLine) }
    $found = @($tree.GetRoot().DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and
        $_.Identifier.Text -ceq 'EtgMultiplayerPlugin'
    })
    if ($found.Count -ne 1) { throw 'missing or duplicate plugin' }
    $found[0]
}
function Fields($type) {
    $type.Members | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and
        $_.Modifiers.Text -notcontains 'const' -and $_.Modifiers.Text -notcontains 'static'
    }
}
function Layout($fields) {
    foreach ($field in $fields) {
        foreach ($v in $field.Declaration.Variables) {
            '{0}:{1}:{2}' -f ($field.Modifiers.Text -contains 'readonly'), $field.Declaration.Type, ($v.ToString() -replace '\r?\n\s*',' ')
        }
    }
}
function Project($plugin, $state) {
    foreach ($field in (Fields $plugin)) { $field.ToString() }
    if ($state) { $state.ToString() }
    foreach ($member in $plugin.Members) {
        if ($member -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and
            $member.Declaration.Variables[0].Identifier.Text -cin $constants) { $member.ToString() }
        if ($member.Identifier.Text -cin $methods) { $member.ToString() }
    }
}
# Reassemble the original logical member view from the actual W7 holder and
# mirror. Exact substitutions only: a change in a guard or operand still fails.
function Read-PartsProjection($text) {
    $ingressFile=[IO.File]::ReadAllText((Join-Path $root 'src/World/EtgMultiplayerNativeEnemyObstacles.cs'))
    $guard=[regex]::Matches($ingressFile,'(?m)^#if !ETGM_DIFFICULTY_OFFLINE_TEST\s*$')
    if ($guard.Count -ne 1 -or $ingressFile -cnotmatch '(?m)^#endif\s*\z') { throw 'Missing unique guarded subpart host' }
    $guarded=$ingressFile.Substring($guard[0].Index+$guard[0].Length) -creplace '(?m)^#endif\s*\z',''
    $ingress = Read-Plugin ($guarded.Replace('System.Collections.Generic.','').Replace('global::EtgMultiplayer.EnemySubParts.','').Replace('global::EtgMultiplayer.',''))
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($text,$options)
    $core = $tree.GetRoot().Members.Members
    if ($core.Identifier.Text -cne 'EnemySubParts' -or $core.Modifiers.ToString() -cne 'internal sealed') { throw 'Wrong mirror type' }
    $holder = $ingress.Members | Where-Object { $_.Identifier.Text -ceq 'EnemySubPartsState' }
    if ($holder.Modifiers.ToString() -cne 'internal sealed') { throw 'Wrong census holder' }
    $portType = $ingress.Members | Where-Object { $_.Identifier.Text -ceq 'EnemySubPartsPort' }
    $visitor = $portType.Members | Where-Object { $_.Identifier.Text -ceq 'SampleEnemies' }
    $realFields = @(Fields $ingress | Where-Object { $_.Declaration.Variables[0].Identifier.Text -cmatch '^(partsState$|enemySubParts[A-Z])' })
    $pieces = @()
    foreach ($m in $core.Members) {
        if ($m.Identifier.Text -ceq 'SampleEnemy' -or $m -is [Microsoft.CodeAnalysis.CSharp.Syntax.ConstructorDeclarationSyntax]) { continue }
        if ($m.Declaration.Variables.Identifier.Text -contains 'port') { continue }
        if ($m.Declaration.Variables.Identifier.Text -contains 'partsState') {
            $pieces += $holder.ToString().Replace('internal sealed class','private sealed class')
            $pieces += $realFields | ForEach-Object ToString
            continue
        }
        $t = $m.ToString().Replace('internal ','private ').Replace('port.SessionStarted','sessionStarted').Replace('port.IsClient','IsClient').Replace('port.Count','enemyStates.Count').Replace('port.Contains(','enemyStates.ContainsKey(').Replace('port.Send(','BroadcastWorldPacket(').Replace('port.Log(','LogBoth(').Replace('EtgMultiplayerPlugin.EnemySubPartsPort.Newer(','IsEnemySampleNewer(').Replace('WireProtocol.Revision','ProtocolRevision').Replace('port.enemySubParts','enemySubParts')
        if ($m.Identifier.Text -ceq 'BroadcastEnemySubParts') {
            $sampler = $core.Members | Where-Object { $_.Identifier.Text -ceq 'SampleEnemy' }
            $b = ($sampler.Body.Statements | ForEach-Object ToString) -join [Environment]::NewLine
            $b = $b.Replace('port.HostFloor','hostFloorCounter').Replace('port.enemySubPartsMissing','enemySubPartsMissing') -creplace '\bid\b','kv.Key' -creplace '\bactor\b','state.actor' -creplace '\bguid\b','state.guid' -creplace '\bfloor\b','state.floor' -creplace 'return;','continue;'
            $enumeration = $visitor.Body.Statements[0].ToString().Replace('owner.enemyStates','enemyStates')
            $visit = 'if (state != null && state.actor != null) parts.SampleEnemy(kv.Key, state.actor, state.guid, state.floor);'
            if ($visitor.Body.Statements.Count -ne 1 -or !$enumeration.Contains($visit)) { throw 'Enemy enumeration adapter drift' }
            $t = $t.Replace('port.SampleEnemies(this);',$enumeration.Replace($visit,"if (state == null || state.actor == null) continue; $b"))
        }
        if ($m.Identifier.Text -ceq 'HideTerminalMuleShadow') { $t=$t.Replace('string guid, AIActor actor','EnemyState state').Replace('String.Equals(guid','String.Equals(state.guid').Replace('= actor.ShadowObject','= state.actor.ShadowObject') }
        if ($m.Identifier.Text -ceq 'TickEnemySubParts') { $t=$t -creplace 'AIActor actor;\s*bool visible;','EnemyState state;'; $t=$t.Replace('!port.TryShadow(pair.Key, out actor, out visible) || actor == null','!enemyStates.TryGetValue(pair.Key, out state) || state.actor == null').Replace('ReferenceEquals(actor,','ReferenceEquals(state.actor,').Replace('!= actor.ShadowObject','!= state.actor.ShadowObject').Replace('&& visible;','&& state.hasSampleSeq && !state.inactive && !state.gone && !state.clientTerminal;') }
        if ($m.Identifier.Text -cin @('ApplyEnemySubPart','ApplyToadieScepterPart')) { $t=$t -creplace 'string guid;\s*AIActor actor = port.Actor\(id, out guid\);\s*if \(actor == null\)','EnemyState state; if (!enemyStates.TryGetValue(id, out state) || state == null || state.actor == null)'; $t=$t.Replace('String.Equals(guid','String.Equals(state.guid').Replace('id, actor,','id, state.actor,').Replace('!= actor.transform','!= state.actor.transform') }
        if ($m.Identifier.Text -ceq 'PruneStaleToadieScepters') { $t=$t -creplace 'string guid;\s*AIActor actor = port.Actor\(kv.Key, out guid\);','AIActor actor = null; EnemyState state; if (enemyStates.TryGetValue(kv.Key, out state) && state != null) actor = state.actor;' }
        $pieces += $t
    }
    Read-Plugin ("class EtgMultiplayerPlugin {" + ($pieces -join [Environment]::NewLine) + "}")
}
# F4 predates the Mine Flayer transport. Remove only its six new declarations
# and its exact per-instance state reference before comparing the historic visual
# members. Unexpected fields/methods still go through the original layout/logic checks.
function Read-ArchivedVisuals([string]$text) {
    $plugin = Read-Plugin $text
    $state = @($plugin.Members | Where-Object { $_.Identifier.Text -ceq 'EnemyVisualsState' })
    $field = @($state.Members | Where-Object {
        $_.ToString() -ceq 'internal readonly MineFlayerTrailTransport.State mineFlayerTrails = new MineFlayerTrailTransport.State();'
    })
    if ($field.Count -ne 1) { throw 'Missing or duplicate per-instance Mine Flayer state' }
    $additions = @($field[0])
    foreach ($signature in @(
        'internal struct MineFlayerTrailPort','private void PublishMineFlayerTrailCapture(MineFlayerTrailCapture capture)',
        'private void HandleMineFlayerTrail(byte[] data)','private void TickMineFlayerTrailStreams()',
        'private void RetireMineFlayerTrail(uint id)','private void ClearMineFlayerTrailStreams()'
    )) {
        $member = @($plugin.Members | Where-Object { ($_.ToString() -split '\{',2)[0].Trim() -ceq $signature })
        if ($member.Count -ne 1) { throw "Missing or duplicate trail boundary: $signature" }
        $additions += $member[0]
    }
    foreach ($m in ($additions | Sort-Object SpanStart -Descending)) {
        $text = $text.Remove($m.SpanStart, $m.Span.Length)
    }
    Read-Plugin $text
}

function F4Flat($node) { $node.DescendantTokens().Text -join '' }
function F4Name($node) {
    if($node.Identifier.Text){return $node.Identifier.Text}
    return @($node.Declaration.Variables.Identifier.Text)[0]
}
function F4One($nodes,$label) {
    $items=@($nodes)
    if($items.Count -ne 1){throw "Expected one $label, got $($items.Count)"}
    $items[0]
}
function F4Equal([string]$want,[string]$got,[string]$name) {
    if($want -ceq $got){return}
    $i=0
    while($i -lt [Math]::Min($want.Length,$got.Length) -and $want[$i] -ceq $got[$i]){$i++}
    $k=[Math]::Max(0,$i-35)
    throw "$name logic differs at $i, expected '$($want.Substring($k,[Math]::Min(120,$want.Length-$k)))' got '$($got.Substring($k,[Math]::Min(120,$got.Length-$k)))'"
}
function Read-VisualsProjection([string]$text) {
    $archive = @(git --no-optional-locks --no-lazy-fetch -C $root show '482c1432b:src/Presentation/EtgMultiplayerEnemyVisuals.cs')
    if($LASTEXITCODE){throw 'Missing frozen pre-W20 visual member ordering'}
    $reference=Read-ArchivedVisuals ($archive -join [Environment]::NewLine)
    $hostPlugin=Read-Plugin ([IO.File]::ReadAllText((Join-Path $root 'src/Presentation/EtgMultiplayerWeaponNativeVfx.cs')))
    $src=[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($text,$options)
    if(@($src.GetDiagnostics()|Where-Object Severity -eq Error).Count){throw 'Replica visual source must parse in C#5'}
    $ns=$src.GetRoot().Members[0]
    $flow=F4One ($ns.Members|Where-Object Identifier -ne $null) 'replica visual leaf'
    if($ns.Name.ToString() -cne 'EtgMultiplayer' -or $flow.Identifier.Text -cne 'EnemyReplicaVisualFlow' -or
       $flow.Modifiers.ToString() -cne 'internal sealed'){throw 'Replica visual ownership'}
    F4Equal 'privatereadonlyEtgMultiplayerPlugin.EnemyVisualsStatevisualState;' (F4Flat (F4One ($flow.Members|Where-Object {(F4Name $_) -ceq 'visualState'}) 'flow state reference')) 'flow state reference'
    F4Equal 'internalEnemyReplicaVisualFlow(EtgMultiplayerPlugin.EnemyVisualsStatestate){visualState=state;}' (F4Flat (F4One ($flow.Members|Where-Object {$_.Identifier.Text -ceq 'EnemyReplicaVisualFlow'}) 'flow constructor')) 'flow state binding'
    $box=F4One ($hostPlugin.Members|Where-Object {$_.Identifier.Text -ceq 'EnemyVisualsState'}) 'replica visual state'
    $port=F4One ($hostPlugin.Members|Where-Object {$_.Identifier.Text -ceq 'EnemyVisualPort'}) 'replica visual port'
    if($box.Modifiers.ToString() -cne 'internal sealed' -or $port.Modifiers.ToString() -cne 'internal'){throw 'Replica visual host shape'}
    $bind=@{
        Flow='internalreadonlyEtgMultiplayer.EnemyReplicaVisualFlowFlow;'
        EnemyVisualsState='internalEnemyVisualsState(){Flow=newEtgMultiplayer.EnemyReplicaVisualFlow(this);}'
        LogSample='internalvoidLogSample(EtgMultiplayerPluginowner,stringmessage,floatnow,boolcanRepeat){owner.LogStatusSample(refreplicaIdleLog,message,now,canRepeat);}'
    }
    foreach($n in $bind.Keys){F4Equal $bind[$n] (F4Flat (F4One ($box.Members|Where-Object {(F4Name $_) -ceq $n}) $n)) $n}
    F4Equal 'internalreadonlyMineFlayerTrailTransport.StatemineFlayerTrails=newMineFlayerTrailTransport.State();' (F4Flat (F4One ($box.Members|Where-Object {(F4Name $_) -ceq 'mineFlayerTrails'}) 'per-instance trail state')) 'per-instance trail state'
    foreach ($signature in @(
        'internalstructMineFlayerTrailPort',
        'privatevoidHandleMineFlayerTrail(byte[]data)','privatevoidTickMineFlayerTrailStreams()',
        'privatevoidRetireMineFlayerTrail(uintid)','privatevoidClearMineFlayerTrailStreams()'
    )) {
        $hit=@($hostPlugin.Members|Where-Object {((F4Flat $_) -split '\{',2)[0] -ceq $signature})
        if($hit.Count -ne 1){throw "Missing relocated trail boundary: $signature"}
    }
    $realFields=@(Fields $box|Where-Object {(F4Name $_) -cnotin 'Flow','mineFlayerTrails'})
    if($realFields.Count + 4 -ne $box.Members.Count){throw 'Replica visual extra state members'}
    F4Equal 'privatereadonlyEtgMultiplayerPluginowner;' (F4Flat (F4One ($port.Members|Where-Object {(F4Name $_) -ceq 'owner'}) 'visual port owner')) 'visual port owner'
    F4Equal '{this.owner=owner;}' (F4Flat (F4One ($port.Members|Where-Object {$_.Kind() -eq 'ConstructorDeclaration'}) 'visual port constructor').Body) 'visual port constructor'
    $fieldBindings=@{
        IsClient='owner.IsClient'; Verbose='owner.verboseLogs'; EnemyCount='owner.enemyStates.Count'
        TouchCalls='owner.replicaTouchCalls'; BossReceivedAt='owner.bossReceivedAt'
    }
    foreach($n in $fieldBindings.Keys){
        F4Equal ("{get{return"+$fieldBindings[$n]+";}}") (F4Flat (F4One ($port.Members|Where-Object {$_.Identifier.Text -ceq $n}) $n).AccessorList) $n
    }
    $portBindings=@{
        HasEnemy='{returnowner.enemyStates.ContainsKey(id);}'; IsSpectre='{returnowner.clientSpectreViews.ContainsKey(id);}'
        HasBossFrame='{returnowner.bossFrames.ContainsKey(id);}'
        TryBossFlags='{BossFrameframe;if(owner.bossFrames.TryGetValue(id,outframe)){flags=frame.flags;returntrue;}flags=0;returnfalse;}'
        ChildPresents='{returnowner.enemyChildPresentedSprites.Contains(sprite);}'
        SyncStatusBodies='{owner.SyncRegisteredEnemyStatusBodies(actor);}'
        SyncContactGate='{owner.SyncReplicaContactGateForBody(body);}'
        Log='{owner.LogBoth(text);}'; LogWindow='{owner.LogReplicaVisualWindow();}'
        IsPositioned='{returnNativeEnemyGuns.ContainsKey(gun);}'; SampleGunPose='{returnSampleEnemyGunPose(actor);}'
        GetEnumerator='{returnnewEnemy.Cursor(owner);}'
    }
    foreach($n in $portBindings.Keys){
        F4Equal $portBindings[$n] (F4Flat (F4One ($port.Members|Where-Object {$_.Identifier.Text -ceq $n}) $n).Body) $n
    }
    if($port.Members.Count -ne ($fieldBindings.Count+$portBindings.Count+3)){throw 'Unexpected visual port members'}
    $view=F4One ($port.Members|Where-Object {$_.Identifier.Text -ceq 'Enemy' -and $_.Kind() -eq 'StructDeclaration'}) 'borrowed enemy row'
    $cursor=F4One ($view.Members|Where-Object {$_.Identifier.Text -ceq 'Cursor' -and $_.Kind() -eq 'StructDeclaration'}) 'dictionary cursor'
    F4Equal 'internalstructCursor:System.IDisposable{privateDictionary<int,EnemyState>.Enumeratorrows;internalCursor(EtgMultiplayerPluginowner){rows=owner.enemyStates.GetEnumerator();}publicEnemyCurrent{get{returnnewEnemy(rows.Current);}}publicboolMoveNext(){returnrows.MoveNext();}publicvoidDispose(){rows.Dispose();}}' (F4Flat $cursor) 'dictionary cursor'
    foreach($n in 'actor','guid','wireId','visible','hittable','gunHidden','handHidden','sampleSeq','clipIndex','shadowSprite','animator','gunPose'){
        F4Equal ("{get{returnvalue.$n;}}") (F4Flat (F4One ($view.Members|Where-Object {$_.Identifier.Text -ceq $n}) $n).AccessorList) $n
    }
    if ($view.Members.Count -ne 18) {throw 'Unexpected borrowed row members'}
    F4Equal 'internalreadonlyintId;' (F4Flat (F4One ($view.Members|Where-Object {(F4Name $_) -ceq 'Id'}) 'borrowed key')) 'borrowed key'
    F4Equal 'privatereadonlyEnemyStatevalue;' (F4Flat (F4One ($view.Members|Where-Object {(F4Name $_) -ceq 'value'}) 'borrowed row')) 'borrowed row'
    F4Equal '{Id=row.Key;value=row.Value;}' (F4Flat (F4One ($view.Members|Where-Object {$_.Kind() -eq 'ConstructorDeclaration'}) 'row constructor').Body) 'row binding'
    F4Equal '{host.owner.ApplyReplicaEnemyGunPose(view,value,handVisible);}' (F4Flat (F4One ($view.Members|Where-Object {$_.Identifier.Text -ceq 'ApplyGunPose'}) 'gun call').Body) 'gun call'
    F4Equal '{host.owner.NeutralizeReplicaTouchDamage(value);}' (F4Flat (F4One ($view.Members|Where-Object {$_.Identifier.Text -ceq 'NeutralizeTouch'}) 'touch call').Body) 'touch call'
    $hostBodies=@{
        EnemyVisualHost='{get{returnnewEtgMultiplayer.EtgMultiplayerPlugin.EnemyVisualPort(this);}}'
        TickReplicaVisualStack='{visualState.Flow.TickReplicaVisualStack(EnemyVisualHost,dt);}'
        TickReplicaRenderReassert='{visualState.Flow.TickReplicaRenderReassert(EnemyVisualHost);}'
        ClearReplicaStackViews='{visualState.Flow.ClearReplicaStackViews();}'
        NeutralizeReplicaTouchDamage='{if(!IsClient){replicaTouchSkipHost++;return;}visualState.Flow.NeutralizeReplicaTouchDamage(EnemyVisualHost,state.actor,refstate.touchDamageNeutralized,refreplicaTouchCalls,refreplicaTouchSkipNoBody);}'
        AttachedReplicaHands='{returnEtgMultiplayer.EnemyReplicaVisualFlow.AttachedReplicaHands(shooter);}'
        BuildReplicaHands='{returnvisualState.Flow.BuildReplicaHands(EnemyVisualHost,hands,view);}'
    }
    foreach($n in $hostBodies.Keys){
        $member=F4One ($hostPlugin.Members|Where-Object {$_.Identifier.Text -ceq $n}) $n
        $b=if($member.Body){$member.Body}else{$member.AccessorList}
        F4Equal $hostBodies[$n] (F4Flat $b) $n
    }
    $sampling=@($hostPlugin.Members|Where-Object {$_.Identifier.Text -ceq 'SampleAuthorityWeaponRenderBits'})
    if($sampling.Count -ne 2){throw 'Replica authority sample overload count'}
    F4Equal '{objectunused=null;returnEtgMultiplayer.EnemyReplicaVisualFlow.SampleAuthorityWeaponRenderBits(actor,false,refunused,outgunDrawn,outhandDrawn);}' (F4Flat $sampling[0].Body) 'sample without cache'
    F4Equal '{if(state==null)returnSampleAuthorityWeaponRenderBits(actor,outgunDrawn,outhandDrawn);returnEtgMultiplayer.EnemyReplicaVisualFlow.SampleAuthorityWeaponRenderBits(actor,true,refstate.hostWeaponCache,outgunDrawn,outhandDrawn);}' (F4Flat $sampling[1].Body) 'sample with cache'
    $replace=[ordered]@{
        'EtgMultiplayerPlugin.EnemyVisualPort.IsPositioned('='NativeEnemyGuns.ContainsKey('
        'EtgMultiplayerPlugin.EnemyVisualPort.SampleGunPose('='SampleEnemyGunPose('
        'EtgMultiplayerPlugin.EnemyVisualPorthost,'='';'EtgMultiplayerPlugin.EnemyVisualPorthost'=''
        'EtgMultiplayerPlugin.EnemyVisualPort.Enemy'='EnemyState'
        'EtgMultiplayerPlugin.'=''
        '(host,'='(';'(host)'='()'
        'host.IsClient'='IsClient';'host.EnemyCount'='enemyStates.Count';'host.TouchCalls'='replicaTouchCalls'
        'host.LogWindow('='LogReplicaVisualWindow(';'host.Verbose'='verboseLogs'
        'host.IsSpectre('='clientSpectreViews.ContainsKey(';'host.HasBossFrame('='bossFrames.ContainsKey('
        'host.HasEnemy('='enemyStates.ContainsKey(';'host.Log('='LogBoth('
        'host.ChildPresents('='enemyChildPresentedSprites.Contains('
        'host.SyncStatusBodies('='SyncRegisteredEnemyStatusBodies('
        'host.SyncContactGate('='SyncReplicaContactGateForBody(';'host.BossReceivedAt'='bossReceivedAt'
        'byteflags;'='BossFrameframe;';'host.TryBossFlags(id,outflags)'='bossFrames.TryGetValue(id,outframe)';'(flags&'='(frame.flags&'
        'visualState.Flow.ReplicaLastSummary()'='ReplicaLastSummary()'
        'visualState.LogSample(this,'='LogStatusSample(refvisualState.replicaIdleLog,'
        'System.Reflection.FieldInfo'='FieldInfo'
    }
    $seen = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
    $pieces=foreach($m in $reference.Members){
        $n=F4Name $m
        if($n -ceq 'EnemyVisualsState'){
            'private sealed class EnemyVisualsState {' + (($realFields | ForEach-Object {$_.ToString().Replace('private StatusLogSample replicaIdleLog','internal StatusLogSample replicaIdleLog')}) -join [Environment]::NewLine) + '}'
            continue
        }
        $expect=F4Flat $m
        $nodes=@($flow.Members|Where-Object {$n -cne 'visualState' -and (F4Name $_) -ceq $n})
        $actuallyFlow=$nodes.Count -ne 0
        if(!$actuallyFlow){$nodes=@($hostPlugin.Members|Where-Object {(F4Name $_) -ceq $n})}
        $cachedSampling=$n -ceq 'SampleAuthorityWeaponRenderBits' -and $m.ParameterList.Parameters.Count -eq 4
        if($n -ceq 'SampleAuthorityWeaponRenderBits' -and !$cachedSampling){
            $live=$sampling[0]
            $got=(F4Flat $live).Replace((F4Flat $live.Body),'{returnSampleAuthorityWeaponRenderBits(null,actor,outgunDrawn,outhandDrawn);}')
            $actuallyFlow=$false
        } else {
            $live=F4One $nodes $n
            $got=F4Flat $live
        }
        if($actuallyFlow){[void]$seen.Add($n)}
        if($n -ceq 'TickReplicaStackBody'){
            $got=$got.Replace('foreach(EtgMultiplayerPlugin.EnemyVisualPort.Enemystinhost){intid=st.Id;',
                'foreach(KeyValuePair<int,EnemyState>kvinenemyStates){EnemyStatest=kv.Value;')
            # id here is the borrowed row's key; never rewrite the diagnostic literal "id=".
            $chunks=[regex]::Split($got,'("(?:\\.|[^"\\])*")')
            for($i=0;$i -lt $chunks.Length;$i+=2){$chunks[$i]=$chunks[$i] -creplace '(?<![A-Za-z0-9_])id(?![A-Za-z0-9_])','kv.Key'}
            $got=($chunks -join '').Replace('st.ApplyGunPose(host,view,handVisible)','ApplyReplicaEnemyGunPose(view,st,handVisible)')
        }
        if($n -ceq 'ResolveReplicaStackView'){$got=$got.Replace('st.NeutralizeTouch(host)','NeutralizeReplicaTouchDamage(st)')}
        if($n -ceq 'NeutralizeReplicaTouchDamage'){
            $got=$got.Replace('AIActoractor,refboolneutralized,reflongreplicaTouchCalls,reflongreplicaTouchSkipNoBody){',
                'EnemyStatestate){if(!IsClient){replicaTouchSkipHost++;return;}AIActoractor=state.actor;')
            $got=$got.Replace('!neutralized','!state.touchDamageNeutralized').Replace('neutralized=true','state.touchDamageNeutralized=true')
        }
        if($cachedSampling){
            $got=$got.Replace('AIActoractor,boolcacheable,refobjectstorage,','EnemyStatestate,AIActoractor,').
                Replace('if(cacheable)','if(state!=null)').
                Replace('cache=storageas','cache=state.hostWeaponCacheas').Replace('storage=cache;','state.hostWeaponCache=cache;')
        }
        foreach($k in $replace.Keys){$got=$got.Replace($k,$replace[$k])}
        if($expect.StartsWith('private',[StringComparison]::Ordinal) -and $got.StartsWith('internal',[StringComparison]::Ordinal)){
            $got='private'+$got.Substring(8)
        }
        F4Equal $expect $got $n
        if($n -cin 'visualState','replicaTouchCalls','ClearReplicaStackViews','ReplicaLastSummary','ReplicaDiagSeconds'){
            $live.ToString() -creplace '^internal ','private '
        }else{
            # Only the already-matched lexical view supplies historic trivia.
            $m.ToString()
        }
    }
    $extra=@($flow.Members|Where-Object {!$seen.Contains((F4Name $_))}|ForEach-Object {F4Name $_})
    if(($extra -join '|') -cne 'visualState|EnemyReplicaVisualFlow|ReceiveTrail|TickTrails|RetireTrail|ClearTrails'){throw 'Unexpected replica visual members'}
    $verified=Read-Plugin ("class EtgMultiplayerPlugin {" + ($pieces -join [Environment]::NewLine) + "}")
    $verified
}
function CSharpTokens($text) {
    ([Microsoft.CodeAnalysis.CSharp.SyntaxFactory]::ParseTokens($text,0,0,$options) | ForEach-Object Text) -join '|'
}
$constants = @('ReplicaDiagSeconds','EnemyChildPendingSeconds','EnemyVfxPendingSeconds',
    'EnemyChildPendingMax','EnemyVfxPendingMax')
$methods = @(
    'ClearEnemyChildAnimator','ClearEnemyLaserSights','ClearEnemyVfx',
    'ClearReplicaStackViews','ClearEnemySubPartsState','QueueEnemyChildRecord',
    'QueueEnemyVfx','EnemyVfxHasPending','ReplicaLastSummary','GetEnemySubPartRecord',
    'HideEnemyLaser'
)
$paths = @(
    'Gameplay/Combat/EtgMultiplayerEnemyChildAnimator.cs',
    'Gameplay/Combat/EtgMultiplayerEnemyLaserSights.cs',
    'Presentation/EtgMultiplayerEnemyVfx.cs',
    'Presentation/EtgMultiplayerEnemyVisuals.cs',
    'Presentation/EtgMultiplayerEnemySubParts.cs'
)
$refs = @('childAnimState','laserState','vfxState','visualState','partsState')
# External references, including tests and literal reflection, remain on the plugin.
$protected = @(
    'enemyChildPresentedSprites','hostEnemyLasers','enemyLaserViews',
    'enemyVfxQueue','enemyVfxPending','enemyVfxDying',
    'replicaTouchCalls','replicaTouchSkipHost','replicaTouchSkipNoBody',
    'enemySubPartsSentRecords','enemySubPartsReceived','enemySubPartsApplied',
    'enemySubPartsInvalid','enemySubPartsStaleSeq','enemySubPartsMissing',
    'enemySubPartsClipMissing','enemySubPartsAnimatorEnabled','enemySubPartsShadowApplied',
    'enemySubPartsSpriteMismatch','enemySubPartsPendingDropped','enemySubPartsResolveFailed'
)
$before = @()
$after = @()
$map = @{}
for ($i = 0; $i -lt $paths.Length; $i++) {
    $file = 'src/' + $paths[$i]
    $oldText = git -C $root show ($base + ':' + $file)
    if ($LASTEXITCODE) { throw "Cannot read baseline $base $file" }
    $old = Read-Plugin ($oldText -join [Environment]::NewLine)
    $newText = [IO.File]::ReadAllText((Join-Path $root $file))
    $new = if ($i -eq 4) { Read-PartsProjection $newText } elseif ($i -eq 3) { Read-VisualsProjection $newText } else { Read-Plugin $newText }
    $name = [IO.Path]::GetFileNameWithoutExtension($file).Substring('EtgMultiplayer'.Length) + 'State'
    $ref = $refs[$i]
    $state = @($new.Members | Where-Object { $_.Identifier.Text -ceq $name })
    if ($state.Count -ne 1 -or ($state[0].Modifiers.Text -join ' ') -cne 'private sealed') {
        throw "State shape: $name"
    }
    $state = $state[0]
    $original = @(Fields $old)
    $outer = @(Fields $new)
    $inner = @(Fields $state)
    $names = @($inner.Declaration.Variables.Identifier.Text)
    $direct = @($outer.Declaration.Variables.Identifier.Text)
    $reference = @($outer | Where-Object { $_.ToString() -ceq "private readonly $name $ref = new $name();" })
    foreach ($id in $original.Declaration.Variables.Identifier.Text) {
        if (($id -cin $protected) -ne ($id -cin $direct)) { throw "Wrong migration boundary: $id" }
    }
    foreach ($fieldName in $names) { $map[$fieldName] = "$ref.$fieldName" }
    $before += Project $old $null
    $after += Project $new $state
    if ($name -ceq 'EnemyLaserSightsState') {
        $after += @'
    public void CheckLaserOwnership() {
        var other = new F4After();
        Check(!Object.ReferenceEquals(laserState.enemyLaserReplay, other.laserState.enemyLaserReplay));
        Check(!Object.ReferenceEquals(laserState.sendBuffer, other.laserState.sendBuffer));
    }
'@
        continue
    }
    if ($reference.Count -ne 1 -or $inner.Count -ne $state.Members.Count) {
        throw "Bad reference or non-field member: $name"
    }
    $left = @($outer | Where-Object { $_ -ne $reference[0] })
    $oldLayout = @(Layout $original)
    $expected = @($oldLayout | Where-Object { (($_ -split ':',3)[2] -split ' ')[0] -cin $names })
    $kept = @($oldLayout | Where-Object { $_ -cnotin $expected })
    if (($expected -join '|') -cne ((Layout $inner) -join '|') -or
        ($kept -join '|') -cne ((Layout $left) -join '|')) {
        Compare-Object $expected @(Layout $inner) | Out-String | Write-Host
        throw "Field type, initialization, order or readonly mismatch: $name"
    }
    # Includes every original method, property, nested type, static and constant,
    # not just the subset that is compiled below.
    $logic = @($old.Members | Where-Object { $_ -notin $original } | ForEach-Object ToString)
    $updated = @($new.Members | Where-Object { $_ -notin $outer -and $_ -ne $state } | ForEach-Object ToString)
    $leftText = ($logic -join '|') -replace '\r\n',"`n"
    $rightText = ($updated -join '|').Replace("$ref.",'') -replace '\r\n',"`n"
    if ($name -ceq 'EnemyVfxState') {
        $leftText=$leftText.Replace('HasMimicIntro(actor)','MimicIntro.HasMimicIntro(actor)').Replace('actor.EnemyGuid == MeduziMuzzleGuid','actor.EnemyGuid == MeduziMuzzle.Guid')
    }
    if ($name -ceq 'EnemySubPartsState') {
        $leftText=CSharpTokens $leftText; $rightText=CSharpTokens $rightText
    }
    # 0xD2 接收行为由 test_enemy_child_animator_pending.ps1 覆盖。这里仍执行队列、重复输入与重置。
    if ($name -cne 'EnemyChildAnimatorState' -and $leftText -cne $rightText) { throw "Logic drift: $name" }
    $pattern = '\b(?:' + ($names -join '|') + ')\b'
    $newBody = $updated -join '|'
    foreach ($hit in [regex]::Matches($newBody,$pattern)) {
        $start = $hit.Index - $ref.Length - 1
        if ($start -lt 0 -or $newBody.Substring($start,$ref.Length + 1) -cne "$ref.") {
            throw "Unqualified field: $($hit.Value)"
        }
    }
}

$fixtures = @'
    class Time { public static float unscaledTime = 3f; }
    class tk2dSpriteAnimator {} class tk2dBaseSprite {} class EnemyChildSlotTable {}
    class EnemyChildSlot {} class EnemyChildEntity {} class Gun {} class AIActor {}
    class EnemyChildAnimatorWire {
        public const int MaxRecords = 26;
        public struct Record { public ushort id; public byte slot; public uint seq; }
        public static bool IsNewer(uint a,uint b) { return a != b && (int)(a - b) > 0; }
    }
    class EnemyChildPending { public EnemyChildAnimatorWire.Record record; public float expiresAt; }
    void ForgetEnemyChildEntity(EnemyChildEntity e) {}
    class HostEnemyLaser {} class EnemyLaserTemplate {}
    class EnemyLaserWire { public const int PacketSize = 60; public class Replay { public int n; public void Clear() { n = 0; } } }
    class Renderer { public bool enabled = true; }
    class Sprite { public Renderer renderer = new Renderer(); public object gameObject = new object(); }
    class EnemyLaserView { public Sprite sprite = new Sprite(); }
    class EnemyVfxWire { public const int MaxRecords = 16; public struct Record { public ushort id; } }
    class EnemyVfxPending { public EnemyVfxWire.Record record; public float expiresAt; }
    class EnemyVfxDyingBody {} void EnemyVfxDropOverflow(EnemyVfxWire.Record r) { throw new Exception(); }
    class ReplicaStackView {} struct StatusLogSample {}
    class SubPartView {} class PendingSubPart {} class ToadieScepterView {}
    class EnemySubPartsWire { public class Record {} }
    static void Check(bool ok) { if (!ok) throw new Exception("F4 projection failed"); }
'@
$exercise = @'
    public string Run() {
        Check(replicaDiagTimer == 30f && replicaFirstWindowPending && replicaLastId == -1);
        Check(ReplicaLastSummary() == "none" && replicaLastGuid == "-" && replicaLastClip == "-");
        Check(enemyChildPending.Count == 0 && enemyLaserSequence == 0 && enemyVfxQueued == 0);
        var child = new EnemyChildAnimatorWire.Record { id = 2, slot = 1, seq = 9 };
        QueueEnemyChildRecord(child); QueueEnemyChildRecord(child);
        child.seq = 8; QueueEnemyChildRecord(child);
        Check(enemyChildPending[33].record.seq == 9 && enemyChildQueuedPending == 1);
        child.seq = 10; QueueEnemyChildRecord(child);
        Check(enemyChildPending[33].record.seq == 10 && enemyChildPending.Count == 1);
        enemyChildBatchSlots[0] = new EnemyChildSlot(); enemyChildQueued = 3;
        var view = new EnemyLaserView(); enemyLaserViews.Add(1, view);
        HideEnemyLaser(1); HideEnemyLaser(1); Check(!view.sprite.renderer.enabled);
        enemyLaserReplay.n = 5; enemyLaserSequence = 7; enemyLaserSampleTimer = 3f;
        var fx = new EnemyVfxWire.Record { id = 4 };
        QueueEnemyVfx(fx); QueueEnemyVfx(fx);
        Check(EnemyVfxHasPending(4) && !EnemyVfxHasPending(5) && enemyVfxQueued == 2);
        replicaStackViews.Add(1, new ReplicaStackView()); replicaStackPruneTimer = 1f;
        replicaLastId = 5; replicaLastFlags = 33; replicaLastGuid = "g"; replicaLastClip = "idle";
        string visual = ReplicaLastSummary(); Check(visual == ReplicaLastSummary());
        var part = GetEnemySubPartRecord(3);
        Check(Object.ReferenceEquals(part, GetEnemySubPartRecord(3)) && enemySubPartsBatch.Count == 4);
        enemySubPartsQueued = 7; enemySubPartsAppliedSeq.Add(3, 1); toadieScepterAppliedSeq.Add(3, 2);
        for (int i = 0; i < 2; i++) {
            ClearEnemyChildAnimator(); ClearEnemyLaserSights(); ClearEnemyVfx();
            ClearReplicaStackViews(); ClearEnemySubPartsState();
            Check(enemyChildPending.Count == 0 && enemyChildBatchSlots[0] == null && enemyChildQueued == 0);
            Check(enemyLaserViews.Count == 0 && enemyLaserReplay.n == 0 && enemyLaserSequence == 0 && enemyLaserSampleTimer == 0f);
            Check(!EnemyVfxHasPending(4) && enemyVfxQueued == 2 && enemyChildQueuedPending == 1);
            Check(replicaStackViews.Count == 0 && replicaStackPruneTimer == 0 && ReplicaLastSummary() == visual);
            Check(enemySubPartsBatch.Count == 0 && enemySubPartsQueued == 0 && enemySubPartsAppliedSeq.Count == 0 && toadieScepterAppliedSeq.Count == 0);
        }
        return visual + ":" + enemyVfxQueued + ":" + enemyChildQueuedPending;
    }
'@
$qualified = [regex]::Replace($exercise, ('\b(?:' + ($map.Keys -join '|') + ')\b'), { param($m) $map[$m.Value] })
$source = @"
using System;
using System.Collections.Generic;
using EtgMultiplayer;
$([IO.File]::ReadAllText((Join-Path $root 'src/Gameplay/ItemsAndOther/Runtime/PoseBufferSlot.cs')))
namespace UnityEngine { class Object { public static void Destroy(object target) {} } }
public sealed class F4Before { $fixtures
$($before -join [Environment]::NewLine)
$exercise
}
public sealed class F4After { $fixtures
$($after -join [Environment]::NewLine)
$qualified
}
"@
Add-Type -TypeDefinition $source -CompilerOptions '/langversion:5' -IgnoreWarnings -WarningAction SilentlyContinue
$a = [F4Before]::new().Run()
[F4After]::new().CheckLaserOwnership()
$b = [F4After]::new().Run()
if ($a -cne $b -or $b -cne [F4After]::new().Run()) { throw 'Baseline or instance discrepancy' }
"F4 PASS: C#5 initial/repeated input/double reset/fresh instance, output=$b"
