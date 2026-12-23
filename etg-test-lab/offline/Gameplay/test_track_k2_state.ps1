#Requires -Version 7.0
# K2: compare individual declarators and all non-migrated members, then compile actual
# cleanup and hook slices in memory. No Unity, files generated or deployed.
$ErrorActionPreference = 'Stop'
$repo = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
. (Join-Path $repo 'tools/test_input_index.ps1')
# Only the working tree follows file moves. Keep each git show path pinned.
$currentPaths = @(Get-EtgmSourceFile (Join-Path $repo 'src') | ForEach-Object FullName)
function Resolve-CurrentSource([string]$leaf) {
    $found = @($currentPaths.Where({ [StringComparer]::OrdinalIgnoreCase.Equals([IO.Path]::GetFileName($_), $leaf) }))
    if ($found.Count -ne 1) { throw "Expected one src file named $leaf; found $($found.Count): $found" }
    $found[0]
}
$options = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion([Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
function Get-K2Type($source,$typeName) {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($source,$options)
    if (@($tree.GetDiagnostics()).Count) { throw ($tree.GetDiagnostics() -join '; ') }
    $hits = @($tree.GetRoot().Members[0].Members | Where-Object { $_.Identifier.ValueText -ceq $typeName })
    if ($hits.Count -ne 1) { throw "Expected one namespace-level $typeName; found $($hits.Count)" }
    $hits[0]
}
function Plugin($source) { Get-K2Type $source 'EtgMultiplayerPlugin' }
function Fields($node) {
    foreach ($m in $node.Members) {
        if ($m.Kind() -ne 'FieldDeclaration' -or $m.Modifiers.ToString() -match 'static|const') { continue }
        foreach ($v in $m.Declaration.Variables) {
            [pscustomobject]@{ Name=$v.Identifier.ValueText; Node=$m; Sig="$($m.Modifiers) $($m.Declaration.Type) $v" }
        }
    }
}
function Same($a,$b,$label) {
    if ((($a -join '|') -replace '\s+',' ') -cne (($b -join '|') -replace '\s+',' ')) { throw "$label mismatch" }
}
# W17-19 moved the Gull bridge to Meduzi and left the death-show admission
# used by the three K2 replay types on a standalone leaf. Compile that boundary too.
$death = Get-K2Type ([IO.File]::ReadAllText((Resolve-CurrentSource 'EtgMultiplayerBossDeath.cs'))) 'BossDeathPresentationFlow'
if ($death.Modifiers.ToString() -cne 'internal static' -or $death.Parent.Members.Count -ne 1 -or
    $death.Parent.Name.ToString() -cne 'EtgMultiplayer') { throw 'BossDeath standalone' }
$gullHost = Plugin ([IO.File]::ReadAllText((Resolve-CurrentSource 'EtgMultiplayerMeduziCorpse.cs')))
$gate = @($death.Members.Where({$_.Identifier.ValueText -ceq 'HasManualDeathShow'}))
$gateFacade = @($gullHost.Members.Where({$_.Identifier.ValueText -ceq 'HasManualDeathShow'}))
if ($gate.Count -ne 1 -or $gateFacade.Count -ne 1 -or $gate[0].Modifiers.ToString() -cne 'internal static' -or
    $gateFacade[0].Modifiers.ToString() -cne 'private static' -or
    $gateFacade[0].Body.Statements.ToString() -cne 'return BossDeathPresentationFlow.HasManualDeathShow(actor);') { throw 'BossDeath admission bridge' }
$deathSlice = "namespace $($death.Parent.Name) { $($death.Modifiers) class $($death.Identifier) { $($gate[0]) } }"
# Reassemble the K2 view of Gull declarations from their real W12 owners. Prove
# every projected member against the final pre-W12 source, not just its name.
# The original K2 field/init/cleanup checks below then still compare to 2a55d21a.
function Gull-K2View([string]$source) {
    $ns = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($source,$options).GetRoot().Members[0]
    if ($ns.Members.Count -ne 1 -or $ns.Members[0].Identifier.Text -cne 'GullOutroPlayback' -or
        $ns.Members[0].Modifiers.ToString() -cne 'internal static') { throw 'Gull standalone' }
    $core = $ns.Members[0]
    $bridge = $gullHost
    $reference = git --no-optional-locks -C $repo show '53747c4af228bde4b0094274b124a6658ddeb8fd:src/Gameplay/ItemsAndOther/Enemies/EtgMultiplayerGullOutro.cs'
    if ($LASTEXITCODE) { throw 'Missing Gull extraction boundary' }
    $former = Plugin ($reference -join [Environment]::NewLine)
    function Key($member) {
        if ($member.Kind() -eq 'FieldDeclaration') { $member.Declaration.Variables[0].Identifier.ValueText }
        else { $member.Identifier.ValueText }
    }
    function Lookup($type,[string]$key) {
        $found = @($type.Members.Where({ (Key $_) -ceq $key }))
        if ($found.Count -ne 1) { throw "$($type.Identifier) expected one $key, found $($found.Count)" }
        $found[0]
    }
    $port = Lookup $bridge GullOutroPort
    # Derive the actual storage behind each getter. A misrouted access changes
    # the reconstructed body and cannot satisfy the historical comparison.
    $route = [ordered]@{}
    foreach ($p in $port.Members.Where({$_.Kind() -eq 'PropertyDeclaration'})) {
        $getter = $p.AccessorList.Accessors[0]
        if ($getter.Keyword.Text -cne 'get' -or $getter.Body.Statements.Count -ne 1) { throw "Gull getter: $($p.Identifier)" }
        $expr = $getter.Body.Statements[0].Expression.ToString()
        if ($expr -cnotmatch '^owner\.(\w+(\.\w+)?)$') { throw "Gull storage: $expr" }
        $route['port.'+$p.Identifier.Text] = $expr.Substring(6)
        if ($p.AccessorList.Accessors.Count -gt 1) {
            if ($p.Identifier.Text -cne 'SampleAt' -or $p.AccessorList.Accessors.Count -ne 2 -or
                $p.AccessorList.Accessors[1].Body.Statements.ToString() -cne "$expr = value;") { throw 'Gull sample clock setter' }
        }
    }
    foreach ($name in 'TryGetCorpse','CopyParts','BroadcastWorldPacket','LogBoth','RecordError','RecordDraw') {
        $m = Lookup $port $name
        if ($m.Body.Statements.Count -ne 1) { throw "Gull port: $name" }
        $expr = $m.Body.Statements[0].Expression
        if ($name -cin 'RecordError','RecordDraw') {
            $route["port.$name()"] = $expr.ToString().Replace('owner.','')
        } else {
            $argsUsed = @($expr.ArgumentList.Arguments | ForEach-Object { $_.ToString() })
            $argsExpected = @($m.ParameterList.Parameters | ForEach-Object { ($_.Modifiers.ToString()+' '+$_.Identifier.Text).Trim() })
            Same $argsUsed $argsExpected "Gull $name forwards unchanged arguments"
            if (!$expr.Expression.ToString().StartsWith('owner.')) { throw "Gull $name owner" }
            $route["port.$name("] = $expr.Expression.ToString().Substring(6)+'('
        }
    }
    $advance = Lookup $port NextSequence
    Same ($advance.Body.Statements | ForEach-Object ToString) @('if (++owner.gullOutroSequence == 0) ++owner.gullOutroSequence;', 'return owner.gullOutroSequence;') 'Gull sequence wrap'
    $entries = 'RegisterGullOutroSource','RegisterGullOutroReplica','TickGullOutro','HandleGullOutro','ClearGullOutro','SnapshotGullOutroCrowForActor'
    foreach ($name in $entries) {
        $facade = Lookup $bridge $name
        $originalEntry = Lookup $former $name
        $expectedParameters = $originalEntry.ParameterList.ToString()
        if ($name -cin 'RegisterGullOutroSource','RegisterGullOutroReplica') {
            # Meduzi has no using UnityEngine; the two corpse parameters now spell out its type.
            Same $expectedParameters '(int id, GameObject corpse)' "Gull $name original corpse parameter"
            $expectedParameters = '(int id, UnityEngine.GameObject corpse)'
        }
        Same @($facade.Modifiers,$facade.ReturnType,$facade.ParameterList) @($originalEntry.Modifiers,$originalEntry.ReturnType,$expectedParameters) "Gull $name signature"
        $argsUsed = @('new GullOutroPort(this)') + @($facade.ParameterList.Parameters | ForEach-Object { $_.Identifier.Text })
        if ($name -ceq 'SnapshotGullOutroCrowForActor') { $argsUsed[1] = 'SnapshotBossIntroIdForActor(actor)' }
        $dispatch = 'GullOutroPlayback.'+$name+'('+($argsUsed -join ', ')+');'
        if ($facade.ReturnType.ToString() -cne 'void') { $dispatch = 'return '+$dispatch }
        if ($facade.Body.Statements.Count -ne 1 -or $facade.Body.Statements[0].ToString() -cne $dispatch) { throw "Gull entry: $name" }
    }
    $portCtor = $port.Members.Where({$_.Kind() -eq 'ConstructorDeclaration'})
    if ($port.Kind() -ne 'StructDeclaration' -or $portCtor.Count -ne 1 -or $portCtor[0].Body.Statements.ToString() -cne 'this.owner = owner;') { throw 'Gull value port binding' }
    $view = Lookup $bridge GullSpriteTemplate
    Same @($port.Members.Where({$_.Kind() -eq 'FieldDeclaration'}) | ForEach-Object ToString) 'private readonly EtgMultiplayerPlugin owner;' 'Gull port cannot duplicate storage'
    Same @($view.Members.Where({$_.Kind() -eq 'FieldDeclaration'}) | ForEach-Object ToString) 'private readonly ChargeTemplate template;' 'Gull template cannot duplicate storage'
    $viewCtor = $view.Members.Where({$_.Kind() -eq 'ConstructorDeclaration'})
    if ($view.Kind() -ne 'StructDeclaration' -or $viewCtor.Count -ne 1 -or $viewCtor[0].Body.Statements.ToString() -cne
        'template = new ChargeTemplate { source = sprite, valid = sprite != null && sprite.renderer != null };') { throw 'Gull template binding' }
    foreach ($kv in ([ordered]@{valid='template != null && template.valid';source='template.source';collections='template.collections'}).GetEnumerator()) {
        $access=(Lookup $view $kv.Key).AccessorList.Accessors
        if ($access.Count -ne 1 -or $access[0].Body.Statements.ToString() -cne ('return '+$kv.Value+';')) { throw "Gull template: $($kv.Key)" }
    }
    foreach ($kv in ([ordered]@{AddCollection='AddChargeCollection(template, collection);';CreatesCollider='return ChargeCreatesCollider(definition);';DestroySprite='DestroyChargeSprite(sprite);'}).GetEnumerator()) {
        if ((Lookup $view $kv.Key).Body.Statements.ToString() -cne $kv.Value) { throw "Gull shared template service: $($kv.Key)" }
    }
    $merged = @()
    $coreOrder = @(); $bridgeOrder = @()
    $used = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
    foreach ($m in $former.Members) {
        $name = Key $m
        $via = @($core.Members.Where({ (Key $_) -ceq $name }))
        if ($via.Count) {
            if ($via.Count -ne 1 -or !$used.Add($name)) { throw "Gull duplicate core member: $name" }
            $n = $via[0]; $coreOrder += $name
        } else { $n = Lookup $bridge $name; $bridgeOrder += $name }
        $body = $n.ToString().Replace("`r",'')
        if ($n.Kind() -eq 'ClassDeclaration' -or $n.Kind() -eq 'FieldDeclaration') {
            $body = $body.Replace('GullOutroPlayback.','').Replace('GullSpriteTemplate','ChargeTemplate')
            if ($name -cin 'GullOutroSource','GullOutroReplica','GullOutroPending') {
                if ($n.Modifiers.ToString() -cne 'internal sealed') { throw "Gull type: $name" }
                $body = $body.Replace('internal sealed class','private sealed class')
            }
        } elseif ($n.Kind() -eq 'MethodDeclaration') {
            if ($n.ParameterList.Parameters.Count -and $n.ParameterList.Parameters[0].Type.ToString() -ceq 'GullOutroPort') {
                $expected = if ($name -cin $entries) {'internal static'} else {'private static'}
                if ($n.Modifiers.ToString() -cne $expected) { throw "Gull core entry: $name" }
                $body = $m.Modifiers.ToString()+$body.Substring($expected.Length)
                $body = $body.Replace('(GullOutroPort port)','()').Replace('(GullOutroPort port, ','(').Replace('(port, ','(').Replace('(port)','()')
            }
            foreach ($entry in $route.GetEnumerator()) { $body = $body.Replace([string]$entry.Key,[string]$entry.Value) }
            $body = $body.Replace('uint sequence = port.NextSequence();','if (++gullOutroSequence == 0) ++gullOutroSequence;').Replace('Sequence = sequence, Parts','Sequence = gullOutroSequence, Parts')
            $body = $body.Replace('GullSpriteTemplate.CreatesCollider','ChargeCreatesCollider').Replace('GullSpriteTemplate.DestroySprite','DestroyChargeSprite').Replace('GullSpriteTemplate','ChargeTemplate')
            $body = $body.Replace('new ChargeTemplate(sprite)','new ChargeTemplate { source = sprite, valid = sprite != null && sprite.renderer != null }').Replace('template.AddCollection(','AddChargeCollection(template, ')
            $body = $body.Replace('if (!template.valid || !template.collections','if (template == null || !template.valid || !template.collections').Replace('WireProtocol.Revision','ProtocolRevision')
            if ($name -ceq 'SnapshotGullOutroCrowForActor') {
                $body = $body.Replace('SnapshotGullOutroCrowForActor(int id)','SnapshotGullOutroCrowForActor(AIActor actor)').Replace('snapshot.firstSprite = -1;', "snapshot.firstSprite = -1;`n            int id = SnapshotBossIntroIdForActor(actor);")
            }
        }
        if ($body -cne $m.ToString().Replace("`r",'')) { throw "Gull W12 member changed: $name" }
        $merged += $body
    }
    if ($used.Count -ne $core.Members.Count) { throw 'Unprojected Gull playback member' }
    # Reassembling in historical order must not hide a reordered initializer or
    # method within either real destination, or an unexpected direct state field.
    Same @($core.Members | ForEach-Object { Key $_ }) $coreOrder 'Gull playback order'
    Same @($bridge.Members | ForEach-Object { Key $_ } | Where-Object { $_ -cin $bridgeOrder }) $bridgeOrder 'Gull original state order'
    $otherBoss = git --no-optional-locks -C $repo show '53747c4af228bde4b0094274b124a6658ddeb8fd:src/Gameplay/Combat/EtgMultiplayerBossDeath.cs'
    if ($LASTEXITCODE) { throw 'Missing pre-extraction BossDeath source' }
    # W17-19 moved the entire Gull bridge and the retained BossDeath state to
    # the Meduzi host. Account for its own pre-existing fields too, in order.
    $meduzi = git --no-optional-locks -C $repo show '53747c4af228bde4b0094274b124a6658ddeb8fd:src/Gameplay/ItemsAndOther/Enemies/EtgMultiplayerMeduziCorpse.cs'
    if ($LASTEXITCODE) { throw 'Missing pre-extraction MeduziCorpse source' }
    $adjacent = @((Fields (Plugin ($meduzi -join [Environment]::NewLine))).Sig) +
        @((Fields (Plugin ($otherBoss -join [Environment]::NewLine))).Sig)
    $extra = @((Fields $bridge) | Where-Object { $_.Name -cnotin @((Fields $former).Name) })
    Same $extra.Sig $adjacent 'Meduzi/BossDeath have no extra direct state'
    Plugin ('namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {' + ($merged -join [Environment]::NewLine) + '} }')
}
# Reassemble only the five declarations moved by the Rocket packet slice.
# Validate both sides of the handoff before substituting the untouched K2 oracle.
function Get-RocketK2Rewrites($Old, $Current) {
    $wire = Get-K2Type ([IO.File]::ReadAllText((Resolve-CurrentSource 'RocketPacketWire.cs'))) 'RocketPacketWire'
    Same $wire.Parent.Name.ToString() 'EtgMultiplayer' 'K2 Rocket wire namespace'
    Same $wire.ToString() @'
internal static class RocketPacketWire
{
    internal const byte State = 0x71;
    internal const byte End = 0x72;
    internal const byte Ack = 0x73;
    internal const int HeaderSize = 80;
    internal static bool IsComplete(PacketSlice packet, byte revision)
    {
        if (packet.Length < HeaderSize || packet[7] != revision) return false;
        int nameLength = packet.ReadUInt16(68), guidLength = packet.ReadUInt16(70);
        return nameLength > 0 && nameLength <= 96 && (guidLength == 0 || guidLength == 32)
            && packet.Length == HeaderSize + nameLength + guidLength;
    }
}
'@ 'K2 Rocket wire constants/predicate'
    $rewrites = [Collections.Generic.Dictionary[string,string]]::new([StringComparer]::Ordinal)
    $rewrites.Add('private const byte MsgRocketState = RocketPacketWire.State;','private const byte MsgRocketState = 0x71;')
    $rewrites.Add('private const byte MsgRocketEnd = RocketPacketWire.End;','private const byte MsgRocketEnd = 0x72;')
    $rewrites.Add('private const byte MsgRocketAck = RocketPacketWire.Ack;','private const byte MsgRocketAck = 0x73;')
    $rewrites.Add('private const int RocketHeaderSize = RocketPacketWire.HeaderSize;','private const int RocketHeaderSize = 80;')
    $original = @($Old.Members.Where({ $_.Identifier.ValueText -ceq 'IsCompleteRocketPacketSlice' }))
    if ($original.Count -ne 1) { throw 'K2 Rocket frozen predicate missing or duplicated' }
    $delegate = @'
private static bool IsCompleteRocketPacketSlice(PacketSlice packet)
        {
            return RocketPacketWire.IsComplete(packet, ProtocolRevision);
        }
'@
    $rewrites.Add(($delegate -replace '\r',''), ($original[0].ToString() -replace '\r',''))
    $matched = @($Current.Members | ForEach-Object { $_.ToString() -replace '\r','' } |
        Where-Object { $rewrites.ContainsKey($_) } | Sort-Object -Unique -CaseSensitive)
    if ($matched.Count -ne $rewrites.Count) { throw 'K2 Rocket aliases or thin delegate changed' }
    $rewrites
}

$keep = [ordered]@{
    GuideDeathReplay='guideEndingReplay guideEndingMoveNextDepth guideEndingCompleted'
    ConvictDeathReplay='convictEndingReplay convictEndingMoveNextDepth convictEndingCompleted'
    GunonDeathReplay='gunonReplayLeases gunonReplayFinished gunonReplayHooksInstalled gunonReplayEndingFailures'
    GullOutro='gullOutroSources gullOutroReplicas gullOutroFinished gullOutroSequence gullOutroErrors gullOutroFrames'
    BelloReaction='belloBindings belloReactions'
    TalkingGun=''
    RocketSync='hostRockets rocketVisuals rocketEnds completedRocketIds rocketTemplates rocketLandingsApplied rocketMissingLandingVisuals rocketEndTimeouts rocketVisualRetries'
    StatusCrystals='statusCrystalHost statusCrystalClient'
}
$selected = ('ClearGuideReplays FinishGuideEndingReplay ClearConvictReplays FinishConvictEndingReplay ClearGunonReplays FinishGunonReplay ' +
    'VisualWireScratch FinishGullOutro ClearGullOutro ClearBelloReactions ClearTalkingGun ClearTalkingGunSlot ClearRocketState ClearTeammateShotVisualPool ClearStatusCrystals ' +
    'InstallGuideReplayHooks InstallConvictReplayHooks InstallGunonReplayHooks ' +
    'InstallBelloReactionHooks InstallTalkingGunHooks InstallRocketSyncHooks InstallStatusCrystalHooks NetworkRocketSpawnPostfix').Split()
$members = @($gateFacade[0].ToString())
$before = $after = $moved = $patches = 0
$identity = @()
foreach ($name in $keep.Keys) {
    $rel = "src/Gameplay/ItemsAndOther/EtgMultiplayer$name.cs"
    $prior = git -C $repo show "2a55d21a:$rel"
    if ($LASTEXITCODE) { throw "Missing 2a55d21a $rel" }
    $old = Plugin ($prior -join [Environment]::NewLine)
    $source = [IO.File]::ReadAllText((Resolve-CurrentSource "EtgMultiplayer$name.cs"))
    $new = if ($name -ceq 'GullOutro') { Gull-K2View $source } else { Plugin $source }
    $class = $name+'TailState'
    $owner = $class.Substring(0,1).ToLowerInvariant()+$class.Substring(1)
    $tail = $new.Members | Where-Object { $_.Identifier.ValueText -ceq $class }
    Same $tail.Modifiers.ToString() 'private sealed' "$name container"
    $a = @(Fields $old)
    $b = @(Fields $new)
    $physical = $b
    $extra = @()
    if ($name -cin 'GuideDeathReplay','ConvictDeathReplay') {
        $role = $name.Replace('DeathReplay','')
        $key = $role.ToLowerInvariant() + 'EndingReplay'
        $ref = $role.ToLowerInvariant() + 'EndingLease'
        $core = $role + 'EndingReplayLeaseCore'
        $type = $role + 'EndingReplayLease'
        $innerCore = @($new.Members.Where({$_.Identifier.ValueText -ceq $core}))
        $getter = @($new.Members.Where({$_.Kind().ToString() -eq 'PropertyDeclaration' -and $_.Identifier.ValueText -ceq $key}))
        $holder = @($b.Where({$_.Name -ceq $ref}))
        if ($innerCore.Count -ne 1 -or $innerCore[0].Modifiers.ToString() -cne 'private sealed' -or $getter.Count -ne 1 -or
            $getter[0].ToString() -cne "private $type $key { get { return $ref.Current; } }" -or
            $holder.Count -ne 1 -or $holder[0].Node.ToString() -cne "private readonly $core $ref = new $core();") { throw "$name P2 replay owner" }
        $real = @(Fields $innerCore[0])
        Same $real.Sig "private $type $key" "$name real replay storage"
        $extra = @($innerCore[0],$getter[0])
        $b = @(foreach ($v in $b) { if ($v.Name -ceq $ref) { $real } else { $v } })
        $members += $extra | ForEach-Object ToString
    }
    $nested = @(Fields $tail)
    $saved = $keep[$name].Split()
    $transfer = @($a | Where-Object Name -CNotIn $saved)
    $remaining = @($a | Where-Object Name -CIn $saved)
    Same ($remaining.Name -join ' ') $keep[$name] "$name retention"
    Same ($b | Where-Object Name -CNE $owner | ForEach-Object Sig) $remaining.Sig "$name direct"
    Same ($b | Where-Object Name -CEQ $owner | ForEach-Object Sig) "private readonly $class $owner = new $class()" "$name owner"
    Same ($nested.Sig -creplace '^internal ','private ') $transfer.Sig "$name type/init/readonly"
    Same ([array]::IndexOf(@($a.Name),$transfer[0].Name)) ([array]::IndexOf(@($b.Name),$owner)) "$name owner position"
    $original = $old.Members | Where-Object { $_ -notin $a.Node -and $_.Identifier.ValueText -cne 'AcquireTeammateShotVisual' -and ($name -cne 'BelloReaction' -or $_.Identifier.ValueText -cin $selected) } | ForEach-Object { $_.ToString() }
    $rocketRewrites = if ($name -ceq 'RocketSync') {
        Get-RocketK2Rewrites $old $new
    }
    $restored = $new.Members | Where-Object { $_ -notin $physical.Node -and $_ -ne $tail -and $_ -notin $extra -and $_.Identifier.ValueText -cne 'AcquireTeammateShotVisual' -and ($name -cne 'BelloReaction' -or $_.Identifier.ValueText -cin $selected) } | ForEach-Object {
        $body = $_.ToString().Replace("$owner.",'').Replace("`r",'')
        if ($rocketRewrites -and $rocketRewrites.ContainsKey($body)) { $body = $rocketRewrites[$body] }
        # W4 #2867-2878 renamed the anchor service. Pin the exact current call; only
        # its spelling changes in the historical K2 projection (no argument or branch changes).
        if ($name -ceq 'TalkingGun' -and $_.Identifier.ValueText -ceq 'TickTalkingGun') {
            $call = 'bool ready = TryResolveRemoteGunEffectAnchor(slot, hand != 0, TalkingGunWire.GunId,'
            if (!$body.Contains($call)) { throw 'TalkingGun W4 anchor call' }
            $body = $body.Replace($call, $call.Replace('TryResolveRemoteGunEffectAnchor','TryGetRemoteGunEffectAnchor'))
        }
        if ($name -cin 'GuideDeathReplay','ConvictDeathReplay') {
            $body = $body.Replace("$ref.AbortIfCurrent(lease);","if ($key == lease) $key = null;").Replace(
                "$ref.ReleaseCurrent();", "$key = null;").Replace('terminalReplaySettlement.AbortReplay();',
                'clientEndingReplayAborted = true;').Replace('terminalReplaySettlement.ClearReplayAbort();','clientEndingReplayAborted = false;')
            if ($name -ceq 'GuideDeathReplay') {
                $body = $body.Replace('guideEndingLease.StartPrepared(this, lease);',
                    "guideEndingReplay = lease;`n            guideEndingReplays++;`n            lease.Coroutine = StartCoroutine(RunGuideEndingReplay(lease));")
            } else { $body = $body.Replace('convictEndingLease.Register(lease);','convictEndingReplay = lease;') }
        }
        $body
    }
    if ((($original -replace '\r','') -join '|') -cne (($restored -replace '\r','') -join '|')) {
        throw "$name non-field member changed"
    }
    foreach ($r in $new.DescendantTokens()) {
        if ($r.ValueText -cin $transfer.Name -and $r.Parent.Kind() -eq 'IdentifierName' -and
            -not $r.Parent.Parent.ToString().EndsWith(".$owner.$($r.ValueText)") -and
            $r.Parent.Parent.ToString() -cne "$owner.$($r.ValueText)") { throw "unqualified $r" }
    }
    $before += $a.Count; $after += $b.Count; $moved += $nested.Count
    $patches += [regex]::Matches($source,'harmony\.Patch\(').Count
    $members += $tail.ToString()
    $members += $new.Members | Where-Object { $_ -in $physical.Node -or $_.Identifier.ValueText -cin $selected } | ForEach-Object { $_.ToString() }
    $identity += "Check(!ReferenceEquals(a.$owner,b.$owner));"
    foreach ($v in $nested | Where-Object Sig -match 'readonly') {
        $identity += "Check(!ReferenceEquals(a.$owner.$($v.Name),b.$owner.$($v.Name)));"
    }
    if ($name -eq 'GunonDeathReplay') {
        $anchors = @(
            '// Native MoveNext(false) is the only successful completion. Its own final step has',
            'if (endingLease == null) return true;',
            'if (!lease.Driver.Tick(allowAdvance: false)) gunonReplayFinished.Add(lease);',
            'if (lease.Finished) return;',
            'if (!lease.CameraLost && gm.MainCameraController != null && gm.MainCameraController.ManualControl',
            'if (!completed || lease.EndingFailed) { if (!lease.EndingHandedOff) RestoreGunonReplayGlobals(lease); }',
            'actor.aiAnimator.FacingDirection = GunonAuthoredFacingDirection;',
            'object pending = GunonUnscaledWait(ending.Current);',
            'bool running;
                try { running = ending.MoveNext(); }
                catch (Exception error)
                {
                    throw new InvalidOperationException(
                        "BulletPastRoomController.TriggerBulletmanEnding_CR failed on its first step", error);
                }'
        )
        foreach ($s in $anchors) { if (!($source -replace '\r','').Contains(($s -replace '\r',''))) { throw "Missing Gunon mutation $s" } }
    }
    if ($name -eq 'RocketSync') {
        foreach ($key in 'RocketFrame','RocketTemplateKey','ResolveRocketTemplate') {
            $projection = $new.Members | Where-Object { $_.Identifier.ValueText -ceq $key }
            if (!$projection -or $projection.ToString().Contains("$owner.")) { throw "Rocket projection $key" }
        }
    }
    "$name $($a.Count) -> $($b.Count), moved $($nested.Count)"
}
Same "$before/$after/$moved/$patches" '88/37/59/27' 'totals'

# W14: the real per-plugin binding is in ResultRestart; the former core's state
# API now lives on the namespace-level coordinator. Project both in their scopes.
$bridge = Plugin ([IO.File]::ReadAllText((Resolve-CurrentSource 'EtgMultiplayerResultRestart.cs')))
$binding = @($bridge.Members.Where({$_.Identifier.ValueText -ceq 'clientEndingReplayAborted' -or
    ($_.Kind().ToString() -eq 'FieldDeclaration' -and $_.Declaration.Variables.Identifier.ValueText -ccontains 'terminalReplaySettlement')}) | ForEach-Object ToString)
Same $binding @('private readonly TerminalVictoryCoordinator terminalReplaySettlement = new TerminalVictoryCoordinator();',
    'private bool clientEndingReplayAborted { get { return terminalReplaySettlement.ReplayAborted; } }') 'W14 settlement binding'
$members += $binding
$coordinator = Get-K2Type ([IO.File]::ReadAllText((Resolve-CurrentSource 'EtgMultiplayerTerminalCoordination.cs'))) 'TerminalVictoryCoordinator'
Same $coordinator.Modifiers.ToString() 'internal sealed' 'W14 coordinator visibility'
$stateApi = foreach ($key in 'ReplayAborted','Phase','AbortReplay','ClearReplayAbort','AcceptLifecyclePhase','ResetSettlementPhase') {
    $hit = @($coordinator.Members.Where({ $_.Identifier.ValueText -ceq $key }))
    if ($hit.Count -ne 1) { throw "W14 coordinator member: $key" }
    $hit[0].ToString()
}
$coordinatorSlice = "$($coordinator.Modifiers) class $($coordinator.Identifier) {" + ($stateApi -join [Environment]::NewLine) + '}'

# Only external collaborators are stubbed. All tested fields, initializers, cleanup,
# finishing methods, scratch buffer and all seven hook installers come from src.
$fixture = @'
using System;
using System.Collections.Generic;
using System.Reflection;
using EtgMultiplayer;
class HealthHaver { public bool ManualDeathHandling; }
class AIActor {
    public HealthHaver healthHaver;
    public string controller;
    public object GetComponent(string name) { return controller == name ? this : null; }
}
namespace UnityEngine { public static class Object { public static int destroyed; public static void Destroy(object o) { destroyed++; } } }
public class EtgMultiplayerPlugin {
    const int MaxPeers = 3;
    class Harmony {
        public int calls;
        public void Patch(MethodInfo method, HarmonyMethod prefix=null, HarmonyMethod postfix=null,
            HarmonyMethod transpiler=null, HarmonyMethod finalizer=null) { calls++; }
    }
    class HarmonyMethod { public HarmonyMethod(MethodInfo method) {} public HarmonyMethod(Type type, string name) {} }
    class PlayerController {} class BehaviorSpeculator {} class AIBulletBank {}
    class TalkingGunModifier {} class TextBoxManager {} class SpawnManager {}
    class GameActorFreezeEffect {} class GameActorCheeseEffect {} class Quaternion {}
    MethodInfo belloPlayerFiredMethod, belloStateSetter;
    class AccessTools {
        public static MethodInfo PropertyGetter(Type t,string n) { return Method(t,n); }
        public static MethodInfo Method(Type t, string n, Type[] args = null) { return typeof(object).GetMethod("ToString"); }
    }
    class GuidePastController {} class ConvictPastController {} class BulletPastRoomController {}
    class GameStatsManager {} class GungeonFlags {} class CharacterSpecificGungeonFlags {}
    class PlayableCharacters {} class TrackedStats {}
    static MethodInfo GuideEndingRoutine=AccessTools.Method(null,null), ConvictEndingRoutine=GuideEndingRoutine,
        GunonDeathRoutine=GuideEndingRoutine, GunonEndingRoutine=GuideEndingRoutine;
    class BossNativePresentationDriver {
        public enum Exit { Completed, Aborted }
        public int Steps, aborts;
        public Exception Error;
        public void Abort() { aborts++; }
    }
    class Lease {
        public bool Finished, NativeVictoryReached, EndingFailed, EndingHandedOff;
        public int Token;
        public object Coroutine, Actor;
        public BossNativePresentationDriver Driver = new BossNativePresentationDriver();
    }
    class GuideEndingReplayLease : Lease {}
    class ConvictEndingReplayLease : Lease {}
    class GunonReplayLease : Lease {}
    bool victorySettlementRequested;
    object RunGuideEndingReplay(GuideEndingReplayLease lease) { return lease; }
    object StartCoroutine(object coroutine) {
        if (!ReferenceEquals(guideEndingReplay,coroutine)) throw new Exception("guide lease not registered before native start");
        return coroutine;
    }
    int restores, victories, retired;
    void StopCoroutine(object c) {}
    void TryCompleteClientVictory() { victories++; }
    void RestoreGuideEnding(Lease l) { restores++; }
    void RestoreConvictEnding(Lease l) { restores++; }
    void RestoreGunonReplayGlobals(Lease l) { restores++; }
    void DestroyConvictAnchor(Lease l) {}
    enum RetiringVisualReason { ClipDone, Reset, Timeout }
    void RetireBossBody(object actor,int token,RetiringVisualReason reason) { retired++; }
    void LogBoth(string msg) {}

    class GullOutroSource {} class GullOutroPending {} class GatlingGullOutroDoer {}
    class GullOutroWire { public const int MaxParts=8; public struct Part {} }
    class GullOutroReplica {
        public Dictionary<byte,tk2dSprite> birds = new Dictionary<byte,tk2dSprite>();
        public object lifetime;
        public tk2dSprite body,shadow;
    }
    void DestroyChargeSprite(tk2dSprite s) {}
    static EtgMultiplayerPlugin Instance;
    bool sessionStarted, IsClient, hosting;
    public class GameObject {
        public string name;
        public GameObject transform { get { return this; } }
        public Vector3 position;
        public T GetComponent<T>() where T:new() { return new T(); }
    }
    struct Vector2 { public static Vector2 one; }
    public struct Vector3 {
        public float sqrMagnitude;
        public static Vector3 operator -(Vector3 a, Vector3 b) { return a; }
    }
    class EnemyState {
        public EnemyState actor, healthHaver;
        public GameObject transform;
        public bool IsDead;
        public string guid;
    }
    Dictionary<int,EnemyState> enemyStates = new Dictionary<int,EnemyState>();
    class tk2dSprite {
        public GameObject gameObject = new GameObject();
        public tk2dSprite renderer,attachParent;
        public bool enabled;
        public void DetachRenderer(tk2dSprite s) {}
    }
    class BaseShopController {} class BelloRemoteFiring {} class BelloReactionFrame {} struct BelloFiringFact {}
    class BelloBinding {
        public bool PresentationOwned,AnimatorEnabled,SpriteAnimatorEnabled,enabled;
        public BelloBinding Keeper, aiAnimator, spriteAnimator, bulletBank;
        public object FixedPlayerRigidbody,Target;
    }
    class Gun {} class TalkingGunSource {}
    class TalkingGunWire { public struct Frame {} }
    class TalkingGunView {
        public TalkingGunView Visual { get { return this; } }
        public int clears;
        public void Clear() { clears++; }
    }
    struct SpawnFrame { public int id; public Vector2 scale; public string template, ownerGuid; }
    class HostRocket { public SpawnFrame frame; public SkyRocket rocket; } class RocketVisual {} class RocketEnd {} class RocketTemplateKey {} class SkyRocket { public int GetInstanceID() { return 7; } }
    class SceneAssetCache<TKey,T> { public void Clear() {} }
    void DestroyRocketVisual(int id) { rocketVisuals.Remove(id); }
    class StatusCrystalsWire { public struct Record {} }
    class StatusCrystalHost {}
    class StatusCrystalClient { public tk2dSprite sprite; public object instance; }

    // PRODUCT
    static int checks;
    static void Check(bool ok) { if (!ok) throw new Exception("K2 check " + (checks+1)); checks++; }
    public static int Test() {
        var a = new EtgMultiplayerPlugin();
        var b = new EtgMultiplayerPlugin();
        // IDENTITY
        var actor = new AIActor { controller = "GunonDeathController" };
        Check(!HasManualDeathShow(null) && !HasManualDeathShow(actor));
        actor.healthHaver = new HealthHaver();
        Check(!HasManualDeathShow(actor));
        actor.controller = "BossFinalConvictDeathController"; Check(HasManualDeathShow(actor));
        actor.healthHaver.ManualDeathHandling = true;
        actor.controller = "BossFinalGuideDeathController"; Check(HasManualDeathShow(actor));
        actor.controller = "GunonDeathController"; Check(HasManualDeathShow(actor));
        actor.controller = "Unrelated"; Check(!HasManualDeathShow(actor));
        var h = new Harmony();
        a.InstallGuideReplayHooks(h); Check(h.calls == 5);
        a.InstallConvictReplayHooks(h); Check(h.calls == 9);
        a.InstallGunonReplayHooks(h); Check(h.calls == 10);
        a.InstallBelloReactionHooks(h); Check(h.calls == 19);
        a.InstallTalkingGunHooks(h); Check(h.calls == 24);
        a.InstallRocketSyncHooks(h); Check(h.calls == 27);
        a.InstallStatusCrystalHooks(h); Check(h.calls == 31);
        Check(a.guideDeathReplayTailState.guideReplayHooksInstalled && !b.guideDeathReplayTailState.guideReplayHooksInstalled);
        Check(a.convictDeathReplayTailState.convictReplayHooksInstalled && !b.convictDeathReplayTailState.convictReplayHooksInstalled);
        Check(a.gunonReplayHooksInstalled && !b.gunonReplayHooksInstalled);

        var guide = new GuideEndingReplayLease { NativeVictoryReached=true };
        a.guideEndingLease.StartPrepared(a,guide);
        Check(a.guideEndingReplay == guide && a.guideDeathReplayTailState.guideEndingReplays == 1 && guide.Coroutine == guide);
        a.FinishGuideEndingReplay(guide,BossNativePresentationDriver.Exit.Completed);
        a.FinishGuideEndingReplay(guide,BossNativePresentationDriver.Exit.Completed);
        a.ClearGuideReplays(); a.ClearGuideReplays();
        Check(a.victories==1 && a.restores==1 && guide.Finished && a.guideEndingReplay==null);
        Check(a.guideDeathReplayTailState.guideEndingAborted==0);
        var convict = new ConvictEndingReplayLease();
        a.convictEndingLease.Register(convict);
        a.ClearConvictReplays(); a.ClearConvictReplays();
        Check(convict.Driver.aborts==1 && a.convictEndingReplay==null && a.restores==2 && a.victories==2);
        Check(a.convictDeathReplayTailState.convictEndingAborted==1 && !a.clientEndingReplayAborted);
        var gunon = a.gunonReplayLeases[1] = new GunonReplayLease { Token=1 };
        a.FinishGunonReplay(gunon,BossNativePresentationDriver.Exit.Completed);
        a.FinishGunonReplay(gunon,BossNativePresentationDriver.Exit.Completed);
        a.gunonReplayLeases[2] = new GunonReplayLease { Token=2 };
        a.gunonDeathReplayTailState.gunonReplayMoveNextDepth = 2;
        a.ClearGunonReplays(); a.ClearGunonReplays();
        Check(a.gunonDeathReplayTailState.gunonReplayCompleted==1 && a.gunonDeathReplayTailState.gunonReplayAborted==1);
        Check(a.gunonDeathReplayTailState.gunonReplayMoveNextDepth==0 && a.retired==2 && a.restores==3);
        Check(a.gunonReplayHooksInstalled && h.calls==31);
        var gull = a.gullOutroTailState;
        gull.gullOutroPending[1]=new GullOutroPending(); gull.gullOutroAt=2;
        a.gullOutroReplicas[1]=new GullOutroReplica();
        a.ClearGullOutro(); a.ClearGullOutro();
        Check(gull.gullOutroPending.Count==0 && gull.gullOutroAt==0 && a.gullOutroReplicas.Count==0);
        Check(ReferenceEquals(gull.gullPartBuffer.Get(2),gull.gullPartBuffer.Get(2)));
        var bello = a.belloReactionTailState;
        bello.belloFiringSequence=5; bello.belloRemoteStealFailedSeq[2]=3;
        a.ClearBelloReactions(); a.ClearBelloReactions();
        Check(bello.belloFiringSequence==0 && bello.belloRemoteStealFailedSeq.Count==0);
        var talk = a.talkingGunTailState;
        Check(talk.talkingGunViews.GetLength(0)==MaxPeers+1 && talk.talkingGunViews.GetLength(1)==2);
        var view=talk.talkingGunViews[MaxPeers,1]=new TalkingGunView();
        talk.talkingGunSent[0]=true; talk.talkingGunSequence=4;
        a.ClearTalkingGun(); a.ClearTalkingGun();
        Check(view.clears==1 && talk.talkingGunViews[MaxPeers,1]==null && !talk.talkingGunSent[0] && talk.talkingGunSequence==4);
        var rocket = a.rocketSyncTailState;
        Instance = a;
        a.hosting = a.sessionStarted = true;
        NetworkRocketSpawnPostfix(new GameObject(), new GameObject());
        Check(a.hostRockets[7].frame.id==1 && rocket.nextRocketId==2 && b.rocketSyncTailState.nextRocketId==1);
        rocket.rocketSendTimer=3;
        var teammate=new tk2dSprite();
        rocket.teammateShotVisualPool.Push(teammate);
        Check(rocket.neutralShotVisualPool.Count==0);
        rocket.neutralShotVisualPool.Push(new tk2dSprite());
        Check(ReferenceEquals(rocket.teammateShotVisualPool.Peek(),teammate));
        a.ClearRocketState(); a.ClearRocketState();
        Check(rocket.nextRocketId==1 && rocket.rocketSendTimer==0 && rocket.neutralShotVisualPool.Count==1);
        a.ClearTeammateShotVisualPool(); a.ClearTeammateShotVisualPool();
        Check(rocket.teammateShotVisualPool.Count==0 && rocket.neutralShotVisualPool.Count==0 && UnityEngine.Object.destroyed==2);
        var crystals = a.statusCrystalsTailState;
        crystals.statusCrystalSequence=8; crystals.statusCrystalNextInstance=4; crystals.statusCrystalSampleTimer=1;
        crystals.statusCrystalGone.Add(new GameObject()); crystals.statusCrystalQueue.Add(new StatusCrystalsWire.Record());
        a.ClearStatusCrystals(); a.ClearStatusCrystals();
        Check(crystals.statusCrystalSequence==0 && crystals.statusCrystalNextInstance==0 && crystals.statusCrystalSampleTimer==0);
        Check(crystals.statusCrystalGone.Count==0 && crystals.statusCrystalQueue.Count==0);
        return checks;
    }
}
'@
$fixture = $fixture.Replace('// PRODUCT', ($members -join [Environment]::NewLine)).Replace('// IDENTITY', ($identity -join [Environment]::NewLine))
$fixture += [Environment]::NewLine + $coordinatorSlice + [Environment]::NewLine + $deathSlice
Add-Type -TypeDefinition $fixture -CompilerOptions '/langversion:5','/nowarn:0649,0169,0414' -ErrorAction Stop
$count = [EtgMultiplayerPlugin]::Test()
"PASS K2 88 -> 37 (-51), 59 migrated / 8 owners, $patches patch sites / 31 simulated calls, $count offline C# 5 checks"
