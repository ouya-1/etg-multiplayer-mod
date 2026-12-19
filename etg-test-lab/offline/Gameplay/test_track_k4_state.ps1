#requires -Version 7.0
using namespace Microsoft.CodeAnalysis.CSharp
using namespace Microsoft.CodeAnalysis.CSharp.Syntax
# K4: compare each variable and all non-field members to the pinned pre-move version.
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
. (Join-Path $root 'tools/test_input_index.ps1')
# Only the working tree follows file moves. Keep each git show path pinned.
$currentPaths = @(Get-EtgmSourceFile (Join-Path $root 'src') | ForEach-Object FullName)
function Resolve-CurrentSource([string]$leaf) {
    $found = @($currentPaths.Where({ [StringComparer]::OrdinalIgnoreCase.Equals([IO.Path]::GetFileName($_), $leaf) }))
    if ($found.Count -ne 1) { throw "Expected one src file named $leaf; found $($found.Count): $found" }
    $found[0]
}
$base = '2a55d21aa55f4b049a7e81e5c6512f64089b104d'
$options = [CSharpParseOptions]::Default.WithLanguageVersion([LanguageVersion]::CSharp5)
$expected = [ordered]@{
    StatueEye = 'statueEyeViews statueEyeIds statueEyeAt statueEyeSequence statueEyeSent statueEyeDrawn statueEyeReceived'
    CrestState = 'crestDoorTerminals crestDoorSequence crestDoorResetSerial crestDoorClock crestDoorPublishAt crestDoorCursor'
    PredatorLockOn = 'predatorLockOnFrames predatorLockOnTargets predatorLockOnFailures predatorLockOnLastFailureLog'
    GlitchBeholster = 'glitchBeholsterBodies glitchBeholsterRooms glitchBeholsterFailures glitchBeholsterLogged'
    Meters = 'meterSlotsScratch meterCollectFailed meterUpdates meterVfxMissing meterPresentFrames meterPresentSlots'
    StatueTrail = 'statueTrailIds statueTrailAt statueTrailSent statueTrailDrawn statueTrailReceived statueTrailEpoch'
    MineFlayerTrailCapture = 'mineFlayerTrailOwners mineFlayerTrailRemoved mineFlayerTrailGeneration mineFlayerTrailRoutine mineFlayerTrailErrors'
    Fireplace = 'fireplaceTerminals fireplaceClock fireplacePublishAt fireplaceCursor fireplaceSequence'
    TrailsGoopCollisionFx = 'clientBeamGoopFloor clientBeamGoopLastSentAt clientBeamGoopScratchBones clientGoopDoerFloor clientGoopDoerSentEnemies'
    InstantSlow = 'instantSlowHighest instantSlowDeliveries deferredInstantSlow instantSlowSequence'
    PlayerCigarette = 'cigaretteRemovals cigaretteReceiptNext cigarettePackets cigaretteSplit cigaretteInstance cigaretteSequence cigaretteNextSample cigaretteSampling'
    PlayerCosmic = 'playerCosmicViews playerCosmicLast playerCosmicSequence playerCosmicNextSend'
    ChallengePlaceables = 'challengePlaceables nextChallengePlaceable challengePlaceableSequence challengePlaceableSendScratch'
}
function Plugin([string]$src, [string]$className = 'EtgMultiplayerPlugin') {
    $tree = [CSharpSyntaxTree]::ParseText($src,$options)
    $errors = @($tree.GetDiagnostics() | Where-Object Severity -eq Error)
    if ($errors.Count) { throw ($errors -join '; ') }
    $hits = @($tree.GetRoot().DescendantNodes() | Where-Object {
        $_ -is [ClassDeclarationSyntax] -and $_.Identifier.Text -ceq $className
    })
    if ($hits.Count -ne 1) { throw "Class count for ${className}: $($hits.Count)" }
    $hits[0]
}
function InstanceField($m) {
    $m -is [FieldDeclarationSyntax] -and $m.Modifiers.ToString() -notmatch '\b(static|const)\b'
}
function Fields($node) {
    $map = [ordered]@{}
    foreach ($m in $node.Members) {
        if (!(InstanceField $m)) { continue }
        foreach ($v in $m.Declaration.Variables) {
            $map.Add($v.Identifier.Text, ("$($m.Modifiers) $($m.Declaration.Type) $v" -replace '\s+',' '))
        }
    }
    $map
}
function OtherMembers($node) {
    foreach ($m in $node.Members) {
        if ((InstanceField $m) -or ($m -is [ClassDeclarationSyntax] -and $m.Identifier.Text -ceq $type)) { continue }
        $m.ToString()
    }
}
# Bind each later extraction at its independently committed boundary. Keep the original
# pre-K4 member comparison as a separate historical link; never compile its reset as live code.
function FrozenText([string]$rev,[string]$relative) {
    $lines = git --no-lazy-fetch --no-optional-locks -C $root show ("${rev}:$relative")
    if ($LASTEXITCODE) { throw "Missing extraction reference $rev $relative" }
    $lines -join [char]10
}
function MemberId($m) {
    if ($m -is [FieldDeclarationSyntax]) { return $m.Declaration.Variables[0].Identifier.ValueText }
    $m.Identifier.ValueText
}
function OneMember($node,[string]$id) {
    $hits=@($node.Members.Where({ (MemberId $_) -ceq $id }))
    if ($hits.Count -ne 1) { throw "$($node.Identifier): $id count $($hits.Count)" }
    $hits[0]
}
function Tokens($node) { $node.DescendantTokens().Text -join [char]31 }
function HostSlice([string]$source,[string]$start,[string]$stop) {
    $node=Plugin $source
    $first=OneMember $node $start
    $end=if ($stop) { (OneMember $node $stop).SpanStart } else { $node.CloseBraceToken.SpanStart }
    $s=$source.Substring($first.SpanStart,$end-$first.SpanStart)
    Plugin ('namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {'+[char]10+$s+[char]10+'}}')
}
$extractions=@{
    Meters=@('bab246541','EtgMultiplayerHealthEffects.cs','meterTable','','PlayerMeterPresentation')
    StatueTrail=@('482c1432b','EtgMultiplayerOldKingPresentation.cs','StatueTrailOwner','StatueEyeOwner','StatueTrailFlow')
    MineFlayerTrailCapture=@('6264553fa','EtgMultiplayerHelicopterSnow.cs','MineFlayerTrailOwner','','MineFlayerTrailCaptureLoop')
    PlayerCosmic=@('6264553fa','EtgMultiplayerGhostEquipment.cs','MsgPlayerCosmic','','PlayerCosmicReplication')
}
function LiveExtraction([string]$name,[string]$domain) {
    $spec=$extractions[$name];$ref=$spec[0];$hostPath=Resolve-CurrentSource $spec[1]
    $domainPath=Resolve-CurrentSource ("EtgMultiplayer"+$name+'.cs')
    $hp=[IO.Path]::GetRelativePath($root,$hostPath).Replace('\','/')
    $dp=[IO.Path]::GetRelativePath($root,$domainPath).Replace('\','/')
    $hostText=[IO.File]::ReadAllText($hostPath).Replace([string][char]13,'')
    $hostNode=HostSlice $hostText $spec[2] $spec[3]
    $acceptedHost=HostSlice (FrozenText $ref $hp) $spec[2] $spec[3]
    $domainNode=Plugin $domain $spec[4]
    $acceptedDomain=FrozenText $ref $dp
    # All domain members AND namespace/usings, plus every participating host member.
    if ((Tokens ([CSharpSyntaxTree]::ParseText($domain,$options).GetRoot())) -cne (Tokens ([CSharpSyntaxTree]::ParseText($acceptedDomain,$options).GetRoot()))) {
        throw "Extracted service drift: $name ($dp)"
    }
    if ((Tokens $hostNode) -cne (Tokens $acceptedHost)) { throw "Extracted binding drift: $name ($hp)" }
    $oldShape=FrozenText ($ref+'^') $dp
    if($name -ceq 'StatueTrail') {
        $tag='        // Statue-eye intro bindings;';$at=$oldShape.IndexOf($tag,[StringComparison]::Ordinal)
        if($at -lt 0 -or $at -ne $oldShape.LastIndexOf($tag,[StringComparison]::Ordinal)){throw 'Statue trail predecessor boundary'}
        $oldShape=$oldShape.Substring(0,$at)+[char]10+'}}'
    }
    [pscustomobject]@{HostNode=$hostNode;Service=$domainNode;Previous=$oldShape}
}
function LiveRuntime([string]$name,$binding) {
    $h=$binding.HostNode;$d=$binding.Service
    switch($name) {
        'Meters' { (OneMember $h 'ResetMeterSession').ToString() }
        'StatueTrail' {
            (OneMember $h 'ClearStatueTrailGlow').ToString()
            'private static class StatueTrailFlow {'
            foreach($id in 'Clear','RetireView') {
                $s=(OneMember $d $id).ToString()
                [regex]::Replace($s,'\b(Owner|View|Assembler|Tail|EtgMultiplayerPlugin)\b',{
                    param($m) @{'Owner'='StatueTrailOwner';'View'='StatueTrailView';'Assembler'='StatueTrailAssembler';'Tail'='StatueTrailTailState';'EtgMultiplayerPlugin'='TrackK4'}[$m.Value]
                })
            }
            '}'
        }
        'MineFlayerTrailCapture' {
            (OneMember $h 'ClearMineFlayerTrailCaptures').ToString()
            $port=OneMember $h 'MineFlayerTrailCapturePort'
            'private struct MineFlayerTrailCapturePort : MineFlayerTrailCaptureLoop.IPort<MineFlayerTrailCapture> {'
            foreach($id in 'owner','MineFlayerTrailCapturePort','Tail','Routine','Generation','Stop','ClearScratch','Publish') {
                (OneMember $port $id).ToString().Replace('EtgMultiplayerPlugin','TrackK4')
            }
            '}'
            (OneMember $h 'MineFlayerTrailCapture').ToString()
            'private static class MineFlayerTrailCaptureLoop {'
            foreach($id in 'Capture','Clear','End','NextSequence') { (OneMember $d $id).ToString() }
            $i=OneMember $d 'IPort';'internal interface IPort<T> {'
            foreach($id in 'Routine','Generation','Stop','ClearScratch','Publish') { (OneMember $i $id).ToString() }; '} }'
        }
        'PlayerCosmic' {
            (OneMember $h 'ClearPlayerCosmic').ToString()
            $port=OneMember $h 'PlayerCosmicPort'
            'private struct PlayerCosmicPort {'
            foreach($id in 'p','PlayerCosmicPort','State') { (OneMember $port $id).ToString().Replace('EtgMultiplayerPlugin','TrackK4') }
            '} private static class PlayerCosmicReplication {'
            (OneMember $d 'ClearPlayerCosmic').ToString().Replace('Port port','PlayerCosmicPort port')
            '}'
        }
    }
}
$methods = 'ClearStatueEyeGlow ClearStatueTrailGlow ClearCrestDoorStates ResetMeterSession ClearMineFlayerTrailCaptures ClearFireplaces ClearMasteryTrailGoopState ClearInstantSlow ClearPlayerCigaretteSlot ClearPlayerCigarette ClearPlayerCosmic ClearRoomChallengePlaceables'.Split(' ')
$before = $after = $total = 0
$parts = foreach ($name in $expected.Keys) {
    $path = "src/Gameplay/ItemsAndOther/EtgMultiplayer$name.cs"
    $oldText = git -C $root show "${base}:$path"
    if ($LASTEXITCODE) { throw "Missing baseline: $path" }
    $text = [IO.File]::ReadAllText((Resolve-CurrentSource "EtgMultiplayer$name.cs")).Replace([string][char]13,'')
    $old = Plugin ($oldText -join [char]10)
    $live=$null
    if ($extractions.ContainsKey($name)) {
        $live=LiveExtraction $name $text
        $text=$live.Previous
    }
    if ($name -ceq 'GlitchBeholster') {
        # W6-04 moved the same four counters and three methods to a namespace owner.
        # Compare all pinned method text except the exact bridge and live-view substitutions.
        $core = Plugin $text 'GlitchBeholsterVisuals'
        $adapter = Plugin ([IO.File]::ReadAllText((Resolve-CurrentSource 'EtgMultiplayerEnemyTransmogrify.cs')).Replace([string][char]13,''))
        $holder = @($adapter.Members.Where({ (InstanceField $_) -and $_.Declaration.Variables[0].Identifier.Text -ceq 'glitchBeholsterVisuals' }))
        $orig = Fields $old
        $inner = Fields $core
        if ($core.Parent -isnot [NamespaceDeclarationSyntax] -or $core.Modifiers.ToString() -cne 'internal sealed' -or
            $core.Members.Count -ne 8 -or $orig.Count -ne 4 -or ($inner.Keys -join ' ') -cne $expected[$name] -or
            $holder.Count -ne 1 -or $holder[0].ToString() -cne 'private readonly GlitchBeholsterVisuals glitchBeholsterVisuals = new GlitchBeholsterVisuals();') {
            throw 'GlitchBeholster standalone owner/holder'
        }
        foreach ($key in $orig.Keys) { if ($inner[$key] -cne $orig[$key]) { throw "Moved field: $key" } }
        $prior = $old.Members.Where({$_.Identifier.Text -ceq 'RestoreReplicaGlitchBeholsterVisuals'})[0].ToString()
        $where = $prior.IndexOf('            AIActor actor = state.actor;', [StringComparison]::Ordinal)
        $tail = $prior.IndexOf('            try', [StringComparison]::Ordinal)
        if ($where -lt 0 -or $tail -le $where) { throw 'GlitchBeholster pinned split' }
        $bridge = $adapter.Members.Where({$_.Identifier.Text -ceq 'RestoreReplicaGlitchBeholsterVisuals'})[0]
        $wantBridge = $prior.Substring(0,$where) + '            glitchBeholsterVisuals.Restore(state.actor, new GlitchBeholsterReplica(this, state));' + [char]10 + '        }'
        if ($bridge.ToString() -cne $wantBridge) { throw 'GlitchBeholster entry guards or forwarding' }
        $want = 'internal void Restore<T>(AIActor actor, T replica) where T : struct, IReplica' + [char]10 + '        {' + [char]10 + $prior.Substring($tail)
        $want = $want.Replace('ShouldApply(IsClient,','ShouldApply(replica.IsClient,').Replace('Skipped(state,','Skipped(replica,').Replace(
            'LogBoth(','replica.LogBoth(').Replace('state.wireId','replica.WireId').Replace('state.guid','replica.Guid')
        $skip = $old.Members.Where({$_.Identifier.Text -ceq 'NoteGlitchBeholsterSkipped'})[0].ToString().Replace(
            'NoteGlitchBeholsterSkipped(EnemyState state, string reason)','NoteGlitchBeholsterSkipped<T>(T replica, string reason) where T : struct, IReplica').Replace(
            'LogBoth(','replica.LogBoth(').Replace('(state == null ? 0 : state.wireId)','replica.WireId').Replace(
            'state == null || state.guid == null ? "-" : state.guid','replica.Guid == null ? "-" : replica.Guid')
        $pinnedRoom = $old.Members.Where({$_.Identifier.Text -ceq 'ReplicaRoomForGlitch'})[0].ToString()
        $actualMethods = @($core.Members.Where({$_ -is [MethodDeclarationSyntax]}) | ForEach-Object ToString)
        if (($actualMethods -join [char]10) -cne (@($want,$skip,$pinnedRoom) -join [char]10)) { throw 'Access or member drift: GlitchBeholster' }
        $view = $adapter.Members.Where({$_ -is [StructDeclarationSyntax] -and $_.Identifier.Text -ceq 'GlitchBeholsterReplica'})[0]
        $wantView = 'privatestructGlitchBeholsterReplica:GlitchBeholsterVisuals.IReplica{privatereadonlyEtgMultiplayerPluginplugin;privatereadonlyEnemyStatestate;' +
            'internalGlitchBeholsterReplica(EtgMultiplayerPluginplugin,EnemyStatestate){this.plugin=plugin;this.state=state;}' +
            'publicboolIsClient{get{returnplugin.IsClient;}}publicushortWireId{get{returnstate.wireId;}}publicstringGuid{get{returnstate.guid;}}publicvoidLogBoth(stringmessage){plugin.LogBoth(message);}}'
        if (($view.DescendantTokens().Text -join '') -cne $wantView) { throw 'GlitchBeholster live view' }
        $before += $orig.Count; $after += $holder.Count; $total += $inner.Count
        Write-Host "GlitchBeholster $($orig.Count) -> $($holder.Count), moved $($inner.Count) (standalone)"
        'private sealed class GlitchBeholsterVisuals {'
        $core.Members.Where({InstanceField $_}) | ForEach-Object ToString
        '}'
        $holder[0].ToString()
        continue
    }
    if ($name -ceq 'StatueEye') {
        # The two actual plugin regions now live beside Old King, not in either replay service.
        $hostText = [IO.File]::ReadAllText((Resolve-CurrentSource 'EtgMultiplayerOldKingPresentation.cs')).Replace([string][char]13,'')
        $hostPlugin = Plugin $hostText
        $start = @($hostPlugin.Members.Where({ $_ -is [ClassDeclarationSyntax] -and $_.Identifier.Text -ceq 'StatueTrailOwner' }))
        if ($start.Count -ne 1) { throw 'Missing or ambiguous statue owner in presentation host' }
        $trailText = "namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {" + [char]10 + $hostText.Substring($start[0].SpanStart)
        # Map qualified type syntax to the original usings, never string literals or method logic.
        $qualified = (Plugin $trailText).DescendantNodes().Where({
            $_ -is [QualifiedNameSyntax] -and
            (($_.Left.ToString() -ceq 'System.Collections.Generic' -and $_.Right -is [GenericNameSyntax]) -or
             ($_.Left.ToString() -ceq 'Dungeonator' -and $_.Right.ToString() -ceq 'RoomHandler'))
        }) | Sort-Object SpanStart -Descending
        foreach ($q in $qualified) { $trailText = $trailText.Remove($q.SpanStart,$q.Right.SpanStart-$q.SpanStart) }
        $tag = '        // Statue-eye intro bindings; keep diagnostic field owners and room/transport gates on the plugin.'
        $idx = $trailText.IndexOf($tag,[StringComparison]::Ordinal)
        if ($idx -lt 0 -or $idx -ne $trailText.LastIndexOf($tag,[StringComparison]::Ordinal)) { throw 'Unexpected W11-08 adapter boundary' }
        if ($name -ceq 'StatueTrail') {
            $text = $trailText.Substring(0,$idx) + "    }`n}`n"
        } else {
            $helper = Plugin $text 'StatueEyeVisualReplay'
            if ($helper.Modifiers.ToString() -cne 'internal static' -or $helper.Members.Count -ne 3 -or
                $helper.Parent -isnot [NamespaceDeclarationSyntax] -or $helper.Parent.Name.ToString() -cne 'EtgMultiplayer') { throw 'Statue eye helper shape' }
            $adapter = $trailText.Substring($idx+$tag.Length+1)
            $text = "namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {`n" + $adapter
            # Inline the real helper bodies back into their adapters so the original full
            # method/field comparison below still checks every draw, sample and destroy.
            $sample = $helper.Members[0]
            $draw = $helper.Members[1]
            $retire = $helper.Members[2]
            if ($sample.Identifier.Text -cne 'Sample' -or $draw.Identifier.Text -cne 'Draw' -or $retire.Identifier.Text -cne 'Retire' -or
                $sample.Body.Statements[-1].ToString() -cne 'return sprites;' -or
                $retire.Body.Statements.Count -ne 1 -or $retire.Body.Statements[0].ToString() -cne 'foreach (tk2dSprite sprite in sprites.Values) destroySprite(sprite);') { throw 'Statue eye helpers' }
            $body = $sample.Body.ToFullString().Trim().Split([char]10)
            $sampling = ($body[1..($body.Length-3)] -join [char]10).Replace('EndReplayFor) return null;','EndReplayFor) return;')
            $body = $draw.Body.ToFullString().Trim().Split([char]10)
            $drawing = ($body[1..($body.Length-2)] -join [char]10)
            foreach ($binding in @(@('!valid','!template.valid'),@('collections','template.collections'),@('source.','template.source.'),@('sprites.','view.sprites.'),@('sprites[','view.sprites['),@('meshes','view.meshes'),@('createsCollider(','ChargeCreatesCollider('),@('destroySprite(','DestroyChargeSprite('))) {
                $drawing=$drawing.Replace($binding[0],$binding[1])
            }
            $text=$text.Replace('internal sealed class StatueEyeOwner','private sealed class StatueEyeOwner').Replace(
                "            List<BeholsterChargeWire.Sprite> sprites = StatueEyeVisualReplay.Sample(owner, now);`n            if (sprites == null) return;",$sampling).Replace(
                "            StatueEyeVisualReplay.Draw(id, frame, template.valid, template.source, template.collections,`n                view.sprites, view.meshes, ChargeCreatesCollider, DestroyChargeSprite);",$drawing).Replace(
                'StatueEyeVisualReplay.Retire(view.sprites, DestroyChargeSprite);','foreach (tk2dSprite sprite in view.sprites.Values) DestroyChargeSprite(sprite);')
        }
    }
    $new = Plugin $text
    $type = $name + 'TailState'
    $field = $type.Substring(0,1).ToLowerInvariant() + $type.Substring(1)
    $boxes = @($new.Members | Where-Object { $_ -is [ClassDeclarationSyntax] -and $_.Identifier.Text -ceq $type })
    if ($boxes.Count -ne 1 -or $boxes[0].Modifiers.ToString() -cne 'private sealed') { throw "Owner $type" }
    $box = $boxes[0]
    foreach ($m in $box.Members) {
        if (!(InstanceField $m) -or $m.Modifiers.ToString() -cnotin 'public','public readonly') { throw "Invalid member: $m" }
    }
    $orig = Fields $old
    $direct = Fields $new
    $inner = Fields $box
    if (($inner.Keys -join ' ') -cne $expected[$name] -or $direct[$field] -cne "private readonly $type $field = new $type()") {
        throw "Migration or holder changed: $name"
    }
    $order = foreach ($key in $orig.Keys) {
        if ($inner.Contains($key)) {
            if ($orig[$key] -cne ($inner[$key] -creplace '^public ','private ')) { throw "Moved field: $key" }
            if ($key -ceq @($inner.Keys)[0]) { $field }
        } else {
            if ($orig[$key] -cne $direct[$key]) { throw "Retained field: $key" }
            $key
        }
    }
    if (($order -join ' ') -cne ($direct.Keys -join ' ')) { throw "Direct field order: $name" }
    # Only independent empty collections, arrays and an identity token may cross a retained initializer.
    $barriers = @()
    $seen = $false
    foreach ($key in $orig.Keys) {
        if ($inner.Contains($key)) {
            $seen = $true
            if ($orig[$key] -match ' = ' -and $barriers.Count) {
                foreach ($crossed in $barriers + @($key)) {
                    if ($orig[$crossed] -cnotmatch ' = (new (Dictionary<[^>]+>|List<[^>]+>|object)\(\)|new (CigaretteReceipt|int|byte)\[.+\](\[\])?)$') {
                        throw "Initializer barrier: $crossed"
                    }
                }
            }
        } elseif ($seen -and $orig[$key] -match ' = ') { $barriers += $key }
    }
    # The accepted Bloodthirst accumulator refactor postdates K4's field baseline.
    # Pin just that method; all other K4 members still use the original baseline.
    $a = (OtherMembers $old) -join [char]10
    if ($name -ceq 'TrailsGoopCollisionFx') {
        $later = git -C $root show "ac2ac214:$path"
        if ($LASTEXITCODE) { throw "Missing bloodthirst baseline: $path" }
        $methodName='ClientBloodthirstPostMovementPostfix'
        $prior = $old.Members | Where-Object { $_.Identifier.Text -ceq $methodName }
        $accepted = (Plugin ($later -join [char]10)).Members | Where-Object { $_.Identifier.Text -ceq $methodName }
        $a = $a.Replace($prior.ToString(), $accepted.ToString())
    }
    # Keep the full pinned method comparison, mapping just four P2 writes.
    if ($name -ceq 'TrailsGoopCollisionFx') {
        $code = [CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText((Resolve-CurrentSource 'EtgMultiplayerActiveUseLedgerCore.cs')),$options).GetRoot().DescendantTokens().Text -join ''
        if (!$code.Contains('voidRecordCheeseAudio(floatnow){hostCheeseLastEatAudioAt=now;}')) { throw 'P2 cheese audio clock' }
        $a = $a.Replace('activeEffectsState.hostCheeseLastEatAudioAt = Time.unscaledTime;',
            'activeEffectsState.activeUseLedger.RecordCheeseAudio(Time.unscaledTime);')
        # The sibling time-slow extraction can land separately. Bind the sole empty coroutine
        # to its actual owner; in both layouts the original signature/body and full caller must match.
        $timer = [CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText((Resolve-CurrentSource 'EtgMultiplayerItemTimeSlowHooks.cs')),$options).GetRoot()
        $empty = @($timer.DescendantNodes().Where({$_ -is [MethodDeclarationSyntax] -and $_.Identifier.Text -ceq 'EmptyItemRoutine'}))
        if ($empty.Count -ne 1) { throw 'K4 empty coroutine declaration count' }
        $timerOwner = $empty[0].Parent
        $emptyCode = $empty[0].DescendantTokens().Text -join ''
        $signature = 'staticSystem.Collections.IEnumeratorEmptyItemRoutine(){yieldbreak;}'
        if ($timerOwner.Identifier.Text -ceq 'OnlineItemTimeSlow' -and $timerOwner.Modifiers.ToString() -ceq 'internal static' -and
            $timerOwner.Parent -is [NamespaceDeclarationSyntax] -and $timerOwner.Parent.Name.ToString() -ceq 'EtgMultiplayer' -and
            $emptyCode -ceq ('internal'+$signature)) {
            $a = $a.Replace('__result = EmptyItemRoutine();','__result = OnlineItemTimeSlow.EmptyItemRoutine();')
        } elseif ($timerOwner.Identifier.Text -cne 'EtgMultiplayerPlugin' -or $emptyCode -cne ('private'+$signature)) {
            throw 'K4 empty coroutine owner, signature or body'
        }
    } elseif ($name -ceq 'ChallengePlaceables') {
        $cursor = (Plugin ([IO.File]::ReadAllText((Resolve-CurrentSource 'EtgMultiplayerForgeHammer.cs')))).Members.Where({$_.Identifier.ValueText -ceq 'ForgeHammerIdCursorCore'})
        if (!(($cursor.DescendantTokens().Text -join '').Contains('ushortNextId(){unchecked{return++nextForgeHammerId;}}'))) { throw 'P2 hammer cursor' }
        $replay = [CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText((Resolve-CurrentSource 'EtgMultiplayerEnvironmentState.cs')),$options).GetRoot().DescendantTokens().Text -join ''
        if (!$replay.Contains('voidBeginEnvironmentReplay(){replayingEnvironment=true;}') -or
            !$replay.Contains('voidEndEnvironmentReplay(boolprevious=false){replayingEnvironment=previous;}')) { throw 'P2 environment replay guard' }
        $a = $a.Replace('++nextForgeHammerId','forgeHammerIdCursor.NextId()').Replace(
            'environmentState.replayingEnvironment = true;','environmentState.replayQueue.BeginEnvironmentReplay();').Replace(
            'environmentState.replayingEnvironment = previous;','environmentState.replayQueue.EndEnvironmentReplay(previous);')
    }
    if ($name -ceq 'InstantSlow') {
        $slow=Plugin ([IO.File]::ReadAllText((Resolve-CurrentSource 'EtgMultiplayerRadialSlowComposition.cs'))) 'RadialSlowCompositionHelper'
        if ($slow.Parent -isnot [NamespaceDeclarationSyntax] -or $slow.Modifiers.ToString() -cne 'internal static' -or
            !(OneMember $slow 'ComposeRadialSlow')) { throw 'Radial slow composition binding' }
        $a=$a.Replace('StartCoroutine(ComposeRadialSlow(target,','StartCoroutine(RadialSlowCompositionHelper.ComposeRadialSlow(target,')
    }
    $b = (OtherMembers $new) -join [char]10
    $pattern = '\b(' + ($inner.Keys -join '|') + ')\b'
    if ([regex]::Replace($a,$pattern,$field+'.$1') -cne $b) { throw "Access or member drift: $name" }
    if ($name -eq 'StatueEye' -and !$text.Contains('StatueTrailWire.Variant')) { throw 'variant anchor' }
    if ($name -eq 'StatueTrail' -and !$text.Contains('statueTrailPendingIds.AddRange(statueTrailPending.Keys);')) { throw 'G5 anchor' }
    if ($name -eq 'MineFlayerTrailCapture') {
        foreach ($token in 'private void SampleMineFlayerTrailCaptures(','private void EndMineFlayerTrailCapture(') {
            if (!$text.Contains($token)) { throw "Missing $token" }
        }
    }
    $before += $orig.Count
    $after += $direct.Count
    $total += $inner.Count
    Write-Host "$name $($orig.Count) -> $($direct.Count), moved $($inner.Count)"
    # Field shape/order below are also checked against the actual current adapter;
    # only analysis of pre-extraction non-field members uses its historical predecessor.
    $liveOwner=$new;$liveBox=$box
    if($live) {
        $liveOwner=$live.HostNode;$liveBox=OneMember $liveOwner $type
        $expectedVisibility=if($name -cin 'PlayerCosmic','StatueTrail'){'internal sealed'}else{'private sealed'}
        if($liveBox.Modifiers.ToString() -cne $expectedVisibility){throw "Live owner visibility: $name"}
        foreach($pair in @(@($new,$liveOwner),@($box,$liveBox))) {
            $prior=Fields $pair[0];$current=Fields $pair[1]
            if(($prior.Keys -join ' ') -cne ($current.Keys -join ' ')){throw "Live field order: $name"}
            foreach($k in $prior.Keys){
                $v=$current[$k].Replace('System.Collections.Generic.','').Replace('PlayerMeterPresentation.MeterSparkState','MeterSparkState')
                if($prior[$k] -cne $v){throw "Live field changed: $name.$k"}
            }
        }
    }
    $liveBox.ToString()
    if($live){LiveRuntime $name $live}
    foreach ($m in $liveOwner.Members) {
        if ((InstanceField $m) -or (!$live -and $m -is [MethodDeclarationSyntax] -and $m.Identifier.Text -cin $methods) -or
            ($m -is [FieldDeclarationSyntax] -and $m.Declaration.Variables[0].Identifier.Text -ceq 'CigaretteReceiptsPerSlot')) {
            $m.ToString()
        }
    }
}
if ($before -ne 100 -or $after -ne 45 -or $total -ne 68) { throw "Totals $before/$after/$total" }

# Project production declarations and the complete reset methods. Unity endpoints
# are stubs; the fixture neither saves a binary nor loads any game assemblies.
$fixture = @'
using System;
using System.Collections.Generic;
using System.Reflection;
public class TrackK4
{
    const int MaxPeers = 3;
    static class CigWire { public const int ChunkBytes = 1164 - 28, ParticleSize = 36; }
    struct CigaretteReceipt { public int Value; }
    class CigaretteSource {}
    class CigaretteView { public void Clear() {} }
    void ReleaseCigaretteSource(CigaretteSource source) {}
    class StatueEyeOwner {}
    class StatueEyeView {}
    static class BeholsterChargeWire { public class Replay { public void Clear() {} } }
    class StatueTrailOwner {}
    class StatueTrailView {}
    class StatueTrailAssembler {}
    static class StatueTrailWire { public static class Replay { public class Entry {} } }
    void DestroyStatueEyeView(int id) { statueEyeTailState.statueEyeViews.Remove(id); }
    void DestroyStatueTrailView(int id) { statueTrailViews.Remove(id); }
    static class PlayerMeterPresentation { public class MeterSparkState {} }
    static void RetireStatueTrailRenderers(StatueTrailView view) {}
    class MeterTable { public MeterTable(int n) {} public void Clear() {} }
    class MineFlayerTrailOwner {}
    class NetworkProjectile {} class Projectile {} class AIActor {}
    class MineFlayerTrailSampler { public class Snapshot {} }
    static class Time { public static float unscaledTime; }
    void PublishMineFlayerTrailCapture(MineFlayerTrailCapture capture) { throw new Exception("non-silent capture retirement"); }
    class Coroutine {}
    int stopped;
    void StopCoroutine(Coroutine r) { stopped++; }
    class Dungeon {}
    class GameManager { public static bool HasInstance; public static GameManager Instance; public Dungeon Dungeon; }
    class CrestDoorBinding
    {
        public object door; public Dungeon dungeon; public Guid requestOperation;
        public bool completed, requestPending, queued, failed;
    }
    class CrestDoorTerminal {}
    class FireplaceTerminal {}
    class FireplaceBinding { public object fireplace; public Dungeon dungeon; }
    static readonly List<CrestDoorBinding> crestDoorBindings = new List<CrestDoorBinding>();
    static readonly List<FireplaceBinding> fireplaceBindings = new List<FireplaceBinding>();
    struct Vector2 {}
    class CheeseWheelItem {}
    class InstantSlowDelivery {}
    class InstantSlowDeferred {}
    class InstantSlowPending {}
    class Texture2D {}
    internal static class PlayerCosmicWire { public class Frame {} }
    internal class PlayerCosmicView { public readonly List<int> Visual = new List<int>(); }
    class ChallengePlaceable { public object Instance; }
    class BasicTrapController {}
    static class ChallengePlaceableWire { public struct Record {} }
    bool IsClient;
    static class UnityEngine { public static class Object { public static void Destroy(object obj) {} } }

    static void Check(bool ok, string label) { if (!ok) throw new Exception(label); }
    static void Isolated(object a, object b)
    {
        foreach (FieldInfo f in a.GetType().GetFields(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance))
        {
            if (f.FieldType.IsValueType) continue;
            object x = f.GetValue(a), y = f.GetValue(b);
            if (x == null) { Check(y == null && !f.IsInitOnly, f.Name); continue; }
            Check(y != null && !Object.ReferenceEquals(x, y), "shared " + f.Name);
            if (f.FieldType.Name.EndsWith("TailState", StringComparison.Ordinal) || f.FieldType.Name == "GlitchBeholsterVisuals") Isolated(x, y);
        }
    }
    public static void Run()
    {
        TrackK4 a = new TrackK4(), b = new TrackK4();
        Isolated(a,b);
        a.statueEyeErrors = 17; a.statueTrailErrors = 19; a.meterBursts = 23;
        foreach (string key in new string[] { "statueEyeErrors", "statueTrailErrors", "meterBursts" })
        {
            FieldInfo f = typeof(TrackK4).GetField(key, BindingFlags.NonPublic | BindingFlags.Instance);
            Check(f != null && Convert.ToInt64(f.GetValue(a)) == (key == "meterBursts" ? 23 : key == "statueEyeErrors" ? 17 : 19), key);
        }
        Check(a.predatorLockOnTailState.predatorLockOnLastFailureLog == -99f, "predator sentinel");
        FieldInfo glitchLogged = typeof(GlitchBeholsterVisuals).GetField("glitchBeholsterLogged", BindingFlags.NonPublic | BindingFlags.Instance);
        Check(glitchLogged != null && glitchLogged.FieldType == typeof(int) && (int)glitchLogged.GetValue(a.glitchBeholsterVisuals) == 0, "glitch counter default");
        glitchLogged.SetValue(a.glitchBeholsterVisuals, 1);
        var eye = a.statueEyeTailState;
        var trail = a.statueTrailTailState;
        eye.statueEyeViews.Add(1,new StatueEyeView());
        a.statueTrailViews.Add(3,new StatueTrailView());
        a.statueTrailPending.Add(2,new StatueTrailAssembler());
        eye.statueEyeAt = trail.statueTrailAt = 4f;
        eye.statueEyeSequence = a.statueTrailSequence = 7;
        a.metersTailState.meterCollectFailed = a.metersTailState.meterUpdates = a.metersTailState.meterPresentFrames = 4;
        var mine = a.mineFlayerTrailCaptureTailState;
        mine.mineFlayerTrailOwners.Add(1,new MineFlayerTrailOwner());
        mine.mineFlayerTrailRemoved.Add(1);
        mine.mineFlayerTrailRoutine = new Coroutine();
        mine.mineFlayerTrailErrors = 3;
        var capture = new MineFlayerTrailCapture();
        a.mineFlayerTrailCaptures.Add(1,capture);
        var goop = a.trailsGoopCollisionFxTailState;
        Check(goop.clientBeamGoopFloor == int.MinValue && goop.clientGoopDoerFloor == int.MinValue, "goop sentinel");
        goop.clientBeamGoopFloor = goop.clientGoopDoerFloor = 7;
        goop.clientBeamGoopLastSentAt.Add(2, 4f); goop.clientGoopDoerSentEnemies.Add(3);
        goop.clientBeamGoopScratchBones.Add(new Vector2());
        var smoke = a.playerCigaretteTailState;
        Check(smoke.cigarettePackets.Length == 285 && smoke.cigaretteSplit.Length == 36 &&
            smoke.cigaretteReceiptNext.Length == 4 && a.cigaretteReceipts.Length == 256, "smoke sizes");
        smoke.cigaretteReceiptNext[1] = smoke.cigaretteReceiptNext[2] = 7;
        a.cigaretteReceipts[64].Value = a.cigaretteReceipts[128].Value = 9;
        a.cigaretteViews.Add(1UL << 32,new CigaretteView());
        a.ClearPlayerCigaretteSlot(1);
        Check(a.cigaretteViews.Count == 0 && smoke.cigaretteReceiptNext[1] == 0 && smoke.cigaretteReceiptNext[2] == 7 &&
            a.cigaretteReceipts[64].Value == 0 && a.cigaretteReceipts[128].Value == 9, "slot scope");
        var slow = a.instantSlowTailState;
        slow.instantSlowHighest.Add(1,1); slow.instantSlowSequence = 8;
        slow.instantSlowDeliveries.Add(new InstantSlowDelivery());
        slow.deferredInstantSlow.Add(new InstantSlowDeferred());
        a.crestStateTailState.crestDoorSequence = a.fireplaceTailState.fireplaceSequence = 3;
        a.crestStateTailState.crestDoorTerminals.Add(new CrestDoorTerminal());
        a.fireplaceTailState.fireplaceTerminals.Add(new FireplaceTerminal());
        a.playerCosmicTailState.playerCosmicSequence = 15;
        a.playerCosmicTailState.playerCosmicLast = new PlayerCosmicWire.Frame();
        a.playerCosmicTailState.playerCosmicViews.Add(1, new PlayerCosmicView());
        a.challengePlaceablesTailState.challengePlaceables.Add(2, new ChallengePlaceable());
        a.challengePlaceablesTailState.nextChallengePlaceable = 9;
        for (int i = 1; i <= 2; i++)
        {
            object previous = mine.mineFlayerTrailGeneration;
            a.ClearStatueEyeGlow(); a.ResetMeterSession(); a.ClearMineFlayerTrailCaptures();
            a.ClearCrestDoorStates(); a.ClearFireplaces(); a.ClearMasteryTrailGoopState();
            a.ClearInstantSlow(); a.ClearPlayerCigarette(); a.ClearPlayerCosmic(); a.ClearRoomChallengePlaceables();
            Check(eye.statueEyeViews.Count == 0 && a.statueTrailViews.Count == 0 && a.statueTrailPending.Count == 0 &&
                trail.statueTrailEpoch == i && eye.statueEyeAt == 0 && trail.statueTrailAt == 0 &&
                eye.statueEyeSequence == 7 && a.statueTrailSequence == 7, "statue context");
            Check(a.meterBursts == 0 && a.metersTailState.meterUpdates == 0 && a.metersTailState.meterPresentFrames == 0 &&
                a.metersTailState.meterCollectFailed == 4, "meter reset scope");
            Check(mine.mineFlayerTrailGeneration != null && !Object.ReferenceEquals(previous,mine.mineFlayerTrailGeneration) &&
                mine.mineFlayerTrailRoutine == null && a.stopped == 1 && capture.ended && capture.sequence == 1 && a.mineFlayerTrailCaptures.Count == 0 &&
                mine.mineFlayerTrailOwners.Count == 0 && mine.mineFlayerTrailRemoved.Count == 0 && mine.mineFlayerTrailErrors == 0, "generation");
            Check(a.crestStateTailState.crestDoorResetSerial == i && a.crestStateTailState.crestDoorSequence == 0 &&
                a.crestStateTailState.crestDoorTerminals.Count == 0 && a.fireplaceTailState.fireplaceSequence == 0 &&
                a.fireplaceTailState.fireplaceTerminals.Count == 0, "terminal resets");
            Check(goop.clientBeamGoopFloor == int.MinValue && goop.clientGoopDoerFloor == int.MinValue &&
                goop.clientBeamGoopLastSentAt.Count == 0 && goop.clientBeamGoopScratchBones.Count == 0 &&
                goop.clientGoopDoerSentEnemies.Count == 0, "floor reset");
            Check(slow.instantSlowSequence == 0 && slow.instantSlowHighest.Count == 0 &&
                slow.instantSlowDeliveries.Count == 0 && slow.deferredInstantSlow.Count == 0, "slow");
            Check(smoke.cigaretteReceiptNext[2] == 0 && a.cigaretteReceipts[128].Value == 0, "smoke clear");
            Check(a.playerCosmicTailState.playerCosmicViews.Count == 0 && a.playerCosmicTailState.playerCosmicLast == null &&
                a.playerCosmicTailState.playerCosmicSequence == 15, "cosmic");
            Check(a.challengePlaceablesTailState.nextChallengePlaceable == 0 &&
                a.challengePlaceablesTailState.challengePlaceables.Count == 0, "challenge");
        }
        Check(b.statueTrailTailState.statueTrailEpoch == 0 && b.crestStateTailState.crestDoorResetSerial == 0 &&
            (int)glitchLogged.GetValue(a.glitchBeholsterVisuals) == 1 && (int)glitchLogged.GetValue(b.glitchBeholsterVisuals) == 0, "instance isolation");
    }
'@
$source = (@($fixture) + $parts + @('}')) -join [Environment]::NewLine
Add-Type -TypeDefinition $source -CompilerOptions '/langversion:5','/nowarn:0649,0414,0169'
[TrackK4]::Run()
# Each control compiles an otherwise identical in-memory fixture, and must reach
# the exact runtime assertion, not just fail compilation or some earlier check.
$controls=@(
    @('metersTailState.meterUpdates = meterBursts','meterBursts','meter reset scope'),
    @('tail.statueTrailEpoch++;','tail.statueTrailEpoch += 2;','statue context'),
    @('port.Generation = new object();','port.Generation = port.Generation;','generation'),
    @('port.State.playerCosmicLast = null;','port.State.playerCosmicLast = new PlayerCosmicWire.Frame();','cosmic')
)
foreach($c in $controls){
    if([regex]::Matches($source,[regex]::Escape($c[0])).Count -ne 1){throw "Negative anchor: $($c[0])"}
    $typeName='TrackK4Negative'+[guid]::NewGuid().ToString('N')
    $mutant=$source.Replace('TrackK4',$typeName).Replace($c[0],$c[1])
    $types=Add-Type -TypeDefinition $mutant -CompilerOptions '/langversion:5','/nowarn:0649,0414,0169' -PassThru
    $entry=@($types.Where({$_.FullName -ceq $typeName}))
    if($entry.Count -ne 1){throw 'Negative fixture type'}
    $rejected=$false
    try{$entry[0].GetMethod('Run').Invoke($null,$null)}
    catch{if($_.Exception.GetBaseException().Message -cne $c[2]){throw};$rejected=$true}
    if(!$rejected){throw "Surviving negative: $($c[2])"}
    Write-Host "Negative rejected: $($c[2])"
}
Write-Host 'PASS K4: 100 -> 45, 68 moved / 13 owners, C#5 projection, reflection, isolation and repeated cleanup'
