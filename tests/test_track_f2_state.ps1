#requires -Version 7.0
# Scoped C# 5 differential. No Unity/game DLLs, output files or deployment.
param([string]$Revision = '38454ccd')
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$parse = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion(
    [Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
function Read-Plugin([string]$source) {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($source, $parse)
    foreach ($diag in $tree.GetDiagnostics()) { if ($diag.Severity -eq 'Error') { throw $diag.ToString() } }
    $tree.GetRoot().Members[0].Members | Where-Object { $_.Identifier.Text -ceq 'EtgMultiplayerPlugin' }
}
function Fields($owner) {
    $map = @{}
    foreach ($member in $owner.Members) {
        if ($member.Kind() -ne 'FieldDeclaration' -or $member.Modifiers.Text -contains 'static' -or
            $member.Modifiers.Text -contains 'const') { continue }
        foreach ($v in $member.Declaration.Variables) {
            $map.Add($v.Identifier.Text, "$($member.Modifiers.Text -contains 'readonly') $($member.Declaration.Type) $($v.Initializer.Value)")
        }
    }
    $map
}
function Logic($owner, $skip) {
    foreach ($m in $owner.Members) {
        if ($m.Kind() -eq 'ClassDeclaration' -and $m.Identifier.Text -ceq $skip) { continue }
        if ($m.Kind() -ne 'FieldDeclaration' -or $m.Modifiers.Text -contains 'const' -or
            $m.Modifiers.Text -contains 'static') { $m.ToString() }
    }
}
# Replay only the reviewed owner-migration hunks backwards, in memory. Compare each
# live postimage before replacing it: neither the working copy nor a moving HEAD
# supplies expected code. All other live lines remain for the original differential.
function Project-PriorOwners([string]$root,[string]$file,[string]$source) {
    $path=[IO.Path]::GetRelativePath($root,$file).Replace('\','/')
    $delta=@(git --no-optional-locks -C $root diff --no-ext-diff --no-textconv --no-color --unified=0 380f8a1a 57ca09e67 -- $path)
    if ($LASTEXITCODE) {throw "Cannot inspect owner migration: $path"}
    $changes=@(); $h=$null
    foreach ($line in $delta) {
        if ($line -cmatch '^@@ -\d+(?:,\d+)? \+(\d+)(?:,(\d+))? @@') {
            $n=if($Matches[2] -eq '0'){[int]$Matches[1]}else{[int]$Matches[1]-1}
            $h=@{At=$n; Before=[Collections.Generic.List[string]]::new(); After=[Collections.Generic.List[string]]::new()}
            $changes+=,$h
        } elseif($h -and $line.StartsWith('+')) {$h.After.Add($line.Substring(1))}
        elseif($h -and $line.StartsWith('-')) {$h.Before.Add($line.Substring(1))}
    }
    $lines=[Collections.Generic.List[string]]::new([string[]]($source.Replace([string][char]13,'').Split([char]10)))
    for($k=$changes.Count-1;$k -ge 0;$k--) {
        $h=$changes[$k]
        for($j=0;$j -lt $h.After.Count;$j++) {
            if($lines[$h.At+$j] -cne $h.After[$j]) {throw "Owner migration changed: ${path}:$($h.At+$j+1)"}
        }
        $lines.RemoveRange($h.At,$h.After.Count); $lines.InsertRange($h.At,$h.Before)
    }
    $lines -join [char]10
}
# Check the bodies of out-of-file owners too, not only the new call sites.
function Confirm-Core([string]$root,$files,[string]$leaf,[string]$type) {
    $f=@($files | Where-Object Name -ceq $leaf); if($f.Count -ne 1){throw "Missing $leaf"}
    $path=[IO.Path]::GetRelativePath($root,$f[0].FullName).Replace('\','/')
    $pin=@(git --no-optional-locks -C $root show "57ca09e67:$path"); if($LASTEXITCODE){throw "Missing pinned $path"}
    $code=@(($pin -join [char]10),([IO.File]::ReadAllText($f[0].FullName).Replace([string][char]13,'')))
    $nodes=@(foreach($s in $code) {
        $t=[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($s)
        $m=@($t.GetRoot().DescendantNodes() | Where-Object {$_.Kind() -eq 'ClassDeclaration' -and $_.Identifier.Text -ceq $type})
        if($m.Count -ne 1){throw "Missing $type in $path"}; $m[0]
    })
    $old,$live=$nodes
    if($live.Parent.Kind() -ne 'NamespaceDeclaration' -or $live.Parent.Name.ToString() -cne 'EtgMultiplayer' -or
        $live.Parent.Members.Count -ne 1 -or $live.Modifiers.ToString() -cne 'internal sealed') {throw "Core placement: $type"}
    $delay=$live.Members[0]
    if ($delay.ToString() -cne 'private const float ChestCarryFloorPlanDelay = 1f;') {throw 'Floor plan delay drift'}
    $expected=$old.ToString().Replace("private sealed class $type","internal sealed class $type") -creplace '(?m)^    ',''
    $actual=$live.ToString().Remove($delay.FullSpan.Start-$live.SpanStart,$delay.FullSpan.Length)
    if($expected -cne $actual) {throw "Core implementation drift: $type"}
    $live
}
$planFile=Get-Item -LiteralPath (Join-Path $root 'src/World/EtgMultiplayerChestCarryFloorPlanCore.cs')
$plan=Confirm-Core $root @($planFile) $planFile.Name 'ChestCarryFloorPlanCore'

# The later seat extraction rebinds the exact historical logic through checked state
# and host ports. Reconstruct its old lexical view only after validating each port.
function Flat-F2($n) { $n.DescendantTokens().Text -join '' }
function Member-F2($t,$id) {
    $m=@($t.Members | Where-Object { $_.Identifier.Text -ceq $id -or $_.Declaration.Variables.Identifier.Text -ccontains $id })
    if($m.Count -ne 1){throw "Missing unique F2 member $id"}
    $m[0]
}
function Unit-F2($text) {
    $t=[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($text,$parse)
    if(@($t.GetDiagnostics()|Where-Object Severity -eq Error).Count){throw 'Invalid F2 C#5 source'}
    $t.GetRoot().Members[0]
}
function Project-Seats([string]$text,[string]$archive,$hostPlugin) {
    $ns=Unit-F2 $text
    $actual=Member-F2 $ns MineCartSeatCoordinator
    $old=Read-Plugin $archive
    $state=Member-F2 $hostPlugin MineCartSeatsState
    $oldState=Member-F2 $old MineCartSeatsState
    $port=Member-F2 $hostPlugin MineCartSeatPort
    if($actual.Modifiers.ToString() -cne 'internal sealed' -or $ns.Members.Count -ne 1 -or
       $state.Modifiers.ToString() -cne 'private sealed' -or (Flat-F2 $state.BaseList) -cne ':IMineCartSeatState' -or
       $port.Modifiers.ToString() -cne 'internal' -or
       (Flat-F2 (Member-F2 $state Coordinator)) -cne 'internalreadonlyEtgMultiplayer.MineCartSeatCoordinatorCoordinator;' -or
       (Flat-F2 (Member-F2 $state MineCartSeatsState).Body) -cne '{Coordinator=newEtgMultiplayer.MineCartSeatCoordinator(this);}' -or
       (Flat-F2 (Member-F2 $actual state)) -cne 'privatereadonlyIMineCartSeatStatestate;' -or
       (Flat-F2 (Member-F2 $actual MineCartSeatCoordinator).Body) -cne '{this.state=state;}' -or
       (Flat-F2 (Member-F2 $port owner)) -cne 'privatereadonlyEtgMultiplayerPluginowner;' -or
       (Flat-F2 (Member-F2 $port MineCartSeatPort).Body) -cne '{this.owner=owner;}') { throw 'Seat ownership changed' }
    foreach($n in 'mineCartSeatsState','cartSeatManagedList','CachedMineCartHandle') {
        if((Flat-F2 (Member-F2 $hostPlugin $n)) -cne (Flat-F2 (Member-F2 $old $n))){throw "Seat host $n changed"}
    }
    $portCtor='newEtgMultiplayer.EtgMultiplayerPlugin.MineCartSeatPort(this)'
    $routes=@{
        MineCartCrushSource='privateconststringMineCartCrushSource=EtgMultiplayer.MineCartSeatCoordinator.MineCartCrushSource;'
        SessionPlayerCount="privateintSessionPlayerCount(){returnEtgMultiplayer.MineCartSeatCoordinator.SessionPlayerCount($portCtor);}"
        LocalCartCrushDamage='privateboolLocalCartCrushDamage(HealthHaverhealth){returnEtgMultiplayer.MineCartSeatCoordinator.LocalCartCrushDamage(health);}'
        TickMineCartSeats="privatevoidTickMineCartSeats(){mineCartSeatsState.Coordinator.TickMineCartSeats($portCtor);}"
        ClearMineCartSeats="privatevoidClearMineCartSeats(){mineCartSeatsState.Coordinator.ClearMineCartSeats($portCtor);}"
    }
    foreach($n in $routes.Keys){ if((Flat-F2 (Member-F2 $hostPlugin $n)) -cne $routes[$n]){throw "Seat route $n"} }
    $bodyBindings=@{
        IsClient='{get{returnowner.IsClient;}}'; RemoteCount='{get{returnowner.remotePlayers.Count;}}'
        Managed='{get{returnowner.cartSeatManagedList;}}'; DriftSince='{get{returnowner.cartSeatDriftSince;}}'
        CountAssigned='{returnowner.CountAssigned();}'; ScanAllowed='{returnowner.EnvironmentScanAllowed();}'
        ExpectNativeStart='{owner.cartSeatPendingStaticStart.Add(id);}'; HasRiderEntry='{returnowner.cartRiders.ContainsKey(key);}'
        Keyed='{returnIsMineCartKeyed(cart);}'; Key='{returnMineCartKey(cart);}'
        Track='{FreezeCartIdentity(cart,key,path);owner.RegisterKeyedCart(cart,key);}'
        Warp='{owner.StaticWarpCartToStart(mover,cart);}'; PublishWarp='{owner.RecordAndBroadcastHostEmptyCartState(key,MineCartEmptyModeWarped,start);}'
        CanCartLog='{returnowner.CanMineCartLog(channel);}'; CartLog='{owner.MineCartLog(channel,message);}'
        LogBoth='{owner.LogBoth(message);}'; Finite='{returnEtgMultiplayerPlugin.IsFinite(value);}'
    }
    foreach($n in $bodyBindings.Keys){
        $m=Member-F2 $port $n
        $node=if($m.Body){$m.Body}else{$m.AccessorList}
        if((Flat-F2 $node) -cne $bodyBindings[$n]){throw "Seat port binding $n"}
    }
    $cached=@($port.Members|Where-Object {$_.Identifier.Text -ceq 'CachedCart'})
    if($cached.Count -ne 2 -or (Flat-F2 $cached[0].Body) -cne '{MineCartHandlehandle=owner.CachedMineCartHandle(key);mover=handle!=null?handle.mover:null;returnhandle!=null?handle.cart:null;}' -or
       (Flat-F2 $cached[1].Body) -cne '{MineCartHandlehandle=owner.CachedMineCartHandle(key);returnhandle!=null?handle.cart:null;}' -or $port.Members.Count -ne ($bodyBindings.Count+5)){throw 'Seat cached handle bridge'}
    $remote=Flat-F2 (Member-F2 $port RemoteNear).Body
    if(!$remote.StartsWith('{foreach(KeyValuePair<int,Peer>pairinowner.remotePlayers)',[StringComparison]::Ordinal)){throw 'Seat remote roster bridge'}
    $getFields=@($state.Members | Where-Object { $_.Kind() -eq 'FieldDeclaration' -and $_.Declaration.Variables[0].Identifier.Text -cne 'Coordinator' })
    if((($getFields|ForEach-Object {Flat-F2 $_})-join '|') -cne (($oldState.Members|ForEach-Object {Flat-F2 $_})-join '|')){throw 'Seat state census declarations'}
    $getterMap=@{}
    foreach($m in $state.Members | Where-Object {$_.Kind() -eq 'PropertyDeclaration'}){
        $n=$m.Identifier.Text
        $a=Flat-F2 $m.AccessorList
        if(!$m.ExplicitInterfaceSpecifier -or $m.ExplicitInterfaceSpecifier.Name.ToString() -cne 'IMineCartSeatState' -or
           $a -cnotmatch '^\{get\{return(\w+);\}(?:set\{\1=value;\})?\}$' -or !(Fields $oldState).ContainsKey($Matches[1])){throw "Seat state property $n"}
        $getterMap[$n]=$Matches[1]
    }
    if($getterMap.Count -ne 25 -or $state.Members.Count -ne ($getFields.Count+$getterMap.Count+2)){throw 'Seat holder inventory'}
    $rename=[ordered]@{
        'EtgMultiplayerPlugin.MineCartSeatPort.Finite'='IsFinite';'port.RemoteCount'='remotePlayers.Count'
        'port.IsClient'='IsClient';'port.CountAssigned'='CountAssigned';'port.ScanAllowed'='EnvironmentScanAllowed'
        'port.Managed'='cartSeatManagedList';'port.DriftSince'='cartSeatDriftSince'
        'port.ExpectNativeStart'='cartSeatPendingStaticStart.Add';'port.HasRiderEntry'='cartRiders.ContainsKey'
        'port.Keyed'='IsMineCartKeyed';'port.Key'='MineCartKey';'port.Warp'='StaticWarpCartToStart'
        'port.CanCartLog'='CanMineCartLog';'port.CartLog'='MineCartLog';'port.LogBoth'='LogBoth'
    }
    $special=[ordered]@{
        'port.Track(cart,key,mover.Path);'='FreezeCartIdentity(cart,key,mover.Path);RegisterKeyedCart(cart,key);'
        'port.Track(cart,createdKey,baseMover.Path);'='FreezeCartIdentity(cart,createdKey,baseMover.Path);RegisterKeyedCart(cart,createdKey);'
        'port.PublishWarp(key,start);'='RecordAndBroadcastHostEmptyCartState(key,MineCartEmptyModeWarped,start);'
        'PathMovermover;if(port.CachedCart(frozen[i],outmover)==null||mover==null||mover.Path==null)'='MineCartHandlehandle=CachedMineCartHandle(frozen[i]);if(handle==null||handle.mover==null||handle.mover.Path==null)'
        'intstart=mover.PathStartNode;starts.Add(start);cells.Add(start>=0&&start<mover.Path.nodes.Count?mover.Path.nodes[start].position:IntVector2.NegOne);'='intstart=handle.mover.PathStartNode;starts.Add(start);cells.Add(start>=0&&start<handle.mover.Path.nodes.Count?handle.mover.Path.nodes[start].position:IntVector2.NegOne);'
        'PathMoverbaseMover;MineCartControllerbaseCart=port.CachedCart(natives[baseIndex],outbaseMover);if(baseCart==null||baseMover==null||baseMover.Path==null)'='MineCartHandlebaseHandle=CachedMineCartHandle(natives[baseIndex]);if(baseHandle==null||baseHandle.mover==null||baseHandle.mover.Path==null)'
        'SerializedPathpath=baseMover.Path;'='PathMoverbaseMover=baseHandle.mover;SerializedPathpath=baseMover.Path;'
        'baseCart.transform.position'='baseHandle.cart.transform.position'
        'MineCartControllercart=port.CachedCart(natives[i]);if(cart!=null&&cart.specRigidbody!=null)state.Bodies.Add(cart.specRigidbody);'='MineCartHandlehandle=CachedMineCartHandle(natives[i]);if(handle!=null&&handle.cart!=null&&handle.cart.specRigidbody!=null)mineCartSeatsState.cartSeatBodies.Add(handle.cart.specRigidbody);'
        'MineCartControllercart=port.CachedCart(extras[i]);if(cart!=null&&cart.specRigidbody!=null)state.Bodies.Add(cart.specRigidbody);'='MineCartHandlehandle=CachedMineCartHandle(extras[i]);if(handle!=null&&handle.cart!=null&&handle.cart.specRigidbody!=null)mineCartSeatsState.cartSeatBodies.Add(handle.cart.specRigidbody);'
        'returnport.RemoteNear(startPos,radiusSq);'=$remote.Substring(1,$remote.Length-2).Replace('owner.remotePlayers','remotePlayers')
        'PathMovermover;MineCartControllercart=port.CachedCart(key,outmover);'='MineCartHandlehandle=CachedMineCartHandle(key);if(handle==null)continue;MineCartControllercart=handle.cart;PathMovermover=handle.mover;'
        'port.CachedCart(natives[i])'='CachedMineCartHandle(natives[i])'
        'port.CachedCart(extras[i])'='CachedMineCartHandle(extras[i])'
    }
    $skip='MineCartSeatsState','mineCartSeatsState','cartSeatManagedList','CachedMineCartHandle'
    $original=@($old.Members|Where-Object{ $_.Identifier.Text -cnotin $skip -and @($_.Declaration.Variables.Identifier.Text | Where-Object {$_ -cin $skip}).Count -eq 0 })
    if($actual.Members.Count -ne ($original.Count+2)){throw 'Seat service member inventory'}
    foreach($m in $original){
        $n=$m.Identifier.Text
        if(!$n){$n=$m.Declaration.Variables[0].Identifier.Text}
        $got=Flat-F2 (Member-F2 $actual $n)
        $want=Flat-F2 $m
        if($n -ceq 'MineCartCrushSource'){$got=$got.Replace('internalconst','privateconst')}
        if($n -cin 'SessionPlayerCount','LocalCartCrushDamage'){$got=$got.Replace('internalstatic','private')}
        if($n -cin 'TickMineCartSeats','ClearMineCartSeats'){$got=$got.Replace('internalvoid','privatevoid')}
        foreach($k in $special.Keys){$got=$got.Replace($k,$special[$k])}
        foreach($k in $rename.Keys){$got=$got.Replace($k,$rename[$k])}
        foreach($k in ($getterMap.Keys|Sort-Object Length -Descending)){$got=$got.Replace("state.$k","mineCartSeatsState."+$getterMap[$k])}
        $got=$got.Replace('EtgMultiplayerPlugin.MineCartSeatPortport,','').Replace('EtgMultiplayerPlugin.MineCartSeatPortport','').Replace('(port,','(').Replace('(port)','()')
        if($got -cne $want){throw "Seat logic differs: $n"}
    }
    # Build the runtime probe from the verified live fields and relocated clear,
    # not the archive. The archive supplies trivia only to the older inverse-hunk check.
    $clear=(Member-F2 $actual 'ClearMineCartSeats').Body.ToString().Replace('port.Managed','cartSeatManagedList')
    foreach($k in ($getterMap.Keys|Sort-Object Length -Descending)){$clear=$clear.Replace("state.$k","mineCartSeatsState."+$getterMap[$k])}
    $script:runtimeSeats=Read-Plugin ("namespace EtgMultiplayer {partial class EtgMultiplayerPlugin {private sealed class MineCartSeatsState {" +
       (($getFields|ForEach-Object ToString) -join [char]10) + "}" + (Member-F2 $hostPlugin cartSeatManagedList).ToString() +
       "private void ClearMineCartSeats()" + $clear + "}}")
    $archive
}
function Remove-LaterF2Host([string]$text,[string]$name,$immutablePlugin) {
    $hostNode=Read-Plugin $text
    $remove=@()
    if($name -ceq 'EtgMultiplayerMineCart') {
        $remove='MineCartSeatsState','mineCartSeatsState','cartSeatManagedList','CachedMineCartHandle','MineCartSeatPort',
            'MineCartCrushSource','SessionPlayerCount','LocalCartCrushDamage','TickMineCartSeats','ClearMineCartSeats'
    } elseif($name -ceq 'EtgMultiplayerShrines'){
        $first=(Member-F2 $hostNode PendingLocalShrineCapacity).SpanStart
        $last=(Member-F2 $hostNode ShrineTransactionPort).Span.End
        $types='ShrineTransactionsTailState','ShrineLease','ShrineAcceptedState','ShrineDeliveryTarget','ShrineDelivery',
            'ShrineAuthorityTransaction','ShrineNativeInvocation','ShrineConversationStep','ShrineConversationIterator','ShrineTransactionPort'
        $added=@($hostNode.Members|Where-Object { $_.SpanStart -ge $first -and $_.Span.End -le $last })
        $setup=@('privateconstintPendingLocalShrineCapacity=64;',
            'privateconstfloatShrinePoseMaxAge=1.5f;', 'privateconstintShrineDeliverySendsPerTick=4;',
            'privateconstintShrineDeliveryScanBudget=128;',
            'privatestaticreadonlyFieldInfoAdvancedTotalUseCountField=AccessTools.Field(typeof(AdvancedShrineController),"m_totalUseCount");',
            'privatestaticreadonlyFieldInfoChallengeParentRoomField=AccessTools.Field(typeof(ChallengeShrineController),"m_parentRoom");')
        $tail=Member-F2 $hostNode ShrineTransactionsTailState
        if($tail.Modifiers.ToString() -cne 'internal sealed' -or
           (Flat-F2 (Member-F2 $tail Coordinator)) -cne 'internalreadonlyglobal::EtgMultiplayer.ShrineTransactionCoordinatorCoordinator=newglobal::EtgMultiplayer.ShrineTransactionCoordinator();'){throw 'Shrine transaction coordinator ownership'}
        foreach($m in $added) {
            if($m.Identifier.Text -cin $types){continue}
            $flat=Flat-F2 $m
            if($flat -cin $setup){continue}
            if($flat -ceq 'privatereadonlyShrineTransactionsTailStateshrineTransactionsTail=newShrineTransactionsTailState();'){continue}
            if($m.Kind() -notin 'PropertyDeclaration','MethodDeclaration' -or $flat -cnotmatch 'ShrineTransactionCoordinator\.|shrineTransactionsTail\.Coordinator\.') {throw 'New shrine declaration is not a transaction bridge'}
        }
        $text=$text.Remove($first,$last-$first)
        foreach($n in 'ShrineDispatchManager','PendingShrineInteraction','ShrineReplayEntry') {
            if((Member-F2 $hostNode $n).Modifiers.ToString() -cne 'internal sealed'){throw "Unexpected shrine visibility $n"}
            $text=$text.Replace("internal sealed class $n","private sealed class $n")
        }
    }
    if($remove.Count) {
        foreach($m in (@($remove|ForEach-Object {Member-F2 $hostNode $_})|Sort-Object SpanStart -Descending)){
            $text=$text.Remove($m.SpanStart,$m.Span.Length)
        }
    }
    if((Flat-F2 (Read-Plugin $text)) -cne (Flat-F2 $immutablePlugin)){throw "Unmapped host logic: $name"}
    $text
}
$files = 'EtgMultiplayerMineCart','MineCartSeats','EtgMultiplayerDoorLock','EtgMultiplayerShrines','EtgMultiplayerChestCarry'
$counts = 61,25,38,19,18
$base = @()
$current = @()
$net = 0
for ($i = 0; $i -lt $files.Length; $i++) {
    $path = "src/World/$($files[$i]).cs"
    $old = git -C $root show "$($Revision):$path"
    if ($LASTEXITCODE) { throw "Missing $Revision $path" }
    $a = Read-Plugin ($old -join [char]10)
    $file=Join-Path $root $path
    $src=[IO.File]::ReadAllText($file).Replace([string][char]13,'')
    $live=Read-Plugin $src
    $prior=$src
    if($files[$i] -cin 'EtgMultiplayerMineCart','MineCartSeats','EtgMultiplayerShrines') {
        $frozen = @(git --no-optional-locks --no-lazy-fetch -C $root show "482c1432b:$path")
        if($LASTEXITCODE){throw "Missing pre-W20 source $path"}
        $archive=$frozen -join [char]10
        if($files[$i] -ceq 'MineCartSeats') {
            $hostFile=Join-Path $root 'src/World/EtgMultiplayerMineCart.cs'
            $originalHost=Read-Plugin ([IO.File]::ReadAllText($hostFile))
            $prior=Project-Seats $src $archive $originalHost
            $live=$runtimeSeats
        } else {
            $live=Read-Plugin (Remove-LaterF2Host $src $files[$i] (Read-Plugin $archive))
            $prior=$archive
        }
    }
    if($files[$i] -ceq 'EtgMultiplayerChestCarry') {
        # Restore only the moved constant, including its live comment, before replaying the older pinned hunks.
        $anchor='        private const float ChestCarryReannounceDelay = 0.5f;'
        if([regex]::Matches($prior,[regex]::Escape($anchor)).Count -ne 1){throw 'Floor plan constant anchor'}
        $prior=$prior.Replace($anchor, $plan.Members[0].ToFullString()+$anchor)
    }
    $b=Read-Plugin (Project-PriorOwners $root $file $prior)
    $base += $a
    $current += $live
    $type = ($files[$i] -replace '^EtgMultiplayer','') + 'State'
    $ref = [char]::ToLowerInvariant($type[0]).ToString() + $type.Substring(1)
    $nested = @($b.Members | Where-Object { $_.Kind() -eq 'ClassDeclaration' -and $_.Identifier.Text -ceq $type })
    $before = Fields $a
    $after = Fields $b
    if ($nested.Count -ne 1 -or $nested[0].Modifiers.ToString() -cne 'private sealed' -or
        $after[$ref] -cne "True $type new $type()" -or !$b.ToString().Contains("private readonly $type $ref = new $type();")) {
        throw "Invalid container: $path"
    }
    $inner = Fields $nested[0]
    if ($inner.Count -ne $counts[$i] -or $after.Count + $inner.Count -ne $before.Count + 1) { throw "Count $path" }
    foreach ($name in $before.Keys) {
        if ($inner.ContainsKey($name)) { $sig = $inner[$name] } else { $sig = $after[$name] }
        if ($before[$name] -cne $sig) { throw "Changed declaration or initializer: $name" }
    }
    $oldLogic = (Logic $a '') -join [char]10
    $newLogic = (Logic $b $type) -join [char]10
    if ($oldLogic -cne $newLogic.Replace("$ref.",'')) { throw "Changed logic: $path" }
    foreach ($name in $inner.Keys) {
        if (($newLogic -creplace '//[^\n]*','') -cmatch ('(?<!' + $ref + '\.)\b' + $name + '\b')) { throw "Unqualified: $name" }
    }
    $net += $before.Count - $after.Count
    "$type fields $($before.Count) -> $($after.Count), moved=$($inner.Count)"
}

# Compile real session/door/seat resets, duplicate observations, transaction IDs and floor-load branches.
$fixture = @'
using System;
using System.Collections.Generic;
namespace F2FixtureScope {
// FLOOR_PLAN
namespace UnityEngine { public class Object {} }
class Vector2 {} class SerializedPath {} class Dungeon {} class RoomHandler {}
class SpeculativeRigidbody {} class IntVector2 {} class DungeonDoorController {}
class GameObject {} class InteractableLock {} class CheckpointNativeContext {}
class MineCartController { public int GetInstanceID() { return 3; } }
class GameManager { public static bool HasInstance; public static GameManager Instance; public object PrimaryPlayer; }
class ChestTeleporterItem { public object LastOwner; }
class CachedChestData {} class NpcPersonalChestData : CachedChestData {}
class ChestCarryWire { public class Record {} }
class Time { public const float unscaledTime = 12f; }
public class F2Fixture {
    class MineCartHandle {} class EmptyCartAuthState {} class PendingDoorLockRequest {}
    class PendingDoorLockState {} class PendingDoorLockApply {}
    bool IsClient = true;
    int hostFloorCounter = 3;
    List<CachedChestData> ChestCarryChestos(ChestTeleporterItem item) { return null; }
    bool LocalHasDoubleTeleporters(object o) { return false; }
    void RegisterHostLocalCarry(object i, object s, bool b) {}
    void ReleaseLocalCartRole(object p) {}
    // PRODUCT
    public string Run() {
        var cart = new MineCartController();
        var trace = new List<object> { M.cartSavedKnockbackMultiplier, D.ratLairSpecialKeyItemId, D.doorSnapshotFloor };
        for (int i = 0; i < 2; i++) {
            cartRestateCalls[3] = 6;
            trace.Add(CartRestateCallDelta(1, cart));
            trace.Add(CartRestateCallDelta(1, cart));
            T.cartSeatRidden.Add(2);
            T.cartSeatPlayers = 3;
            D.doorSnapshotFloor = 9;
            D.doorStateOrder.Add(4);
            ClearMineCartState();
            ClearDoorLockState();
            trace.Add(T.cartSeatRidden.Count);
            trace.Add(T.cartSeatPlayers);
            trace.Add(D.doorStateOrder.Count);
            trace.Add(D.doorSnapshotFloor);
            trace.Add(NextShrineTxn());
            OnChestCarryFloorLoaded(null);
            trace.Add(C.chestCarryReannouncePending);
            trace.Add(C.chestCarryReannounceAt);
        }
        return string.Join("|", trace);
    }
}
}
'@
$selected = 'ClearMineCartState','ClearMineCartSeats','ClearDoorLockState','CartRestateCallDelta','NextShrineTxn','OnChestCarryFloorLoaded'
$otherFields = 'MineCartRoleNone','ChestCarryReannounceDelay','ChestCarryFloorPlanDelay','cartInstanceInitialKey','cartInstanceInitialPath','cartSeatManagedList','cartRiders','cartDrivers','cartPoseStep','cartRestateFrame','cartRestateCount','cartRestateCalls','cartRestateBails','cartRestateLastFrame','mineCartHandles','mineCartMissAt','cartSeatPendingStaticStart','cartSeatDriftSince','ratRefundPendingById','pendingDoorStates','doorStateById','doorObjectById','applyingDoorState','chestCarryFloor','chestCarryPlanAt','chestCarryScratch'
function Probe($plugins, $label) {
    $members = foreach ($p in $plugins) {
        foreach ($m in $p.Members) {
            if ($m.Kind() -eq 'MethodDeclaration' -and $m.Identifier.Text -cin $selected) { $m.ToString() }
            if ($m.Kind() -eq 'FieldDeclaration' -and $m.Declaration.Variables[0].Identifier.ValueText -cin $otherFields) { $m.ToString() }
        }
    }
    if ($label -eq 'After') {
        foreach ($p in $plugins) {
            foreach ($m in $p.Members) {
                if ($m.Identifier.Text -ceq 'DoorStateApplyScopeCore' -or
                    ($m.Kind() -eq 'FieldDeclaration' -and $m.Declaration.Variables[0].Identifier.Text -cin 'doorStateApplyScope','chestCarryFloorPlan')) { $members += $m.ToString() }
            }
        }
    }
    $source = $fixture.Replace('F2Fixture',"F2$label")
    if($label -eq 'After') { $source=$source.Replace('// FLOOR_PLAN',$plan.ToString()) }
    $prefix = 'M.','T.','D.','S.','C.'
    for ($i = 0; $i -lt 5; $i++) {
        $type = ($files[$i] -replace '^EtgMultiplayer','') + 'State'
        $ref = [char]::ToLowerInvariant($type[0]).ToString() + $type.Substring(1)
        $state = $current[$i].Members | Where-Object { $_.Kind() -eq 'ClassDeclaration' -and $_.Identifier.Text -ceq $type }
        if ($label -eq 'After') {
            $members += $state.ToString()
            $members += "private readonly $type $ref = new $type();"
            $source = $source.Replace($prefix[$i],"$ref.")
        } else {
            $names = Fields $state
            foreach ($f in $plugins[$i].Members) {
                if ($f.Kind() -ne 'FieldDeclaration') { continue }
                foreach ($v in $f.Declaration.Variables) {
                    if ($names.ContainsKey($v.Identifier.Text)) { $members += "private $($f.Declaration.Type) $v;" }
                }
            }
            $source = $source.Replace($prefix[$i],'')
        }
    }
    $code = $source.Replace('// PRODUCT', ($members -join [char]10))
    Add-Type -TypeDefinition $code -CompilerOptions '/langversion:5','/nowarn:0649,0169,0414'
    (New-Object "F2${label}Scope.F2$label").Run()
}
$left = Probe $base Before
$right = Probe $current After
if (!$left -or $left -cne $right -or $net -ne 156) { throw "Differential failed: $left vs $right" }
"PASS net=$net; C#5 offline trace=$right"
