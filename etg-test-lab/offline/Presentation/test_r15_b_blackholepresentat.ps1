#requires -Version 7
# Real state handlers, authority, TickGhosts and TickPlayerCheese. Unity, Harmony,
# transport, rendering and interpolation are stand-ins. Reuse only C# fixture
# fragments from R13, not its scripts or its old End-before-ready expectation.
$ErrorActionPreference = 'Stop'
$repo = ([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..')))
function Plain($path) {
    for ($f = Get-Item -Force -LiteralPath $path; $f; ) {
        if ($f.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "Linked path: $path" }
        if ($f.PSIsContainer) { $f = $f.Parent } else { $f = $f.Directory }
    }
}
Plain $PSCommandPath
function ReadFile($path) {
    Plain $path
    [IO.File]::ReadAllText($path)
}
. (Join-Path $PSScriptRoot '../../offline/Session/test_reconnect_wait.ps1') -B09Projection
. (Join-Path $PSScriptRoot '../../offline/Gameplay/helpers/GameplayOfflineCompilation.ps1')
$byLeaf = Get-H2UnitIndex (Join-Path $repo 'src')
function Unit($name) {
    $path = $byLeaf.get_Item("$name.cs")
    Plain $path
    $path
}
function Slice($s,$from,$until) {
    $i = $s.IndexOf($from,[StringComparison]::Ordinal)
    if ($i -lt 0) { throw "Missing $from" }
    $j = $s.IndexOf($until,$i+$from.Length,[StringComparison]::Ordinal)
    if ($j -lt 0) { throw "Missing $until" }
    $s.Substring($i,$j-$i)
}
$cache = @{}
function Source($name) {
    if (!$cache.ContainsKey($name)) { $cache[$name] = ReadFile (Unit "EtgMultiplayer$name") }
    $cache[$name]
}
function Member($name,$signature) {
    $m = [regex]::Matches((Source $name),'(?ms)^        '+[regex]::Escape($signature)+'.*?^        \}\r?$')
    if ($m.Count -ne 1) { throw "Missing/ambiguous $name $signature" }
    $m[0].Value
}
$a = ReadFile (Join-Path $PSScriptRoot '../../offline/Networking/test_r13_a_blackholepresentat.ps1')
$b = ReadFile (Join-Path $PSScriptRoot '../../offline/Presentation/test_r13_b_playercheese.ps1')
$peer = Slice (Source Transport) 'public struct PeerHandle : IEquatable<PeerHandle>' '// 计划 §5.4'
$world = Source World
$holes = @(
    Slice $a 'using System;' '__PEER__'
    Slice (Source Protocol) 'public static class WireProtocol' 'public sealed class RemotePoseGate'
    $peer
    Get-B09Wire403
    'public partial class EtgMultiplayerPlugin {'
    Member BigShotgun 'private Peer PlayerShotPeer('
    Member BigShotgun 'private bool PlayerShotPeerOnFloor('
    Member Blanks 'private Peer FindPeerBySlot('
    Member PlayerShots 'private static ulong PlayerShotKey('
    'internal static class PacketInput {'
    Member PacketInput 'internal static byte[] CopyOwned('
    '}'
    Member World 'private bool IsWorldSessionEnvelopeReady('
    Member World 'private ushort CurrentWorldFloor('
    Member World 'private bool TryWrapWorldPacketInto('
    Slice (Source BossFlagProgress) 'private const byte MsgBossFlagProgress =' 'private const byte NormalLichParadoxProgress'
    Slice $world 'private readonly PoseBufferSlot bossProgressReceive' '// The scope is decided'
    Member World 'private bool AdmitWorldEnvelope('
    Member World 'private void DeliverWorldInner('
    Member World 'private void DispatchWorldEnvelope('
    [IO.File]::ReadAllText("$PSScriptRoot/../Networking/fixtures/WorldUnrelatedDelivery.cs.inc")
    Member World 'private bool TryGetClientWorldSender('
    Get-B09WorldUplink $world 'packet[4] == MsgBlackHoleState || packet[4] == MsgBlackHoleEnd'
    (Slice $a 'const int PacketSize=' 'class AdrenalineRoomState').Replace('sessionEpoch=4,currentEnvelopeBinding;', 'sessionEpoch=4;').Replace('applyingEffectAttributionSlot,','')
    Slice (Source Blanks) 'private readonly WorldReplayOriginContextCore' '// ---- diagnostics'
    (Select-String -LiteralPath (Unit 'EtgMultiplayerBlanks') -Pattern '^        private uint currentEnvelopeBinding ' -CaseSensitive).Line
    'static class DoorLockWire {' + ([regex]::Match((Source DoorLockWire), 'public const byte MsgDoorLockRequest\s*=\s*0xA0;').Value) + '}'
    'static class SharedKeyWire {' + ([regex]::Match((Source SharedKeysCore), 'public const int Size\s*=\s*104;').Value) + '}'
    Slice (Source Combat) 'private readonly EtgMultiplayerEffectAttributionState effectAttributionState' 'private void ResetEffectAttributionScope('
    $projectileHosts = @([Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText((Source Projectiles)).GetRoot().Members.Members |
        Where-Object { $_.Identifier.ValueText -ceq 'EtgMultiplayerPlugin' })
    $projectileOwner = @($projectileHosts.Members | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and
        $_.Declaration.Variables.Identifier.ValueText -ccontains 'projectilesState'
    })
    if ($projectileOwner.Count -ne 1) { throw 'Missing real per-owner projectiles state' }
    $projectileOwner[0].ToString()
    'internal sealed class EtgMultiplayerProjectilesState {'
    Slice (Source ProjectilesState) 'internal readonly Dictionary<Projectile, uint> remoteProjectileIds' 'internal readonly Dictionary<uint, EtgMultiplayerPlugin.NetworkProjectile> pendingProjectiles'
    '}'
    'class FlippableCover {}'
    Slice $a 'Dictionary<PeerHandle,Peer> peers=' 'void ClearSlotVitalsEquipment('
    Slice (Source Combat) 'private const byte MsgEnemyHitAck =' 'private const byte MsgRunStats ='
    Member Combat 'private sealed class HitHistory'
    'readonly Dictionary<Peer,HitHistory> hitHistories=new Dictionary<Peer,HitHistory>();'
    (Slice $a 'class Ready {' 'readonly string[] hitSourceBySlot').Replace('Dictionary<Projectile,int> remoteProjectileIds=new Dictionary<Projectile,int>();','')
    Slice $a 'static int checks;' 'void Receive(byte[] data,PeerHandle source)'
    Slice $a 'static byte[] Hole(' 'void Holes(bool client)'
@'
    void Receive(byte[] data,PeerHandle source) {
        WireEnvelope e; string error;
        if (!EnvelopeCodec.TryRead(data,data.Length,out e,out error) ||
            !B.ValidRange(data,e.InnerOffset,e.InnerLength,ProtocolRevision)) throw new Exception(error);
        DispatchWorldEnvelope(data,source,e,null,0);
    }
    void Holes(bool client) {
        Instance=this; IsClient=client; hosting=!client; InstallBlackHoleAuthorityHooks(new Harmony());
        var link=new Peer {assignedSlot=1,handle=new PeerHandle{id=12},originBinding=77};
        var pose=new Peer {assignedSlot=1,originBinding=77};
        peers.Add(link.handle,link); remotePlayers.Add(1,pose);
        var src=client?manualPeer:link.handle;
        var owner=client?pose:link;
        var bodies=PhysicsEngine.Instance.AllRigidbodies;
        bodies.Add(new GameObject().AddComponent<SpeculativeRigidbody>());
        var start=Hole(10,1); var end=Hole(10,2,true);
        int before=BlackHoleDoer.calls;
        Receive(Wrap(start,77),src);
        Check(blackHoleActive.Count==0 && relays==0,"unready state rejected");
        Receive(Wrap(end,77),src); Receive(Wrap(end,77),src);
        pose.floor=link.loadedFloor=1;
        Receive(Wrap(start,77),src);
        TickBlackHolePresentation(); TickBlackHoleAuthority();
        Check(blackHoleActive.Count==0 && blackHoleNativeFields.Count==0 && BlackHoleDoer.calls==before &&
            Pixelator.Instance.passes==0,"End before ready: no field, pass or physics after late CoreActive");
        Check(blackHoleTerminals[1].Closed(77,10) && relays==(client?0:1) &&
            (client || relay[4]==MsgBlackHoleEnd),"one terminal relay, never the late state");

        pose.floor=link.loadedFloor=0;
        var next=Hole(11,4); var close=Hole(11,5,true);
        Receive(Wrap(close,78),src);
        hostFloorCounter=myFloor=2; var foreign=Wrap(close,77); hostFloorCounter=myFloor=1;
        Receive(foreign,src);
        Check(envelopeFloorRejects==1 && !blackHoleTerminals[1].Closed(77,11) && relays==(client?0:1),
              "foreign binding/floor End cannot poison next instance");
        pose.floor=link.loadedFloor=1;
        Receive(Wrap(next,77),src); TickBlackHolePresentation(); TickBlackHoleAuthority();
        Check(blackHoleActive.Count==1 && blackHoleNativeFields.Count==1 && BlackHoleDoer.calls==before+1 &&
            Pixelator.Instance.passes==1 && relays==(client?0:2),"new live instance applies");
        var field=blackHoleActive[0].NativeField;
        pose.floor=link.loadedFloor=0;
        Receive(Wrap(Hole(11,3,true),77),src);
        Check(blackHoleActive.Count==1,"stale End does not close newer state");
        Receive(Wrap(close,77),src);
        Check(!field.gameObject.activeSelf && blackHoleActive.Count==0 && blackHoleNativeFields.Count==0 &&
            Pixelator.Instance.passes==0 && relays==(client?0:3),"unready End retires existing view immediately");
        owner.originBinding=0;
        Receive(Wrap(Hole(12,7,true),0),src);
        Check(!blackHoleTerminals[1].Closed(0,12) && relays==(client?0:3),"unbound zero rejected");
        owner.originBinding=78;
        pose.floor=link.loadedFloor=1;
        Receive(Wrap(start,78),src); TickBlackHolePresentation(); TickBlackHoleAuthority();
        Check(blackHoleActive.Count==1 && BlackHoleDoer.calls==before+2,"rebind can reuse ID");
        Receive(Wrap(end,78),src);

        // Measure inner handler + ticks, not cold objects or world envelope copying.
        before=BlackHoleDoer.calls; int sent=relays;
        Measure(client?"client End + late":"host End + late",delegate(int i) {
            ProjectileWire.WriteUInt32(start,8,(uint)(100+i));
            ProjectileWire.WriteUInt32(end,8,(uint)(100+i));
            pose.floor=link.loadedFloor=0;
            if(client) ReceiveBlackHole(end); else HandleClientWorldPacket(end,src);
            pose.floor=link.loadedFloor=1;
            if(client) ReceiveBlackHole(start); else HandleClientWorldPacket(start,src);
            TickBlackHolePresentation(); TickBlackHoleAuthority();
        });
        Check(blackHoleTerminals[1].Closed(78,100+N+255) && blackHoleActive.Count==0 &&
            BlackHoleDoer.calls==before && relays-sent==(client?0:N+256),"all warm Ends close");
        var live=Hole(20000,1);
        Receive(Wrap(live,78),src); TickBlackHolePresentation(); TickBlackHoleAuthority();
        Measure(client?"client live":"host live",delegate(int i) {
            ProjectileWire.WriteUInt32(live,12,(uint)(i+2));
            if(client) ReceiveBlackHole(live); else HandleClientWorldPacket(live,src);
            TickBlackHolePresentation(); TickBlackHoleAuthority();
        });
        Check(blackHoleActive.Count==1 && blackHoleActive[0].Sequence==N+257 &&
            BlackHoleDoer.calls==before+N+257,"warm controls actually apply");
        Time.unscaledTime+=1f; TickBlackHolePresentation(); TickBlackHoleAuthority();
        Check(blackHoleActive.Count==0 && Pixelator.Instance.passes==0,"lease still expires");
        bodies.Clear();
    }
    public static int Main() {
        try {
            Check(Wire403.Revision==255 && Wire403.CompatibilityRevision==403 && ProtocolRevision==255 && WireProtocol.CompatibilityRevision==414,"protocol");
            new Mod().Holes(false); new Mod().Holes(true);
            Console.WriteLine("R15B black-hole checks={0} failures=0",checks); return 0;
        } catch(Exception e) { Console.Error.WriteLine("R15B black-hole failures=1: "+e); return 1; }
    }
}}
'@
) -join [Environment]::NewLine

# Compile the complete production TickGhosts. Extend the R13B test doubles only.
$stubs = Slice $b 'using System;' 'namespace EtgMultiplayer {'
$stubs = $stubs.Replace('class Mathf {','class Mathf { public static float Max(float a,float b){return Math.Max(a,b);}')
$stubs = $stubs.Replace('struct Vector3 {','struct Vector3 { public float sqrMagnitude {get{return x*x+y*y+z*z;}}')
$stubs = $stubs.Replace('struct Vector2 {',@'
struct Vector2 {
    public static Vector2 zero;
    public Vector2(float a,float b){x=a;y=b;}
    public float sqrMagnitude {get{return x*x+y*y;}}
    public static explicit operator Vector2(Vector3 v){return new Vector2(v.x,v.y);}
    public static Vector2 operator +(Vector2 a,Vector2 b){return new Vector2(a.x+b.x,a.y+b.y);}
    public static Vector2 operator -(Vector2 a,Vector2 b){return new Vector2(a.x-b.x,a.y-b.y);}
    public static Vector2 operator *(Vector2 v,float k){return new Vector2(v.x*k,v.y*k);}
    public static Vector2 operator /(Vector2 v,float k){return v*(1f/k);}
    public static Vector2 Lerp(Vector2 a,Vector2 b,float t){return a+(b-a)*t;}
'@)
$update = Member Mod 'private void Update('
$plan = Member Mod 'private static class FramePlan'
if ($update -cnotmatch '(?s)TickFrameReceive\(\);.*FramePlan\.RunGameplay\(this, dt\);' -or
    !$plan.Contains('plugin.TickFrameActors(dt);')) { throw 'Frame routing changed' }
$stages = (Member Mod 'private void TickFrameReceive(') + (Member Mod 'private void TickFrameActors(')
$order = [regex]::Matches($stages,'\b(?:PumpReceive\(\)|TickGhosts\(dt\)|TickPlayerCheese\(\));').Value -join ' '
if ($order -cne 'PumpReceive(); TickGhosts(dt); TickPlayerCheese();') { throw "Update changed: $order" }
$id = Source IdentityAnnouncements
$identityHost = Source SessionAuthorityAccess
$ui = Source ModPresentationUi
$uiNodes = @([Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($ui).GetRoot().Members.Members |
    Where-Object { $_.Identifier.ValueText -ceq 'NetworkPresentationUi' })
if ($uiNodes.Count -ne 1) { throw 'Missing current NetworkPresentationUi owner' }
function GhostBody([string]$name) {
    $methods = @($uiNodes[0].Members | Where-Object {
        $_.Identifier.ValueText -ceq $name -and $_.ParameterList.Parameters[0].Type.ToString() -ceq 'EtgMultiplayerPlugin.NetworkUiHost' })
    if ($methods.Count -ne 1) { throw "Missing true NetworkPresentationUi.$name" }
    # The existing fixture owns the projected state and rendering seams; execute
    # the real foreign-owner body with only the typed receiver seam flattened.
    $text = $methods[0].ToString().Replace('EtgMultiplayerPlugin.NetworkUiHost host, ', '').
        Replace('EtgMultiplayerPlugin.NetworkUiHost host', '').Replace('EtgMultiplayerPlugin.NetworkUiHost.', '').Replace('host.','')
    $text = $text -creplace '\b(ClearGhosts|PeerFloorMismatchSeconds|GhostWantsShip|MakeGhost|DriveGhostAnimation|PeerSlotForKey)\(host,?\s*', '$1('
    if ($text -cmatch '\bhost\b') { throw "Unbound UI port in $name" }
    $text
}
$cheese = @(
    $stubs
    'namespace EtgMultiplayer {'
    $peer
    Get-B09Wire403
    Slice (Source Protocol) 'public static class WireProtocol' '// Immutable identity of one host'
    'internal sealed class EtgMultiplayerActiveEffectsState {' + (Slice (Source ActiveEffectsState) 'internal readonly Dictionary<CheeseWheelItem, uint> activeItemLocalCheeses' 'internal readonly List<int> cheeseEatSlotScratch') + '}'
    $wireNode = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText((ReadFile (Unit 'IdentityAnnouncementWire'))).GetRoot().Members[0].Members[0]
    'internal static class IdentityAnnouncementWire { ' + ($wireNode.Members | Where-Object { $_.Declaration.Variables.Identifier.ValueText -ceq 'Size' }).ToString() + ' }'
    Slice $id 'internal sealed class IdentityAnnouncementCursor' 'internal static bool EnsureNamespace'
    Slice $id 'private static bool ContextCurrent' 'private static bool Newer'
    (Slice $id 'private static bool Current' 'internal static void Retire') + '}'
    'public partial class EtgMultiplayerPlugin {'
    Slice $identityHost 'private readonly IdentityAnnouncementAdmission.State' 'private void ResetIdentityAnnouncements'
    Member SessionAuthorityAccess 'private bool RemoteIdentityAdmitted('
    Slice $identityHost 'internal struct IdentityAnnouncementAccess' 'internal const uint PacketMagic'
    (Slice $identityHost 'internal IdentityAnnouncementAdmission.State State' 'internal uint RosterRevision') + '}'
    (Slice $b 'internal const int MaxPeers=3;' 'static void Routes()').Replace('internal sealed class Peer {','internal sealed class Peer : Pose {')
    Slice (Source Mod) 'private const float EnemyOutageHoldSlack' '// #366: an enemy'
    Slice (Source Session) 'private const float PeerTimeout' 'private const float FloorLoadPeerTimeout'
    Member Mod 'internal static bool ReplicaHeldByOutage('
    Member Mod 'private bool RemotePoseFresh('
    Slice (Source Mod) 'private readonly Dictionary<int, float> peerFloorMismatchSince' 'private readonly Dictionary<int, GhostCostume>'
    Slice $ui 'internal const float GhostFloorMismatchGraceSeconds' 'internal float PeerFloorMismatchSeconds'
    GhostBody PeerFloorMismatchSeconds
    GhostBody TickGhosts
    GhostBody PeerSlotForKey
    GhostBody GhostWantsShip
    "void Frame(float dt) { $order }"
@'
    const int FlagFlipX=1;
    internal class Pose {
        public byte charIdentity,presOverrideAnimKind,remoteOverrideAnimKind;
        public int presClip,presFrame,presClipFlags,presGunId,clipIndex,clipFrame,clipFlags;
        public bool flipX,presFlip,presGunPlayed;
        public float ghostFrameNudgeAt,lastPacketTime,lastPoseRenderTime,poseUpdatedAt,sprLocalX,presSprX,presGunAngle;
        public Vector3 netPos,prevNetPos;
        public Vector2 presGunOffset,smoothVel;
        public History history=new History(),playoutHistory=new History(),poseGate=new History(),playoutClock=new History();
    }
    internal struct PlayoutFrame { public byte overrideAnimKind; public int clip,flags,frame,gunId; public float sprX,gunAngle,gunOffsetX,gunOffsetY; }
    internal class History {
        public bool Started,HasPoseSeq;
        public int Count;
        public History Watermark {get{return this;}}
        public float RenderTime(float time){return time;}
        public bool Sample(float time,out float x,out float y,out PlayoutFrame f,out bool e){throw new Exception();}
        public bool TrySampleFromAge(float age,out float x,out float y,out float vx,out float vy){throw new Exception();}
    }
    float SendRateHz=60;
    bool RemotePlayout,RemotePlayerArrivalExtrapolation;
    int playoutLegacyFrames,playoutExtrapolatedFrames,playoutInterpolatedFrames;
    bool lastLocalValid=true,gameOverRequested,settlementPending,settlementFinalized,pastSceneActive,pastSceneIsPilot;
    float sinceLastRx,lastDownlinkGap,lastDownlinkGapEndedAt=-100f;
    List<int> scratchDeadIds=new List<int>();
    Dictionary<int,byte> ghostIdentity=new Dictionary<int,byte>();
    HashSet<int> ghostShips=new HashSet<int>(),ghostCostumes=new HashSet<int>(),ghostBodies=new HashSet<int>();
    static class DrawSmoothing {
        public static void Clear(Transform t){}
        public static void Corrected(Transform t,Vector2 a,Vector3 b){}
    }
    Vector3 InterpEntityHistory(History h,Vector3 a,Vector3 b,float t,float i){return b;}
    void ClearGhosts(){throw new Exception("unexpected global clear");}
    void ReleasePresentation(int slot){} void DestroyShadowPeer(int slot){} void RetirePlayerCardboardGhost(int slot){}
    void DriveGhostAnimation(Peer p,int key,GameObject body){} void EnsureRemoteOutline(int s,object o){}
    object BodySpriteFor(int key,GameObject body){return null;}
    void UpdateRemoteGunVisual(Peer p,GameObject body){} void TickShadowPlayer(Peer p,GameObject body){}
    void TickPresentation(float dt){} void TickMinimapMarkers(float dt){} void TickGhostCorpses(){}
    void PruneRemoteGunVisuals(){} void LogBoth(string s){}
    GameObject MakeGhost(Peer p){return new GameObject("replacement");}
    string GhostShape(GameObject body){return "";} GameObject PrefabBodyAnimator(GameObject body){return null;}
    string ShipCompare(tk2dBaseSprite sprite){return "";}
    byte[] pending;
    void PumpReceive(){
        if(pending==null)return;
        if(!PlayerCheeseWire.Valid(pending,ProtocolRevision)) throw new Exception("invalid test packet");
        if(IsClient) {
            if(!AcceptPlayerCheese(PlayerCheeseWire.ReadValidated(pending)))throw new Exception("not accepted");
        } else HandlePlayerCheeseUplink(pending,peers[manualPeer]);
        pending=null;
    }
    void Sample(PlayerCheeseWire.Frame f) { pending=PlayerCheeseWire.Encode(f,ProtocolRevision); Frame(.016f); }
    void Exercise() {
        byte slot=(byte)(IsClient?0:1);
        var pose=remotePlayers[slot];
        Sample(Live(slot,1));
        Check(Showing(slot),"initially attached");
        var view=cheeseViews[slot]; var old=view.Sprite; var body=ghosts[slot];
        Time.unscaledTime=4f; pose.lastPacketTime=1f;
        var newer=Live(slot,2); newer.X=27;
        Sample(newer);
        Check(!ghosts.ContainsKey(slot) && !body.activeInHierarchy && !old.renderer.enabled &&
            view.Ghost==null && view.Sprite==null && view.Frame.Instance==1 && view.Frame.Sequence==2 &&
            view.At==4f,"stale pose releases visual only after fresh receive");
        Time.unscaledTime=4.25f; pose.lastPacketTime=4.25f;
        Frame(.016f);
        Check(Showing(slot) && view.Sprite.transform.parent==ghosts[slot].transform &&
            view.Sprite.transform.localPosition.x==27 && view.At==4f,"pose alone restores latest sample");
        Check(!AcceptPlayerCheese(newer) && view.At==4f,"duplicate cannot refresh lease");
        Time.unscaledTime=4.75f; Frame(.016f);
        Check(!Showing(slot) && view.Frame.Instance==0 && !AcceptPlayerCheese(newer),"original deadline and watermark");

        Sample(Live(slot,3));
        for(int i=0;i<2;i++) {
            old=view.Sprite; body=ghosts[slot];
            if(i==0) pose.charIdentity++; else pastSceneIsPilot=pastSceneActive=true;
            var f=Live(slot,(uint)(4+i)); f.X=30+i;
            Sample(f);
            Check(!body.activeInHierarchy && old!=null && !old.renderer.enabled && Showing(slot) &&
                view.Sprite!=old && view.Ghost==ghosts[slot] && view.Sprite.transform.parent==view.Ghost.transform &&
                view.Sprite.transform.localPosition.x==f.X && view.Frame.Sequence==f.Sequence,"body rebuilt in same tick");
        }
        pose.hasPos=false; Sample(Live(slot,6));
        Check(view.Frame.Instance==1 && !Showing(slot),"temporary position gap");
        Sample(new PlayerCheeseWire.Frame{Slot=slot,Sequence=8});
        pose.hasPos=true; Frame(.016f);
        Check(!Showing(slot) && view.Frame.Instance==0 && !AcceptPlayerCheese(Live(slot,7)),"End during gap sticks");
        pose.hasPos=false; Sample(Live(slot,9));
        Bind(slot,90); remotePlayers[slot].lastPacketTime=Time.unscaledTime; Frame(.016f);
        Check(!Showing(slot) && view.Frame.Instance==0,"owner replacement retires");
        Sample(Live(slot,1)); Check(Showing(slot),"rebound owner fresh sequence");
        hostFloorCounter++; myFloor++; Frame(.016f);
        Check(!Showing(slot) && cheeseViews[slot].Frame.Instance==0,"floor change retires");
        Bind(slot,91); remotePlayers[slot].lastPacketTime=Time.unscaledTime;
        Sample(Live(slot,1)); Check(Showing(slot),"next floor lease");
        remotePlayers.Remove(slot); Frame(.016f);
        Check(!ghosts.ContainsKey(slot) && cheeseViews[slot].Frame.Instance==0,"orphan retires");
    }
    // Isolate the actual detach with the same staged sprite. Body construction,
    // replacement logging and creating a new Unity visual are not warm paths.
    static void WarmDetach() {
        var h=Node(false);
        h.Sample(Live(1,1));
        var view=h.cheeseViews[1]; var sprite=view.Sprite; var body=view.Ghost;
        const int n=8192;
        for(int pass=0;pass<2;pass++) {
            int count=pass==0?512:n;
            long start=GC.GetAllocatedBytesForCurrentThread();
            for(int i=0;i<count;i++) {
                view.Sprite=sprite; view.Ghost=body;
                sprite.gameObject.SetActive(true); sprite.renderer.enabled=true;
                h.DetachPlayerCheeseGhost(1);
                if(view.Sprite!=null || view.Ghost!=null || sprite.renderer.enabled || sprite.gameObject.activeInHierarchy ||
                    view.Frame.Instance!=1 || view.At!=1f) throw new Exception("detach changed lease or leaked graphic");
            }
            long bytes=GC.GetAllocatedBytesForCurrentThread()-start;
            if(pass==1) {
                Check(bytes==0,"warm detach");
                Console.WriteLine("cheese detach iterations={0} allocatedBytes={1}",n,bytes);
            }
        }
    }
    static void Warm(bool gap) {
        var h=Node(false);
        h.remotePlayers[1].hasPos=!gap;
        var packet=PlayerCheeseWire.Encode(Live(1,1),ProtocolRevision);
        const int n=8192;
        for(int pass=0;pass<2;pass++) {
            int count=pass==0?512:n;
            int before=h.relays;
            long start=GC.GetAllocatedBytesForCurrentThread();
            for(int i=0;i<count;i++) {
                ProjectileWire.WriteUInt32(packet,8,(uint)(before+i+1));
                h.pending=packet; h.Frame(.016f);
            }
            long bytes=GC.GetAllocatedBytesForCurrentThread()-start;
            if(pass==1) {
                Check(bytes==0 && h.relays==before+n && h.cheeseViews[1].Frame.Instance==1 &&
                    h.cheeseViews[1].Frame.Sequence==before+n && h.Showing(1)!=gap,"warm state");
                Console.WriteLine("cheese gap={0} iterations={1} allocatedBytes={2}",gap,n,bytes);
            }
        }
    }
    public static int Main() {
        Check(Wire403.Revision==255 && Wire403.CompatibilityRevision==403 && ProtocolRevision==255 && WireProtocol.CompatibilityRevision==414,"protocol");
        PickupObjectDatabase.item=new CheeseWheelItem{TransformationVFX=Source()};
        Node(false).Exercise(); Node(true).Exercise(); Warm(false); Warm(true); WarmDetach();
        Console.WriteLine("R15B cheese checks={0} failures={1}",checks,failures);
        return failures==0?0:1;
    }
}}
'@
) -join [Environment]::NewLine

function Probe($name,$code,$files) {
    $units = foreach ($f in $files) { Unit $f }
    $fw = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319'
    $dir = Join-Path ([IO.Path]::GetTempPath()) ('etgm-r15b-'+[guid]::NewGuid().ToString('N'))
    $cs = Join-Path $dir "$name.cs"
    $exe = Join-Path $dir "$name.exe"
    $temp,$tmp = $env:TEMP,$env:TMP
    $null = New-Item -ItemType Directory -Path $dir
    try {
        Plain $dir
        $env:TEMP=$env:TMP=$dir
        [IO.File]::WriteAllText($cs,$code)
        & "$fw/csc.exe" /nologo /noconfig /utf8output /target:exe /langversion:5 /optimize+ /codepage:65001 /nowarn:0649,0414,0169,0162 "/r:$fw/System.dll" "/r:$fw/System.Core.dll" "/out:$exe" $cs @units
        if ($LASTEXITCODE) { throw "$name C# 5 compile failed: $LASTEXITCODE" }
        Plain $exe
        & $exe
        if ($LASTEXITCODE) { throw "$name regression failed: $LASTEXITCODE" }
    } finally {
        $env:TEMP,$env:TMP=$temp,$tmp
        Plain $dir
        foreach ($path in $cs,$exe) {
            if (Test-Path -LiteralPath $path) { Plain $path; [IO.File]::Delete($path) }
        }
        [IO.Directory]::Delete($dir,$false)
    }
}
$failed = 0
try {
    Probe 'Holes' $holes @('EtgMultiplayerBlackHolePresentation','EtgMultiplayerBlackHoleAuthority',
        'BlackHolePresentationWire','BlackHolePresentationVisual','EtgMultiplayerProjectileWire','EtgMultiplayerPacketSlice','PoseBufferSlot','EtgMultiplayerEffectAttributionState')
} catch { Write-Warning $_; $failed++ }
try {
    Probe 'Cheese' $cheese @('EtgMultiplayerPlayerCheese','EtgMultiplayerPlayerCheeseWire','EtgMultiplayerProjectileWire',
        'PoseBufferSlot','EtgMultiplayerIdentityRosterCore','EtgMultiplayerRosterAnnouncementLedgerCore')
} catch { Write-Warning $_; $failed++ }
if ($failed) { throw "R15B failed probes=$failed" }
'R15B failures=0 allocatedBytes=0 wire=255 compat=414 nativeUnityExecution=false network=false'
