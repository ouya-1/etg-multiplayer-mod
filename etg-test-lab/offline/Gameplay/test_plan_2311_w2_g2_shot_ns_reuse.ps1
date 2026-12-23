#requires -Version 7.0
# Actual host/typed port, pool, wire and standalone lease policy; only the managed
# Unity and transport boundary is shared with the W20-12 in-memory fixture.
param([switch]$RestoreDetachedForget,
      [ValidateSet('None','StaleFinalRoot','ReadReusedRoot','StaleLocalTime','ResampleRelayTime')]
      [string]$Mutation='None') # In-memory negative controls only.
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
    'RelayPlayerShotPacket','ValidatePlayerShotFrames','MsgPlayerShots','MsgPlayerShotEnds','PlayerShotRecordSize','PlayerShotTerminalReplay','PlayerShotDerivedVisual','PlayerShotReplayWindow',
    'TeammateShotCapacity','EndedShotsPerSlotCapacity','SlotEndedShots','endedTeammateShotsBySlot','CreateEndedTeammateShotsBySlot',
    'MarkTeammateShotEnded','IsTeammateShotEnded','ClearEndedTeammateShotsForSlot','localPlayerShots','pendingPlayerShotReplays','pendingPlayerShotEnds','playerShotLifecycleCounters','PlayerShot',
    'PlayerShotSendDecision','PlayerShotSendState','ShotSendReasons','shotSendReasons','shotSpriteOnly','LinearShotModel',
    'PlayerShotModelKeepaliveSeconds','PlayerShotModelWarmupSeconds','PlayerShotModelWarmupCount','PlayerShotModelAngleThreshold',
    'PlayerShotModelMinCorrection','PlayerShotModelVelocityAbsolute','PlayerShotModelVelocityFraction',
    'PlayerShotModelMaxBounceReanchors','PlayerShotModelMinBounceReanchorInterval',
    'DecidePlayerShotSend','ClassifyShotDecision','PlayerShotAppearanceChanged','PlayerShotModelColorKey',
    'PlayerShotCorrectionThreshold','PlayerShotVelocityChanged','ShotVelocityDeltaExceeded','PlayerShotAngleDelta',
    'ResetTeammateShot','PlayerShotKey','BuildPlayerShotPacket','CaptureLocalPlayerShot','CapturePlayerShotNative','PlayerShotCaptureCurrent',
    'playerShotBodyRenderers','PlayerShotHasIndexedMesh','PlayerShotRendererHasGeometry',
    'SameBoundTrailArt','ReadLocalPlayerShot','ForgetLocalPlayerShot','PlayerShotOwnerChanging','playerShotFramesSent','playerShotReplayFramesSent','playerShotModelCreated','playerShotModelScanTicks'
)
$leaseMembers = Pieces $lease @('PlayerShotHeaderSize','PlayerShotSourceOffset','PlayerShotOwnerLease','playerShotOwners','playerShotLifetime',
    'playerShotSourceClock','localPlayerShotOwner','PlayerShotSourceClockCore','ShotLeasePort','PlayerShotLeasePort','PlayerShotPeer',
    'PlayerShotOwnerContextCurrent','PlayerShotOwnerCurrent','PrepareLocalPlayerShotOwner','BuildPlayerShotHeader','WritePlayerShotHeader',
    'IsCompletePlayerShotPacket','BuildPlayerShotEndsPacket','SourceMillisNow')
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
$history = Pieces (Body (Source "src/World/EtgMultiplayerWorld.cs") EtgMultiplayerPlugin) @("NegotiatedMarker77Source")
$members = @($history) + @($bridge) + @($nativeMembers) + @($leaseMembers) + @($audioMembers)
$parts.Add((Tree ("using System;`nusing System.Collections.Generic;`nusing UnityEngine;`nnamespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {`n" + ($members -join "`n") + "`n} }") 'ProductionBridgesAndCapture.cs'))

# Reuse the managed Unity renderer model; keep the real production visibility predicates.
$renderFixture = Source 'etg-test-lab/offline/Gameplay/PlayerShotProductionTests.cs'
$renderTypes = foreach ($type in @('Component','Renderer','Mesh','MeshFilter','MeshRenderer','SkinnedMeshRenderer','LineRenderer','TrailRenderer','ParticleSystem','ParticleSystemRenderMode','ParticleSystemRenderer')) {
    (Body $renderFixture $type).ToString()
}
$parts.Add((Tree ("using System.Collections.Generic; namespace UnityEngine {" + ($renderTypes -join [char]10) + "}") 'UnityRenderFixture.cs'))

$fixturePath = Join-Path $PSScriptRoot '../Networking/test_t3_p3_w20_12.ps1'
$tokens = $parseErrors = $null
$fixtureAst = [System.Management.Automation.Language.Parser]::ParseFile($fixturePath,[ref]$tokens,[ref]$parseErrors)
$literal = @($fixtureAst.EndBlock.Statements | Where-Object {
    $_ -is [System.Management.Automation.Language.AssignmentStatementAst] -and $_.Left.VariablePath.UserPath -ceq 'fixture'
})
if ($parseErrors.Count -or $literal.Count -ne 1 -or
    $literal[0].Right.Expression.StringConstantType -ne 'SingleQuotedHereString') { throw 'Missing unique offline Unity/transport fixture data' }
$fixture = $literal[0].Right.Expression.Value
# #3320-A: exercise the real frame sampler and capture/production flow. The managed
# boundary exposes a detachable child, readable body pose, and one catalog template.
$begin = $fixture.IndexOf('private static void ReadLocalPlayerShot(')
$end = $fixture.IndexOf('private static bool IsFinite(', $begin)
if ($begin -lt 0 -or $end -lt 0) { throw 'Missing fixture-only frame reader' }
$fixture = $fixture.Remove($begin,$end-$begin)
$fixture = $fixture.Replace('public struct Vector2 {', 'public struct Vector2 { public static Vector2 operator *(Vector2 v,float f){return new Vector2(v.x*f,v.y*f);} public static implicit operator Vector2(Vector3 v){return new Vector2(v.x,v.y);}')
$fixture = $fixture.Replace('public class Transform {', 'public class Transform { public Vector3 eulerAngles,lossyScale=new Vector3{x=1,y=1,z=1};')
$fixture = $fixture.Replace('public static class Mathf {', 'public static class Mathf { public static int Clamp(int x,int lo,int hi){return Math.Max(lo,Math.Min(hi,x));}')
$fixture = $fixture.Replace('public static class Time {', 'public static class Time { public static float timeScale=1;')
$fixture = $fixture.Replace('public class Projectile {', 'public static class BraveTime {public static float DeltaTime=.06f;} public static class Color {public static Color32 white=new Color32{r=255,g=255,b=255,a=255};} public class Body {public Vector2 Velocity;} public class Projectile { public void GetComponentsInChildren<T>(bool inactive,List<T> result) where T:class { result.Clear(); var body=child==null?null:child.renderer; if(body is T && (inactive || body.gameObject.activeInHierarchy)) result.Add(body as T); } public Body specRigidbody=new Body(); public bool HasDefaultTint; public Color32 DefaultTintColor; public tk2dBaseSprite child;')
$fixture = $fixture.Replace('public class tk2dBaseSprite {','public class tk2dBaseSprite {public int spriteId=331; public bool FlipX,FlipY,IsPerpendicular;public float HeightOffGround;public Renderer renderer=new Renderer();public Vector2 scale=Vector2.one; public Color32 color;')
$fixture = $fixture.Replace('PlayerShotSprite(Projectile proj){return null;}','PlayerShotSprite(Projectile proj){return proj.child;}')
$fixture = $fixture.Replace('DescribePlayerShot(Projectile proj){return null;}','DescribePlayerShot(Projectile proj){return proj.child==null?null:new NetworkProjectile{kind=2,template=38};}')

# Keep the actual encoder and observe only entries into it.
$build = @(Pieces (Body $flow PlayerShotProductionFlow) @('BuildPlayerShotProductionBatch'))
if ($build.Count -ne 1) { throw 'Missing real production encoder' }
$probe = $build[0].Insert($build[0].IndexOf('{') + 1, ' EtgMultiplayerPlugin.G2NoteBuild();')
$flowText = $flow.GetRoot().ToFullString()
if ($RestoreDetachedForget) {
    $guard = 'if (projectile == null || !projectile.gameObject.activeInHierarchy)'
    if ([regex]::Matches($flowText,[regex]::Escape($guard)).Count -ne 1) { throw 'Ambiguous detach negative-control site' }
    $flowText = $flowText.Replace($guard,'if (projectile == null || !projectile.gameObject.activeInHierarchy || (entry.Local.frame.kind != CompatShotShell.Kind && Port.Sprite(projectile) == null))')
}
if ([regex]::Matches($flowText,[regex]::Escape($build[0])).Count -ne 1) { throw 'Ambiguous encoder instrumentation' }
$flowText=$flowText.Replace($build[0],$probe)
if ($Mutation -ne 'None') {
    # Match unique producer statements, never the fixture expectations.
    $from,$to = switch ($Mutation) {
        'StaleFinalRoot' { 'Vector3 position = sprite != null ? sprite.transform.position : projectile.transform.position;', 'Vector3 position = sprite != null ? sprite.transform.position : (shot.frame.kind == CompatShotShell.Kind ? projectile.transform.position : shot.frame.position);' }
        'ReadReusedRoot' { 'if (captureFinalPosition && projectile != null && projectile.Owner == entry.context.player', 'if (projectile != null && projectile.Owner == entry.context.player' }
        'StaleLocalTime' { '                    entry.sampleMillis = Port.SourceMillisNow();', '                    /* leave previous local sampleMillis */' }
        'ResampleRelayTime' { 'Port.WriteHeader(packet, Port.MsgPlayerShots, entries.Count, first.owner, first.relaySequence, first.sampleMillis);', 'Port.WriteHeader(packet, Port.MsgPlayerShots, entries.Count, first.owner, first.relaySequence, Port.SourceMillisNow());' }
    }
    if ([regex]::Matches($flowText,[regex]::Escape($from)).Count -ne 1) { throw "Ambiguous $Mutation control site" }
    $flowText=$flowText.Replace($from,$to)
}
$parts[0] = Tree $flowText 'ProductionWithEncodeObservation.cs'
$visualHost=Body (Source 'src/Presentation/EtgMultiplayerBigShotgunPresentation.cs') EtgMultiplayerPlugin
$visual=@(foreach($m in $visualHost.Members) {
    if($m.SpanStart -ge (@($visualHost.Members|Where-Object {$_.Identifier.ValueText -ceq 'FlushBigShotgunVisualSends'})[0]).SpanStart -and
        $m.SpanStart -lt (@($visualHost.Members|Where-Object {$_.Identifier.ValueText -ceq 'HandleBigShotgunVisual'})[0]).SpanStart){$m.ToString()}
})
if(!$visual.Count){throw 'Current BigShotgun visual send closure missing'}
$visual += Pieces $visualHost @('BigShotgunVisualSend','bigShotgunVisualSends','bigShotgunSendKeys','bigShotgunSending')
$parts.Add((Source 'src/Networking/EtgMultiplayerPacketSlice.cs'))
$parts.Add((Source 'src/Networking/EtgMultiplayerBigShotgunWire.cs'))
$parts.Add((Tree ("using System;" + [char]10 + "using System.Collections.Generic;" + [char]10 +
    "namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {" + ($visual -join [char]10) + "} }") 'VisualBridge.cs'))
$hook = 'Action callback=onSend;if(callback!=null){onSend=null;callback();}return SendResult.Sent;'
if([regex]::Matches($fixture,[regex]::Escape($hook)).Count -ne 1){throw 'Transport boundary missing'}
$fixture = $fixture.Replace($hook,'Action callback=onSend;if(callback!=null){onSend=null;callback();}return ObserveG2(packet,peer);')
$fixture = $fixture.Replace('Sent, WouldBlock, NotConnected, Failed','Sent, WouldBlock, NotConnected, Failed, Dropped, BufferConsumed')
$clockTree=Source 'src/Gameplay/Combat/EtgMultiplayerProjectileMotion.cs'
$clock=Body $clockTree SourceClock
$oldClock=[regex]::Match($fixture,'(?s)internal static class SourceClock \{.*?\}\s*\}').Value
if(!$oldClock){throw 'Source clock fixture boundary missing'}
$fixture=$fixture.Replace($oldClock,('internal static class SourceClock {' + ((Pieces $clock @('ToMillis','ToSeconds')) -join [char]10) + '}'))
$fixture=$fixture.Replace('public static void ReturnAfterSend(byte[] packet)', 'public static byte[] Write(byte[] packet,byte scope,ushort f,uint e,Guid id,uint b) { Length=packet.Length; return packet; } public static void ReturnAfterSend(byte[] packet)')
# The shared in-memory fixture only checks binding. Model an explicit result
# from identity admission instead and leave all acceptance decisions to production.
$admission = 'private bool RemoteIdentityAdmitted(int slot,uint b,Peer peer){return b!=0 && peer.originBinding==b;}'
if ([regex]::Matches($fixture,[regex]::Escape($admission)).Count -ne 1) { throw 'Expected the offline identity-admission boundary' }
$fixture = $fixture.Replace($admission,'private bool RemoteIdentityAdmitted(int slot,uint b,Peer peer){return G2FixtureIdentityAdmitted(slot,b,peer);}')
$parts.Add((Tree $fixture 'W2012Boundary.cs'))
$parts.Add((Tree @'
using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
namespace EtgMultiplayer {
public partial class EtgMultiplayerPlugin {
    static int builds;
    internal static void G2NoteBuild(){builds++;}
    readonly List<byte[]> sent = new List<byte[]>();
    readonly List<int> handles = new List<int>();
    // Only an explicitly admitted session peer is a valid client host authority.
    private Peer g2AdmittedHost;
    private uint g2AdmittedBinding;
    private Guid g2AdmittedParticipant;
    private int g2AdmissionQueries;
    void G2AdmitFixtureHost(Peer host) {
        g2AdmittedHost=host;g2AdmittedBinding=host.originBinding;g2AdmittedParticipant=host.participantId;
    }
    bool G2FixtureIdentityAdmitted(int slot,uint binding,Peer peer) {
        g2AdmissionQueries++;
        return slot==0 && peer!=null && ReferenceEquals(peer,g2AdmittedHost) &&
            binding!=0 && binding==g2AdmittedBinding && binding==peer.originBinding &&
            peer.participantId==g2AdmittedParticipant;
    }
    Func<int, SendResult> response;
    SendResult ObserveG2(byte[] packet, PeerHandle handle) {
        byte[] copy=new byte[EnvelopeCodec.Length]; Array.Copy(packet,copy,copy.Length);
        sent.Add(copy); handles.Add(handle.GetHashCode()-100);
        return response==null?SendResult.Sent:response(handles[handles.Count-1]);
    }
    T G2Get<T>(string name) {
        return (T)typeof(PlayerShotProductionFlow).GetField(name,BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic).GetValue(ShotProduction);
    }
    static EtgMultiplayerPlugin SetupG2(){
        // The first fanout scan samples live shots at 1234 ms (two 60 ms steps).
        // Detached visuals no longer enter terminal replay with their seed timestamp.
        Time.unscaledTime=1.114f;
        var h=new EtgMultiplayerPlugin();
        for(int i=0;i<=MaxPeers;i++)h.Join(i);
        h.manualPeer=h.remotePlayers[0].handle;h.Step();h.sent.Clear();h.handles.Clear();builds=0;
        h.playerShotLifecycleCounters.ResumeRecoveredId(321);
        Check(h.G2Prepare()&&h.G2Id==321,"initial watermark");
        return h;
    }
    bool G2Prepare() {
        return (bool)typeof(PlayerShotProductionFlow).GetMethod("PreparePlayerShotProduction",BindingFlags.Instance|BindingFlags.NonPublic).
            Invoke(ShotProduction,new object[]{new PlayerShotProductionPort(this)});
    }
    uint G2Id { get { return playerShotLifecycleCounters.CurrentId; } set { playerShotLifecycleCounters.ResumeRecoveredId(value); } }
    void Seed(int count,bool relay) {
        var owner=localPlayerShotOwner;
        if(relay) {
            var src=remotePlayers[3];
            owner=new PlayerShotOwnerLease {owner=src,slot=3,binding=src.originBinding,floor=hostFloorCounter,epoch=sessionEpoch,session=wireSessionId,lifetime=playerShotLifetime};
            playerShotOwners[3]=owner;
        }
        for(uint i=1;i<=count;i++) {
            var e=productionPool.Reserve(PlayerShotKey(owner.slot,i),!relay);
            Check(e!=null,"reserve");
            if(!relay) {
                e.local.ownerLease=owner;e.local.frame.projectile=Make(false);
                e.local.frame.id=i;e.local.frame.kind=2;e.local.frame.scale=Vector2.one;
                Check(RegisterPlayerShotProduction(e,playerShotProductionContext),"publish local");
            } else {
                e.id=i;e.slot=3;e.owner=owner;e.context=playerShotProductionContext;
                e.origin=CapturePlayerShotTarget(remotePlayers[3]);e.hasRecord=true;
                ProjectileWire.WriteUInt32(e.record,0,i);e.record[8]=CompatShotShell.Kind;
                e.version=1;e.observedAt=Time.unscaledTime;
                e.AddTarget(CapturePlayerShotTarget(remotePlayers[1]));e.AddTarget(CapturePlayerShotTarget(remotePlayers[2]));
                var add=typeof(PlayerShotProductionFlow).GetMethod("AddPlayerShotProduction",BindingFlags.Instance|BindingFlags.NonPublic);
                Check((bool)add.Invoke(ShotProduction,new object[]{new PlayerShotProductionPort(this),e}),"publish relay");
            }
            e.sampleMillis=relay?876u:765u;e.relaySequence=42;productionPool.Unpin(e.Ticket);
        }
    }
    void Flush() {
        int rented=EnvelopeCodec.Rented-EnvelopeCodec.Returned;
        Step();
        Check(EnvelopeCodec.Rented-EnvelopeCodec.Returned==rented&&G2Get<List<PlayerShotProductionFlow.Entry.EntryTicket>>("playerShotWindowScratch").Count==0
            &&!G2Get<bool>("playerShotProductionActive"),"send pool and window release");
    }
    void ResetChecks() {
        var type = typeof(PlayerShotProductionFlow).GetNestedType("PlayerShotIdNamespace",BindingFlags.NonPublic);
        Check(type.IsValueType && type.GetFields().Length == 6, "namespace shape");
        foreach (var field in type.GetFields(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic))
            Check(field.FieldType == typeof(Guid) || field.FieldType.IsPrimitive, "retained reference " + field.Name);
        var accepted=G2Get<PlayerShotProductionTarget[]>("playerShotAcceptedRecipients");
        // Recreate the successful admission state at the fixture boundary using real recipient tickets.
        for(int slot=1;slot<=MaxPeers;slot++) accepted[slot-1]=CapturePlayerShotTarget(remotePlayers[slot]);
        var live=accepted[0];
        Check(live!=null && accepted[1]!=null && accepted[2]!=null,"populated admitted host roster");
        remotePlayers[2].connectionGeneration++;
        peers.Remove(remotePlayers[3].handle); remotePlayers.Remove(3);
        ClearPlayerShotProduction();
        Check(G2Get<PlayerShotProductionTarget[]>("playerShotAcceptedRecipients")[0] == live && G2Get<PlayerShotProductionTarget[]>("playerShotAcceptedRecipients")[1] == null &&
            G2Get<PlayerShotProductionTarget[]>("playerShotAcceptedRecipients")[2] == null, "active, replaced and disconnected peers");
        playerShotLifetime = new object();
        GameManager.Instance.PrimaryPlayer = new PlayerController();
        Check(G2Prepare() && G2Id == 321, "same namespace");
        G2Id = uint.MaxValue;
        ClearPlayerShotProduction();
        PlayerShotProductionContext context;
        Check(!BeginPlayerShotCapture(Make(false), out context) && playerShotIdExhausted == 1 &&
            G2Id == uint.MaxValue, "exhaustion");
        hostFloorCounter++;
        Check(G2Prepare() && G2Id == 0 && G2Get<PlayerShotProductionTarget[]>("playerShotAcceptedRecipients")[0] == live, "floor");
        G2Id = 321; sessionStarted = false;
        ClearPlayerShotProduction();
        Check(G2Get<PlayerShotProductionTarget[]>("playerShotAcceptedRecipients")[0] == null && !G2Prepare(), "host leave");
        sessionStarted = true;
        Check(G2Prepare() && G2Id == 321, "reconnect");
        hostBinding++;
        Check(G2Prepare() && G2Id == 0, "binding change");
        G2Id = 7; sessionEpoch++;
        Check(G2Prepare() && G2Id == 0, "epoch change");
        G2Id = 8; wireSessionId = Guid.NewGuid();
        Check(G2Prepare() && G2Id == 0, "session change");
        accepted[0]=CapturePlayerShotTarget(remotePlayers[1]);
        Check(accepted[0]!=null,"pretransition host ticket");
        IsClient = true; hosting = false;
        // The real client receives floor and nonzero assigned slot before preparing production.
        mySlot=1; myFloor=hostFloorCounter;
        G2AdmitFixtureHost(remotePlayers[0]);
        Check(G2Prepare() && G2Get<PlayerShotProductionTarget[]>("playerShotAcceptedRecipients")[0] == null
            && PlayerShotTargetIdentityCurrent(playerShotProductionContext.hostTarget), "client transition prunes host recipients");
        G2Get<PlayerShotProductionTarget[]>("playerShotAcceptedRecipients")[0] = live;
        Check(G2Prepare() && G2Get<PlayerShotProductionTarget[]>("playerShotAcceptedRecipients")[0] == live, "client active");
        G2Id = 321; remotePlayers[0].connectionGeneration++;
        Check(G2Prepare() && G2Id == 321, "client reconnect");
        mySlot++;
        Check(G2Prepare() && G2Id == 0, "client slot");
        sessionStarted = false; ClearPlayerShotProduction();
        Check(G2Get<PlayerShotProductionTarget[]>("playerShotAcceptedRecipients")[0] == null && playerShotProductionContext == null, "client leave");
    }

    void UnadmittedHostBoundary() {
        Peer candidate=remotePlayers[0];
        IsClient=true;hosting=false;mySlot=1;myFloor=hostFloorCounter;
        var offered=CapturePlayerShotTarget(candidate);
        Check(offered!=null && candidate.handle.Equals(manualPeer) && !candidate.recoveryRequired &&
            !candidate.transportRecoveryPending && candidate.originBinding!=0,"normal configured host transport");
        int peersBefore=peers.Count, remoteBefore=remotePlayers.Count, queries=g2AdmissionQueries;
        Check(!PlayerShotTargetIdentityCurrent(offered) && g2AdmissionQueries>queries,"unadmitted candidate cannot become a production recipient");
        var projectile=Make(false);
        PlayerShotProductionContext absent;
        Check(!BeginPlayerShotCapture(projectile,out absent) && absent==null && playerShotProductionContext==null,
            "production capture refuses a missing admission");
        CaptureLocalPlayerShot(projectile);
        Flush();
        Check(sent.Count==0 && builds==0 && playerShotProduction.Count==0 && localPlayerShots.Count==0 &&
            peers.Count==peersBefore && remotePlayers.Count==remoteBefore &&
            ReferenceEquals(remotePlayers[0],candidate) && !candidate.recoveryRequired && !candidate.transportRecoveryPending &&
            Array.TrueForAll(G2Get<PlayerShotProductionTarget[]>("playerShotAcceptedRecipients"), delegate(PlayerShotProductionTarget p){return p==null;}),
            "missing admission produces no write to recipients, peer pruning, or shot packet");
        G2AdmitFixtureHost(candidate);
        Check(G2Prepare() && PlayerShotTargetIdentityCurrent(offered),"same valid transport works only after explicit admission");
        CaptureLocalPlayerShot(projectile);
        Flush();
        Check(sent.Count==1 && handles[0]==0 && sent[0][4]==0x77 && sent[0][6]==1,
            "same input sends one genuine shot after admission");
    }
    void CheckShellSends() {
        Check(builds==2 && sent.Count==3 && handles.Count==3,"two encodings, three real sends");
        var slots=new HashSet<int>();
        for(int i=0;i<sent.Count;i++) {
            byte[] wire=sent[i];int slot=handles[i];
            Check(slot>=1 && slot<=3 && slots.Add(slot) && wire.Length==76 && wire[4]==0x77 && wire[6]==1,
                "one real pose per recipient "+slot);
            // Fixed wire expectations are independent of the writer's own enum/constants.
            Check(slot==1 ? wire[32]==3 && (wire[33]&0x20)!=0 : wire[32]==2 && (wire[33]&0x20)==0,
                "shell/charged bytes for recipient "+slot+": "+wire[32]+","+wire[33]);
        }
    }

    void Fanout(int count, bool relay) {
        Seed(count, relay);
        playerShotSequence = uint.MaxValue - 1;
        Flush();
        Check(builds == 1 && sent.Count == (relay ? 2 : 3), "one serialization per fanout");
        for (int i = 0; i < sent.Count; i++) {
            byte[] data = sent[i];
            Check(data[6] == (count | (count > 1 ? 128 : 0)) && data[4] == MsgPlayerShots, "packed flag / count");
            Check(BitConverter.ToUInt32(data, 8) == (relay ? 42u : (i == 0 ? uint.MaxValue : (uint)i)) &&
                BitConverter.ToUInt32(data, 20) == (relay ? 876u : 1234u), "recipient sequence / sample");
            Check(data.Length == sent[0].Length && data.Length == (count == 1 ? 76 : 78 + (count - 1) * 4), "packet length");
            for (int k = 24; k < data.Length; k++) Check(data[k] == sent[0][k], "body mismatch");
        }
    }
    void VisualPoseReplaced() {
        var owner = new PlayerShotOwnerLease { slot = 1, owner = remotePlayers[1], floor = 1, binding = remotePlayers[1].originBinding, epoch = 1,
            lifetime = playerShotLifetime, session = wireSessionId };
        playerShotOwners.Add(owner.slot, owner);
        var frame = new BigShotgunFrame { Slot = 1, Id = 7, Sequence = 41, Floor = 1, Enemy = Guid.NewGuid() };
        ulong key = PlayerShotKey(frame.Slot, frame.Id);
        QueueBigShotgunVisual(frame, owner, false, remotePlayers[1]);
        var pending = bigShotgunVisualSends[key];
        response = delegate(int h) {
            frame.End = true;
            frame.Sequence++;
            QueueBigShotgunVisual(frame, owner, false, remotePlayers[1]);
            FlushBigShotgunVisualSends(true);
            return SendResult.Sent;
        };
        FlushBigShotgunVisualSends(true);
        Check(sent.Count == 1 && handles[0] != 1 && sent[0][6] == 0 && BitConverter.ToUInt32(sent[0], 12) == 41,
            "old pose only; no recursive fanout");
        Check(bigShotgunVisualSends[key] == pending && pending.End && pending.Sequence == 42
            && pending.Targets.Count == 2 && pending.Targets[0].sentVersion == 0 && pending.Targets[1].sentVersion == 0,
            "pose receipt credited or retired the unsent end");
        response = delegate(int h) { return h == 3 ? SendResult.WouldBlock : SendResult.Sent; };
        FlushBigShotgunVisualSends(true);
        Check(sent.Count == 3 && handles[1] != handles[2] && handles[1] != 1 && handles[2] != 1
            && bigShotgunVisualSends.ContainsKey(key), "blocked end must survive");
        foreach (var d in pending.Targets)
            Check(d.sentVersion == (d.slot == 3 ? 0u : 42u), "wrong recipient credited");
        response = delegate(int h) { return SendResult.BufferConsumed; };
        FlushBigShotgunVisualSends(true);
        Check(sent.Count == 4 && handles[3] == 3 && !bigShotgunVisualSends.ContainsKey(key), "retry only blocked end");
        for (int i = 1; i < sent.Count; i++)
            Check(sent[i][6] == 1 && BitConverter.ToUInt32(sent[i], 12) == 42, "wrong end payload");
    }
    void VisualTargetRemoval() {
        var frame = new BigShotgunFrame { Id = 8, Sequence = 10, Floor = 1, Enemy = Guid.NewGuid() };
        ulong key = PlayerShotKey(frame.Slot, frame.Id);
        QueueBigShotgunVisual(frame, localPlayerShotOwner, true, null);
        var pending = bigShotgunVisualSends[key];
        response = delegate(int h) {
            if (sent.Count == 1) { peers.Remove(remotePlayers[h].handle); remotePlayers.Remove(h); }
            if (sent.Count == 3) {
                frame.End = true;
                frame.Sequence++;
                QueueBigShotgunVisual(frame, localPlayerShotOwner, true, null);
                Check(pending.Targets.Count == 3, "queue pruned under an outstanding index");
            }
            return SendResult.Sent;
        };
        FlushBigShotgunVisualSends(true);
        Check(sent.Count == 3 && pending.Targets[0].sentVersion == 0 && pending.Targets[1].sentVersion == 10
            && pending.Targets[2].sentVersion == 0 && bigShotgunVisualSends[key] == pending, "stale destination credit");
        response = null;
        FlushBigShotgunVisualSends(true);
        Check(pending.Targets.Count == 2 && sent.Count == 5 && handles[3] != handles[4]
            && handles[3] != handles[0] && handles[4] != handles[0] && !bigShotgunVisualSends.ContainsKey(key),
            "survivors did not receive their own end");
        for (int i = 3; i < 5; i++)
            Check(sent[i][6] == 1 && BitConverter.ToUInt32(sent[i], 12) == 11, "survivor received stale pose");
    }
    void DetachedTerminal(bool destroy) {
        var a=Make(false);
        a.child=new tk2dTiledSprite {FlipX=true, HeightOffGround=3,scale=new Vector2(2,3),
            color=new Color32{r=19,a=137}};
        a.child.transform.eulerAngles=new Vector3{z=31};
        a.child.transform.position=new Vector3{x=1};
        CaptureLocalPlayerShot(a);
        var old=localPlayerShots[a]; uint id=old.frame.id;
        var ticket=playerShotProduction[PlayerShotKey(0,id)].Ticket;
        Check(old.frame.kind==2 && old.frame.angle==31 && old.frame.spriteId==331,"captured original sprite pose");
        a.child=null; a.transform.position=new Vector3{x=1}; a.transform.eulerAngles=new Vector3{z=47};
        a.specRigidbody.Velocity=new Vector2(4,5);
        Flush();
        Check(old.frame.position.x==1 && old.frame.angle==47 && old.frame.velocity.y==5 &&
            old.frame.scale.x==2 && old.frame.scale.y==3 && old.color.a==137,"last detached live sample");
        sent.Clear(); handles.Clear();
        // No intervening scan. For destroy this is the last movement of the old borrow;
        // for reuse the same root now holds the next borrow's transform.
        a.transform.position=new Vector3{x=9}; a.transform.eulerAngles=new Vector3{z=83};
        ForgetLocalPlayerShot(a,destroy);
        float expected=destroy?9:1;
        Check(ticket.entry.ended && !localPlayerShots.ContainsKey(a) && old.frame.position.x==expected,
            destroy?"destroy did not latch detached final root x=9":"reuse read newborn root instead of old x=1");
        Flush();
        var poses=new HashSet<int>();
        for(int i=0;i<sent.Count;i++) {
            var w=sent[i];
            Check(w.Length==76 && w[4]==0x77 && w[6]==1 && BitConverter.ToUInt32(w,24)==id &&
                BitConverter.ToUInt16(w,28)==38 && w[32]==2 && w[33]==0x13 && BitConverter.ToUInt16(w,34)==331 &&
                BitConverter.ToSingle(w,36)==expected && BitConverter.ToSingle(w,48)==0 && BitConverter.ToSingle(w,52)==0 &&
                BitConverter.ToSingle(w,56)==47 && BitConverter.ToSingle(w,60)==2 && BitConverter.ToSingle(w,64)==3 &&
                BitConverter.ToSingle(w,68)==3 && w[72]==19 && w[75]==137, "terminal replay wire pose/art");
            poses.Add(handles[i]);
        }
        Check(poses.SetEquals(new int[]{1,2,3}),"terminal replay sent to each original recipient");
        uint next=0;
        if(!destroy) { CaptureLocalPlayerShot(a); next=localPlayerShots[a].frame.id; Check(next!=id,"newborn must have a new ID"); }
        sent.Clear(); handles.Clear();
        for(int i=0;i<8;i++) Step();
        var ends=new HashSet<int>();
        for(int i=0;i<sent.Count;i++) if(sent[i][4]==0x78) {
            Check(sent[i].Length==28 && sent[i][6]==1 && BitConverter.ToUInt32(sent[i],24)==id,
                "end belongs only to the old ID");
            ends.Add(handles[i]);
        }
        Check(ends.SetEquals(new int[]{1,2,3}) && !ticket.Matches(this),"old ID ended after replay");
        if(!destroy) Check(localPlayerShots[a].frame.id==next,"end retired new borrow");
    }
    void DetachedBorrow() {
        var a=Make(false); var b=Make(false);
        a.child=new tk2dTiledSprite {FlipX=true,HeightOffGround=3,color=new Color32{r=19}};
        b.child=new tk2dTiledSprite();
        StaticReferenceManager.AllProjectiles.Clear();
        try {
            // Reentrant capture legitimately queues a; an immediate postprocess callback can
            // publish it before that candidate drains. The scanner sees the same instance too.
            PlayerShotProductionContext ctx;
            Check(BeginPlayerShotCapture(b,out ctx),"hold capture gate");
            try { CaptureLocalPlayerShot(a); } finally { shotCapture.Exit(); }
            Check(G2Get<Dictionary<Projectile,byte>>("queuedPlayerShotCaptures").ContainsKey(a),"actually deferred");
            CaptureLocalPlayerShot(a);
            var first=localPlayerShots[a]; uint id=first.frame.id;
            var ticket=playerShotProduction[PlayerShotKey(0,id)].Ticket;
            Check(first.frame.kind==2 && first.frame.spriteId==331 && first.frame.template==38,"initial sprite capture");
            StaticReferenceManager.AllProjectiles.Add(a);
            a.child=null; a.specRigidbody.Velocity=new Vector2(4,5);
            for(int i=0;i<24;i++) {
                a.transform.position=new Vector3{x=i+1}; CaptureLocalPlayerShot(a); Step();
                Check(G2Id==id && localPlayerShots.Count==1 && ReferenceEquals(first,localPlayerShots[a])
                    && playerShotProduction.Count==1 && !ticket.entry.ended, "duplicate borrow frame "+i);
                Check(first.frame.position.x==i+1 && first.frame.velocity.y==5 && first.frame.spriteId==331
                    && first.frame.template==38 && first.frame.flags==3 && first.height==3 && first.color.r==19,
                    "detached pose/art frame "+i);
            }
            Check(G2Get<Dictionary<Projectile,byte>>("queuedPlayerShotCaptures").Count==0,"candidate drained");
            foreach(var wire in sent) Check(wire[4]==0x77 && wire[6]==1 && BitConverter.ToUInt32(wire,24)==id
                && BitConverter.ToUInt16(wire,28)==38 && wire[32]==2 && BitConverter.ToUInt16(wire,34)==331,"single sprite stream on wire");
            Check(sent.Count>0,"pose actually sent");
            CaptureLocalPlayerShot(b); Check(localPlayerShots[b].frame.id!=id && localPlayerShots[b].frame.template==38,"separate object same template");
            ForgetLocalPlayerShot(a,false); // Same boundary called by NetworkProjectileReused.
            Check(ticket.entry.ended && pendingPlayerShotReplays.Count==1 && !localPlayerShots.ContainsKey(a),"return starts terminal replay");
            CaptureLocalPlayerShot(a); var next=localPlayerShots[a];
            Check(next.frame.id!=id && next.frame.kind==CompatShotShell.Kind,"same ref genuinely reborrowed without sprite");
            RemoveLocalPlayerShotMapping(ticket); Check(ReferenceEquals(next,localPlayerShots[a]),"stale cleanup removed newborn");
            for(int i=0;i<8;i++) Step();
            Check(!ticket.Matches(this) && ReferenceEquals(next,localPlayerShots[a]),"terminal expiry removed newborn");
            Check(sent.Exists(delegate(byte[] wire){return wire[4]==0x78 && BitConverter.ToUInt32(wire,24)==id;}),"real end sent for old ID");
            hostFloorCounter++; Check(G2Prepare() && localPlayerShots.Count==0 && playerShotProduction.Count==0 && G2Id==0,"floor clears borrow");
            CaptureLocalPlayerShot(a); Check(localPlayerShots[a].frame.id==1,"new floor permits same object");
            sessionStarted=false; ClearPlayerShotProduction();
            Check(localPlayerShots.Count==0 && playerShotProduction.Count==0 && playerShotProductionContext==null,"disconnect cleanup");
        } finally { StaticReferenceManager.AllProjectiles.Clear(); }
    }
    public static string Run() {
        SetupG2().DetachedBorrow();
        SetupG2().DetachedTerminal(true);
        SetupG2().DetachedTerminal(false);
        SetupG2().VisualPoseReplaced();
        SetupG2().VisualTargetRemoval();
        SetupG2().ResetChecks();
        SetupG2().UnadmittedHostBoundary();
        SetupG2().Fanout(1, false);
        SetupG2().Fanout(20, false);
        SetupG2().Fanout(3, true);
        var p = SetupG2();
        p.Seed(1, false);
        ((PlayerShotProductionEntry)p.G2Get<PlayerShotProductionFlow.Entry>("playerShotProductionHead")).local.shell=true;
        p.remotePlayers[2].playerShotShell = p.remotePlayers[3].playerShotShell = false;
        p.Flush();
        p.CheckShellSends();
        p = SetupG2();
        p.Seed(2, false);
        p.response = delegate(int h) {
            if (h == 1) {
                var last = p.G2Get<List<PlayerShotProductionFlow.Entry.EntryTicket>>("playerShotWindowScratch")[1].entry;
                last.version++; last.Local.frame.id = 91;
            }
            return SendResult.Sent;
        };
        p.Flush();
        Check(builds == 2 && BitConverter.ToUInt32(p.sent[1], 78) == 91, "second entry version changed");
        p = SetupG2();
        p.Seed(2, false);
        p.response = delegate(int h) {
            if (h == 1) p.G2Get<List<PlayerShotProductionFlow.Entry.EntryTicket>>("playerShotWindowScratch").Reverse();
            return SendResult.Sent;
        };
        p.Flush();
        Check(builds == 2 && BitConverter.ToUInt32(p.sent[1], 24) == 2, "reference order changed");
        p = SetupG2();
        p.Seed(1, false);
        p.response = delegate(int h) {
            if (h == 1) return SendResult.WouldBlock;
            if (h == 2) throw new Exception("simulated send failure");
            return SendResult.Sent;
        };
        p.Flush();
        var entry = p.G2Get<PlayerShotProductionFlow.Entry>("playerShotProductionHead");
        Check(builds == 1 && p.G2Get<long>("playerShotProductionWouldBlock") == 1 && p.G2Get<long>("playerShotProductionSendFailures") == 1 &&
            p.playerShotFramesSent == 1 && !entry.GetTarget(0).birthSent && !entry.GetTarget(1).birthSent &&
            entry.GetTarget(2).birthSent, "send accounting");
        p = SetupG2();
        p.Seed(1, false);
        var held = p.G2Get<PlayerShotProductionFlow.Entry>("playerShotProductionHead").Ticket;
        held.entry.pins++;
        p.response = delegate(int h) { p.ClearPlayerShotProduction(); return SendResult.Sent; };
        p.Flush();
        Check(p.sent.Count == 1 && !held.Matches(p) && !held.entry.GetTarget(0).birthSent
            && p.G2Get<PlayerShotProductionFlow.Entry.EntryTicket[]>("playerShotPreviousBatchEntries")[0].entry == null && held.entry.pins == 1, "response invalidation");
        p.productionPool.Unpin(held);
        Check(p.productionPool.detachedEntries == 0, "response leaked a pin");
        p = SetupG2();
        p.Seed(1, false);
        p.EndPlayerShotProduction(p.G2Get<PlayerShotProductionFlow.Entry>("playerShotProductionHead").Ticket);
        Time.unscaledTime+=.25f;
        p.Flush();
        Check(builds==0 && p.playerShotEndsSent==3 && p.sent.Count==3 && p.sent[2].Length==28 &&
            p.sent[2][4]==MsgPlayerShotEnds,"end records use independent queues and no pose encoding cache");
        var warm=SetupG2();warm.productionPool.Warm();Recycle(warm,8192);
        long before=GC.GetAllocatedBytesForCurrentThread();Recycle(warm,8192);
        long bytes=GC.GetAllocatedBytesForCurrentThread()-before;
        Check(bytes==0,"warm production pool allocated "+bytes);warm.PoolRestored("warm");
        return "G2 + WF4 checks="+checks+"; warm 8192 pool cycles="+bytes+" B";
    }
}
}
'@ 'G2Fixture.cs'))
$refs = [Collections.Generic.List[Microsoft.CodeAnalysis.MetadataReference]]::new()
foreach ($path in ([AppContext]::GetData('TRUSTED_PLATFORM_ASSEMBLIES') -split [IO.Path]::PathSeparator)) {
    if ($path) { $refs.Add([Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($path)) }
}
$co = [Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new([Microsoft.CodeAnalysis.OutputKind]::DynamicallyLinkedLibrary).WithOptimizationLevel([Microsoft.CodeAnalysis.OptimizationLevel]::Release)
$comp = [Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create('G2_' + [guid]::NewGuid().ToString('N'), $parts, $refs, $co)
$stream = [IO.MemoryStream]::new()
try {
    $emit = $comp.Emit($stream)
    if (!$emit.Success) { throw (($emit.Diagnostics | Where-Object Severity -eq Error | ForEach-Object ToString) -join [Environment]::NewLine) }
    $dll = [Reflection.Assembly]::Load($stream.ToArray())
    $dll.GetType('EtgMultiplayer.EtgMultiplayerPlugin',$true).GetMethod('Run').Invoke($null,@())
    'PASS #2311 G2 and WF-4: typed namespaces, pins, invalidations and genuine lease wire'
} finally { $stream.Dispose() }
