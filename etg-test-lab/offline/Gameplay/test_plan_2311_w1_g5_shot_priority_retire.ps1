#requires -Version 7.0
# Actual host/typed port, pool, wire and standalone scheduler; only the managed
# Unity and transport boundary is shared with the W20-12 in-memory fixture.
$ErrorActionPreference = 'Stop'
$root = ([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..')))
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll')
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')
$opt = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion([Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
function Tree([string]$text, [string]$path) {
    $t = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($text, $opt, $path)
    $errors = @($t.GetDiagnostics() | Where-Object Severity -eq Error)
    if ($errors.Count) { throw "C# 5 syntax: $errors" }
    $t
}
function Source([string]$path) { Tree ([IO.File]::ReadAllText((Join-Path $root $path))) $path }
function Body($tree, [string]$name) {
    $type = @($tree.GetRoot().Members[0].Members | Where-Object { $_.Identifier.ValueText -ceq $name })
    if ($type.Count -ne 1) { throw "Missing or ambiguous type $name" }
    $type[0]
}
function Pieces($type, [string[]]$names) {
    $seen = @{}
    foreach ($member in $type.Members) {
        $keys = if ($member -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) { $member.Declaration.Variables.Identifier.ValueText } else { $member.Identifier.ValueText }
        $match = @($keys | Where-Object { $_ -cin $names })
        if ($match.Count -gt 0) {
            foreach ($key in $match) { $seen[$key] = $true }
            $member.ToString()
        }
    }
    foreach ($n in $names) { if (-not $seen.ContainsKey($n)) { throw "Missing actual $($type.Identifier).$n" } }
}
$weapons = 'src/Gameplay/ItemsAndOther/Weapons'
$flow = Source "$weapons/EtgMultiplayerPlayerShotProduction.cs"
$oldHost = Source "$weapons/EtgMultiplayerWeapons.cs"
if (($flow.GetRoot().Members[0].Members.Identifier.ValueText -join ',') -cne 'PlayerShotProductionFlow' -or
    (Body $flow PlayerShotProductionFlow).Modifiers.ToString() -cne 'internal sealed') { throw 'Not the standalone production flow' }
if (($oldHost.GetRoot().Usings | ForEach-Object ToString) -join ',' -cne
    'using System;,using System.Collections;,using System.Collections.Generic;,using System.Globalization;,using System.Net;,using System.Text;,using Dungeonator;,using HarmonyLib;,using UnityEngine;') { throw 'Weapons host import context changed' }
if (($flow.GetRoot().Usings | ForEach-Object ToString) -join ',' -cne 'using System;,using System.Collections.Generic;,using UnityEngine;') { throw 'Production file import context changed' }
# Compile every bridge as written, including the original members used by reflection.
$hostType = Body $oldHost EtgMultiplayerPlugin
$tail = $false
$bridge = @(foreach ($member in $hostType.Members) {
    if ($tail) { $member.ToString() }
    elseif ($member -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and 'LifeOrbGunId' -cin $member.Declaration.Variables.Identifier.ValueText) { $tail = $true }
})
if (!$tail -or !$bridge.Count) { throw 'Production bridges absent' }
# No new direct holder beside the original pool/index/gate; their allocations retain that order.
$direct = @($hostType.Members | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and
    'static' -cnotin $_.Modifiers.ValueText -and 'const' -cnotin $_.Modifiers.ValueText })
$init = @($direct | ForEach-Object { $_.Declaration.Variables } | Where-Object Initializer | ForEach-Object { $_.Identifier.ValueText })
$names = @($init | Where-Object { $_ -cin @('productionPool','playerShotProduction','shotCapture') })
if (($names -join ',') -cne 'productionPool,playerShotProduction,shotCapture') { throw "Changed producer initialization order: $names" }
$mutableStatic = @((Body $flow PlayerShotProductionFlow).Members | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and
    'static' -cin $_.Modifiers.ValueText -and 'const' -cnotin $_.Modifiers.ValueText })
if ($mutableStatic.Count) { throw 'Producer stores cross-instance state' }
$native = Body (Source 'src/Gameplay/Combat/EtgMultiplayerPlayerShots.cs') EtgMultiplayerPlugin
$lease = Body (Source "$weapons/EtgMultiplayerBigShotgun.cs") EtgMultiplayerPlugin
$nativeMembers = Pieces $native @(
    'ValidatePlayerShotFrames','MsgPlayerShots','MsgPlayerShotEnds','PlayerShotRecordSize','PlayerShotTerminalReplay','PlayerShotDerivedVisual','PlayerShotReplayWindow',
    'TeammateShotCapacity','EndedShotsPerSlotCapacity','SlotEndedShots','endedTeammateShotsBySlot','CreateEndedTeammateShotsBySlot',
    'MarkTeammateShotEnded','IsTeammateShotEnded','ClearEndedTeammateShotsForSlot','localPlayerShots','pendingPlayerShotReplays','pendingPlayerShotEnds','playerShotLifecycleCounters','PlayerShot',
    'PlayerShotSendDecision','PlayerShotSendState','ShotSendReasons','shotSendReasons','shotSpriteOnly','LinearShotModel',
    'PlayerShotModelKeepaliveSeconds','PlayerShotModelWarmupSeconds','PlayerShotModelWarmupCount','PlayerShotModelAngleThreshold',
    'PlayerShotModelMinCorrection','PlayerShotModelVelocityAbsolute','PlayerShotModelVelocityFraction',
    'PlayerShotModelMaxBounceReanchors','PlayerShotModelMinBounceReanchorInterval',
    'DecidePlayerShotSend','ClassifyShotDecision','PlayerShotAppearanceChanged','PlayerShotModelColorKey',
    'PlayerShotCorrectionThreshold','PlayerShotVelocityChanged','ShotVelocityDeltaExceeded','PlayerShotAngleDelta',
    'ResetTeammateShot','PlayerShotKey','BuildPlayerShotPacket','CaptureLocalPlayerShot','CapturePlayerShotNative','PlayerShotCaptureCurrent',
    'ForgetLocalPlayerShot','PlayerShotOwnerChanging','playerShotFramesSent','playerShotReplayFramesSent','playerShotModelCreated','playerShotModelScanTicks'
)
$leaseMembers = Pieces $lease @('PlayerShotHeaderSize','PlayerShotSourceOffset','PlayerShotOwnerLease','playerShotOwners','playerShotLifetime',
    'playerShotSourceClock','localPlayerShotOwner','PlayerShotSourceClockCore','ShotLeasePort','PlayerShotLeasePort','PlayerShotPeer',
    'PlayerShotOwnerContextCurrent','PlayerShotOwnerCurrent','PrepareLocalPlayerShotOwner','BuildPlayerShotHeader','WritePlayerShotHeader',
    'BuildPlayerShotEndsPacket','SourceMillisNow')
$parts = [Collections.Generic.List[Microsoft.CodeAnalysis.SyntaxTree]]::new()
$parts.Add($flow)
$parts.Add((Source 'src/Networking/PlayerShotShapeWire.cs'))
$wireFields = Pieces (Body (Source 'src/Networking/EtgMultiplayerProtocol.cs') WireProtocol) @('Magic','Revision','DatagramBudget','EnvelopeSize','MaxInnerPayload')
$parts.Add((Tree ('namespace EtgMultiplayer { public static partial class WireProtocol {' + ($wireFields -join [char]10) + [char]10 + '} }') 'ShotWirePins.cs'))
$parts.Add((Source "$weapons/EtgMultiplayerPlayerShotLease.cs"))
$parts.Add((Source 'src/Networking/EtgMultiplayerProjectileWire.cs'))
$parts.Add((Source 'src/Networking/EtgMultiplayerCompatShotShellWire.cs'))
$parts.Add((Source 'src/Gameplay/Combat/EtgMultiplayerPlayerShotLifecycleCountersCore.cs'))
$parts.Add((Source 'src/Presentation/EtgMultiplayerAuthoredAudioDelivery.cs'))
$audioMembers = Pieces (Body (Source 'src/Presentation/EtgMultiplayerAuthoredAudioPlayerImpactCapture.cs') EtgMultiplayerPlugin) @(
    'ProjectileAudioBorrow','projectileAudioBorrows','projectileAudioPendingPool','ProjectileAudioBirth','ProjectileAudioReservedWire')
$members = @($bridge) + @($nativeMembers) + @($leaseMembers) + @($audioMembers)
$parts.Add((Tree ("using System;`nusing System.Collections.Generic;`nusing UnityEngine;`nnamespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {`n" + ($members -join "`n") + "`n} }") 'ProductionBridgesAndCapture.cs'))

$remove = @(Pieces (Body $flow PlayerShotProductionFlow) @('RemovePlayerShotProduction'))
if ($remove.Count -ne 1 -or $remove[0] -match '\b(?:for|foreach|while)\s*\(|\.\s*(?:IndexOf|FindIndex|Contains)\s*\(') {
    throw 'Retirement must use the indexed owner, never a replay search'
}
function Assert-G5InstalledGuard($method) {
    $tries = @($method.Body.DescendantNodes() | Where-Object {
        if ($_ -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.TryStatementSyntax]) { return $false }
        $statements = @($_.Block.Statements)
        @($statements | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.TryStatementSyntax] -and
            @($_.Block.Statements | Where-Object {
                ($_.DescendantTokens().Text -join '') -ceq 'result=p.Send(packet,recipient.handle);'
            }).Count -eq 1
        }).Count -eq 1
    })
    if($tries.Count -ne 1){throw 'G5 SEND: expected one genuine protected transport call'}
    $statements = @($tries[0].Block.Statements)
    $loops = @(for($i=0;$i -lt $statements.Count;$i++){
        $node = $statements[$i]
        if($node -is [Microsoft.CodeAnalysis.CSharp.Syntax.ForStatementSyntax] -and
            $node.Condition.ToString() -ceq 'i < batch.Count'){$i}
    })
    if($loops.Count -ne 1 -or $statements[$loops[0]+1] -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.TryStatementSyntax]){
        throw 'G5 SEND: genuine row preflight must precede transport'
    }
    $steps=@($statements[$loops[0]].Statement.Statements)
    if($steps.Count -lt 2 -or ($steps[0].DescendantTokens().Text -join '') -cne 'varsent=sendTickets[i];' -or
        ($steps[1].DescendantTokens().Text -join '') -cne 'if(!sent.Installed(p))return;'){
        throw 'G5 SEND: each row must require Installed before transport'
    }
}
$flush = @(Pieces (Body $flow PlayerShotProductionFlow) @('FlushPlayerShotProduction'))
if($flush.Count -ne 1){throw 'Expected unique active send method'}
$flushNode = [Microsoft.CodeAnalysis.CSharp.SyntaxFactory]::ParseMemberDeclaration($flush[0])
Assert-G5InstalledGuard $flushNode
$guard = 'if (!sent.Installed(p)) return;'
if([regex]::Matches($flush[0],[regex]::Escape($guard)).Count -ne 1){throw 'Ambiguous Installed guard mutation'}
$unverified = [Microsoft.CodeAnalysis.CSharp.SyntaxFactory]::ParseMemberDeclaration($flush[0].Replace($guard,'if (!sent.Installed(p)) continue;'))
try { Assert-G5InstalledGuard $unverified; throw 'Deleted row abort was not detected' }
catch { if($_.Exception.Message -notlike 'G5 SEND:*'){throw} }
$fixturePath = Join-Path $PSScriptRoot '../Networking/test_t3_p3_w20_12.ps1'
$tokens = $parseErrors = $null
$fixtureAst = [System.Management.Automation.Language.Parser]::ParseFile($fixturePath,[ref]$tokens,[ref]$parseErrors)
$literal = @($fixtureAst.EndBlock.Statements | Where-Object {
    $_ -is [System.Management.Automation.Language.AssignmentStatementAst] -and $_.Left.VariablePath.UserPath -ceq 'fixture'
})
if ($parseErrors.Count -or $literal.Count -ne 1 -or
    $literal[0].Right.Expression.StringConstantType -ne 'SingleQuotedHereString') { throw 'Missing unique offline Unity/transport fixture data' }
$fixture = $literal[0].Right.Expression.Value
$probe = 'physicalSends++;lastType=packet[4];'
if ([regex]::Matches($fixture,[regex]::Escape($probe)).Count -ne 1) { throw 'Transport observation boundary changed' }
$fixture = $fixture.Replace($probe, 'ObserveG5(packet, peer);' + $probe)
$identity = 'public override int GetHashCode() {return id;}'
if ([regex]::Matches($fixture,[regex]::Escape($identity)).Count -ne 1) { throw 'Missing peer identity fixture' }
$shots=Body (Source 'src/Gameplay/Combat/EtgMultiplayerPlayerShots.cs') EtgMultiplayerPlugin
$realShot=@(Pieces $shots @('PlayerShot'))
if($realShot.Count -ne 1){throw 'Expected production PlayerShot to observe searches'}
$bridgeText=$parts[$parts.Count-1].GetRoot().ToFullString()
if([regex]::Matches($bridgeText,[regex]::Escape($realShot[0])).Count -ne 1){throw 'Expected real native shot observation seam'}
$shotProbe=$realShot[0].Insert($realShot[0].IndexOf('{')+1,
    ' internal static int scans; public override bool Equals(object o){scans++;return ReferenceEquals(this,o);} public override int GetHashCode(){return base.GetHashCode();}')
$parts[$parts.Count-1]=Tree ($bridgeText.Replace($realShot[0],$shotProbe)) 'ObservedBridges.cs'
$parts.Add((Tree $fixture 'W2012Boundary.cs'))
$parts.Add((Tree @'
using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
namespace EtgMultiplayer {
    public partial class EtgMultiplayerPlugin {
        private const bool p16SoleArt = false; // G5 exercises normal projectile body art.
        private readonly List<string> g5Trace = new List<string>();
        private readonly List<string> g5Violations = new List<string>();
        private readonly HashSet<int> g5RelayPoses = new HashSet<int>(), g5RelayEnds = new HashSet<int>();
        private bool g5WatchRelay;
        private static readonly FieldInfo G5Tickets = typeof(PlayerShotProductionFlow).GetField("playerShotTargetScratch", BindingFlags.Instance|BindingFlags.NonPublic);
        private void G5Observe(bool ok, string what) {
            if(ok) checks++; else g5Violations.Add(what);
        }
        private static uint G5WireId(byte[] bytes, int length, int count, int row) {
            int header=PlayerShotHeaderSize;
            if(row==0 || (bytes[6]&128)==0) return BitConverter.ToUInt32(bytes, header+row*PlayerShotRecordSize);
            int prefix=header+PlayerShotRecordSize;
            ushort mask=BitConverter.ToUInt16(bytes,prefix);
            if((mask&1)==0) return BitConverter.ToUInt32(bytes,header);
            int stride=(length-prefix-2)/(count-1);
            return BitConverter.ToUInt32(bytes,prefix+2+(row-1)*stride);
        }
        private void ObserveG5(byte[] bytes, PeerHandle peer) {
            int count = bytes[6] & 127;
            bool ending=bytes[4]==MsgPlayerShotEnds;
            G5Observe(count>0 && count<=(ending ? 240 : 20), "batch bounds");
            g5Trace.Add((ending ? "E" : "F") + BitConverter.ToUInt32(bytes, PlayerShotHeaderSize));
            if(!ending) {
                uint sample=BitConverter.ToUInt32(bytes,PlayerShotSourceOffset);
                var tickets=(PlayerShotProductionFlow.Entry.SendTicket[])G5Tickets.GetValue(ShotProduction);
                for(int i=0;i<count;i++) {
                    var t=tickets[i];
                    G5Observe(t.Installed(this) && t.destination.handle.Equals(peer) && t.entry.entry.sampleMillis==sample &&
                        t.entry.entry.id==G5WireId(bytes,EnvelopeCodec.Length,count,i), "installed recipient, ID and sample for every sent row");
                }
            }
            if(g5WatchRelay && bytes[5]==3 && count==1 && BitConverter.ToUInt32(bytes,PlayerShotHeaderSize)==4u) {
                int slot=peer.GetHashCode()-100;
                G5Observe(slot==1||slot==2,"terminal relay never echoes to its origin");
                if(ending) {
                    G5Observe(BitConverter.ToUInt32(bytes,8)==6u && BitConverter.ToUInt32(bytes,PlayerShotSourceOffset)==222u,
                        "E4 retains the relay end sequence and sample");
                    G5Observe(g5RelayPoses.Contains(slot)&&g5RelayEnds.Add(slot),"only one first E4 after the same recipient's terminal F4");
                } else {
                    G5Observe((bytes[PlayerShotHeaderSize+9]&PlayerShotTerminalReplay)!=0 && g5RelayPoses.Add(slot),
                        "transport sees actual terminal F4 once per recipient");
                }
            }
        }
        private void CheckG5Observation() {
            Check(g5Violations.Count==0,"physical send violations: "+string.Join("; ",g5Violations.ToArray()));
        }
        private static readonly MethodInfo G5Queue = typeof(PlayerShotProductionFlow).GetMethod("QueuePlayerShotEnd", BindingFlags.Instance|BindingFlags.NonPublic);
        private static readonly MethodInfo G5Flush = typeof(PlayerShotProductionFlow).GetMethod("FlushPlayerShotProduction", BindingFlags.Instance|BindingFlags.NonPublic);
        private PlayerShotOwnerLease G5Remote(Peer src) {
            PlayerShotOwnerLease owner = new PlayerShotOwnerLease { owner=src,lifetime=playerShotLifetime,session=wireSessionId,
                epoch=sessionEpoch,floor=hostFloorCounter,slot=src.assignedSlot,binding=src.originBinding };
            playerShotOwners[src.assignedSlot] = owner;
            return owner;
        }
        private void G5End(Peer destination, PlayerShotOwnerLease owner, Peer origin, uint id, uint sequence) {
            G5Queue.Invoke(ShotProduction,new object[]{new PlayerShotProductionPort(this),CapturePlayerShotTarget(destination),
                owner,origin==null ? null : CapturePlayerShotTarget(origin),id,sequence,sequence,false});
        }
        private PlayerShotProductionEntry G5Make(uint id, uint sample) {
            PlayerShotProductionEntry e=productionPool.Reserve(PlayerShotKey(0,id),true);
            Check(e!=null,"reserve");
            e.local.frame.projectile=Make(false);e.local.frame.kind=1;e.local.frame.id=id;
            e.local.ownerLease=localPlayerShotOwner;e.local.frame.scale=Vector2.one;
            Check(RegisterPlayerShotProduction(e,playerShotProductionContext),"publish");
            e.sampleMillis=sample;
            productionPool.Unpin(e.Ticket);
            return e;
        }
        private static EtgMultiplayerPlugin G5Setup(bool peers) {
            var h=new EtgMultiplayerPlugin();
            if(peers) { h.Join(1); h.Join(2); h.Join(3); }
            h.Step();
            return h;
        }
        private void G5OldEnds() {
            foreach(var origin in remotePlayers.Values) G5Remote(origin);
            foreach(var recipient in remotePlayers.Values) {
                G5End(recipient,localPlayerShotOwner,null,500,1);
                foreach(var origin in remotePlayers.Values) {
                    if(origin==recipient)continue;
                    G5End(recipient,playerShotOwners[origin.assignedSlot],origin,(uint)(500+origin.assignedSlot),1);
                }
            }
            G5Flush.Invoke(ShotProduction,new object[]{new PlayerShotProductionPort(this),new List<PlayerShotProductionFlow.Entry.EntryTicket>(),3});
            Check(g5Trace.Count==9,"nine old-end groups must use nine idle passes: "+string.Join(",",g5Trace.ToArray()));
            g5Trace.Clear();
        }
        private static void G5Priority() {
            var control=G5Setup(true); control.G5OldEnds(); control.Step();
            Check(control.g5Trace.Count==9,"nine old-end groups must retry when idle");
            var h=G5Setup(true);h.G5OldEnds();
            var entries=new List<PlayerShotProductionEntry>();
            for(uint i=0;i<100;i++) {
                var e=h.G5Make(i+1,100+i/20);
                entries.Add(e);h.EndPlayerShotProduction(e.Ticket);
            }
            float start=Time.unscaledTime;int missed=0;
            for(int tick=0;tick<3;tick++) {
                Time.unscaledTime=start+(tick+1)*.051f;
                int before=h.g5Trace.Count;
                h.TickPlayerShotProduction(.051f);
                Check(h.g5Trace.Count-before<=12,"pass overflow");
                if(tick==0)Check(h.g5Trace.Count==12&&h.g5Trace[0]=="F1","old end starved first pose: "+string.Join(",",h.g5Trace.ToArray()));
            }
            foreach(var e in entries) {
                Check(Time.unscaledTime<e.replayUntil&&e.TargetCount==3,"terminal replay window");
                for(int j=0;j<e.TargetCount;j++)if(!e.GetTarget(j).birthSent)missed++;
            }
            Check(missed==0,"300/300 local first poses within 200ms; missed="+missed);
            h.CheckG5Observation();control.CheckG5Observation();

            var mix=G5Setup(true); var peer=mix.remotePlayers[1];
            mix.G5End(peer,mix.localPlayerShotOwner,null,2,1);
            var empty=new List<PlayerShotProductionFlow.Entry.EntryTicket>();
            G5Flush.Invoke(mix.ShotProduction,new object[]{new PlayerShotProductionPort(mix),empty,3});
            Check(mix.g5Trace.Count==1&&mix.g5Trace[0]=="E2","old end seeded at real send boundary");
            mix.g5Trace.Clear();Time.unscaledTime+=.06f;
            var a=mix.G5Make(1,1);var b=mix.G5Make(3,3);
            for(int j=0;j<a.TargetCount;j++) {
                var d=a.GetTarget(j);d.birthSent=true;d.lastFrameSentAt=Time.unscaledTime;a.SetTarget(j,d);
                d=b.GetTarget(j);d.nextFrameAt=Time.unscaledTime-1;b.SetTarget(j,d);
            }
            mix.g5WatchRelay=true;
            var org=mix.remotePlayers[3];var owner=mix.G5Remote(org);var route=mix.CapturePlayerShotTarget(org);
            byte[] row=new byte[PlayerShotHeaderSize+PlayerShotRecordSize];
            WritePlayerShotHeader(row,MsgPlayerShots,1,owner,4,4);
            ProjectileWire.WriteUInt32(row,PlayerShotHeaderSize,4);row[PlayerShotHeaderSize+8]=1;row[PlayerShotHeaderSize+9]=PlayerShotTerminalReplay;
            var accepted=new PlayerShotProductionEntry.AdmittedRows{receivedAt=Time.unscaledTime};accepted.Set(0);
            mix.EnqueuePlayerShotRelay(row,owner,route,false,accepted);
            var relay=mix.playerShotProduction[PlayerShotKey(3,4)];
            for(int j=0;j<relay.TargetCount;j++){
                var d=relay.GetTarget(j);d.nextFrameAt=Time.unscaledTime-2;relay.SetTarget(j,d);
            }
            byte[] endRow=new byte[PlayerShotHeaderSize+4];
            WritePlayerShotHeader(endRow,MsgPlayerShotEnds,1,owner,6,222);
            ProjectileWire.WriteUInt32(endRow,PlayerShotHeaderSize,4);
            mix.EnqueuePlayerShotRelay(endRow,owner,route,true,accepted);
            Check(relay.ended && relay.hasRecord && relay.TargetCount==2 &&
                (relay.record[9]&PlayerShotTerminalReplay)!=0,"real relayed end retains the pending terminal pose");
            mix.G5End(peer,mix.localPlayerShotOwner,null,5,5);
            var mixed = new List<PlayerShotProductionFlow.Entry.EntryTicket>{a.Ticket,b.Ticket,relay.Ticket};
            G5Flush.Invoke(mix.ShotProduction,new object[]{new PlayerShotProductionPort(mix),mixed,3});
            string trace=string.Join(",",mix.g5Trace.ToArray());
            Check(trace.StartsWith("E5,F4") && trace.IndexOf("F4")<trace.IndexOf("F3") &&
                trace.IndexOf("F3")<trace.IndexOf("F1") && trace.LastIndexOf("F1")<trace.LastIndexOf("E2"),
                "first ends, relay and local deadlines, refresh, then retry: "+trace);
            Check(mix.g5RelayPoses.SetEquals(new[]{1,2})&&mix.g5RelayEnds.Count==0,"terminal poses precede any E4");
            mix.g5Trace.Clear();mix.Step();
            Check(mix.g5RelayEnds.SetEquals(new[]{1,2}) &&
                mix.g5Trace.Count>=2 && mix.g5Trace[0]=="E4" && mix.g5Trace[1]=="E4",
                "next real stage promotes E4 ahead of retries for both original recipients");
            mix.CheckG5Observation();
        }
        private static void G5Retire() {
            var h=G5Setup(false);
            var tickets=new List<PlayerShotProductionFlow.Entry.EntryTicket>();
            for(uint i=1;i<=256;i++) {
                var e=h.G5Make(i,1);tickets.Add(e.Ticket);
                Check(e.replayListIndex==-1,"not queued");h.EndPlayerShotProduction(e.Ticket);
                Check(e.replayListIndex==(int)i-1,"insert index");
            }
            PlayerShot.scans=0;
            for(int i=255;i>=0;i--) {
                var t=tickets[i];h.RemovePlayerShotProduction(t);
                Check(t.entry.replayListIndex==-1&&h.pendingPlayerShotReplays.Count==i&&
                    h.playerShotProductionContext.replayEntries.Count==i&&!t.Matches(h),"reverse retirement");
            }
            Check(h.playerShotProduction.Count==0&&PlayerShot.scans==0,"stale entry or equality scans");h.PoolRestored("reverse");
            var a=h.G5Make(301,1);var b=h.G5Make(302,1);var c=h.G5Make(303,1);
            h.EndPlayerShotProduction(a.Ticket);h.EndPlayerShotProduction(b.Ticket);h.EndPlayerShotProduction(c.Ticket);
            h.RemovePlayerShotProduction(b.Ticket);
            Check(c.replayListIndex==1&&ReferenceEquals(h.pendingPlayerShotReplays[1],c.local),"swap");
            var moved=c.Ticket;h.RemovePlayerShotProduction(moved);h.RemovePlayerShotProduction(moved);
            Check(h.pendingPlayerShotReplays.Count==1&&a.replayListIndex==0,"moved and duplicate retirement");
            var context=a.context;h.ClearPlayerShotProduction();
            Check(a.replayListIndex==-1&&context.replayEntries.Count==0&&h.pendingPlayerShotReplays.Count==0&&
                h.playerShotProduction.Count==0,"clear");
            h.PoolRestored("clear");
        }
        public static string RunG5() {
            G5Priority();G5Retire();
            return "G5 PASS: checks="+checks+"; 300/300 first poses <=200ms; 256 indexed reverse retirements; idle9, terminal F4/E4 by recipient, installed rows, swap and clear";
        }
    }
}
'@ 'G5Fixture.cs'))
$refs = [Collections.Generic.List[Microsoft.CodeAnalysis.MetadataReference]]::new()
foreach ($path in ([AppContext]::GetData('TRUSTED_PLATFORM_ASSEMBLIES') -split [IO.Path]::PathSeparator)) {
    if ($path) { $refs.Add([Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($path)) }
}
$co = [Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new([Microsoft.CodeAnalysis.OutputKind]::DynamicallyLinkedLibrary).WithOptimizationLevel([Microsoft.CodeAnalysis.OptimizationLevel]::Release)
$comp = [Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create('G5_' + [guid]::NewGuid().ToString('N'), $parts, $refs, $co)
function Test-G5ReplayRemoval($compilation,$tree,[string]$methodName) {
    $semantic = $compilation.GetSemanticModel($tree)
    $methods = @($tree.GetRoot().DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and
        $_.Identifier.ValueText -ceq $methodName
    })
    if($methods.Count -ne 1){throw "Expected one replay owner method: $methodName"}
    foreach($call in $methods[0].Body.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.InvocationExpressionSyntax] -and
        $_.Expression -is [Microsoft.CodeAnalysis.CSharp.Syntax.MemberAccessExpressionSyntax] -and
        $_.Expression.Name.Identifier.ValueText -ceq 'Remove'
    }) {
        $type=$semantic.GetTypeInfo($call.Expression.Expression,[Threading.CancellationToken]::None).Type
        if(!$type -or $type.TypeKind -eq 'Error'){throw 'Unresolved replay removal receiver'}
        if($type.Name -ceq 'List' -and $type.ContainingNamespace.ToString() -ceq 'System.Collections.Generic'){return $false}
    }
    $true
}
$portTree = @($parts | Where-Object FilePath -eq 'ObservedBridges.cs')[0]
$replayGuards = @(
    @($flow,'RemovePlayerShotProduction','replays.RemoveAt(last);','replays.Remove(entry);'),
    @($portTree,'RemoveReplay','host.pendingPlayerShotReplays.RemoveAt(at);',
        'host.pendingPlayerShotReplays.Remove(host.pendingPlayerShotReplays[at]);')
)
foreach($test in $replayGuards) {
    $tree,$owner,$old,$bad=$test
    if(!(Test-G5ReplayRemoval $comp $tree $owner)){throw "Linear List.Remove in $owner"}
    $current=$tree.GetRoot().ToFullString()
    if([regex]::Matches($current,[regex]::Escape($old)).Count -ne 1){throw "Missing indexed removal in $owner"}
    $mutant=Tree ($current.Replace($old,$bad)) 'G5LinearRemoveNegative.cs'
    if(Test-G5ReplayRemoval ($comp.ReplaceSyntaxTree($tree,$mutant)) $mutant $owner) {
        throw "Linear List.Remove negative was accepted for $owner"
    }
}

$stream = [IO.MemoryStream]::new()
try {
    $emit = $comp.Emit($stream)
    if (!$emit.Success) { throw (($emit.Diagnostics | Where-Object Severity -eq Error | ForEach-Object ToString) -join [Environment]::NewLine) }
    $dll = [Reflection.Assembly]::Load($stream.ToArray())
    $dll.GetType('EtgMultiplayer.EtgMultiplayerPlugin',$true).GetMethod('RunG5').Invoke($null,@())
    'G5 mutations rejected=3 (2 replay-list lookups, 1 missing row abort)'
} finally { $stream.Dispose() }
