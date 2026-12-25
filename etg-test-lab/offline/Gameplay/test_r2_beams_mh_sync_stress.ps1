#requires -Version 7.0
# Reuse the offline C# 5 compiler, Unity stubs and scratch cleanup from the relay fixture.
param([switch]$EmitMembers)
$ErrorActionPreference = 'Stop'
if (!$EmitMembers) {
    # Shared fixture already provides Peer.poseGate/floor and the Unity component helpers.
    # Both entry points must compile exactly the same stress projection, not inject duplicates.
    & (Join-Path $PSScriptRoot '../Networking/test_compat_beam_relay.ps1') -R2Stress
    exit $LASTEXITCODE
}

# Called inside the relay projection, not a separate model of the sender/receiver.
Get-Members 'EtgMultiplayerShadowPlayer.cs' @('PendingPrimary','PrimaryInbox','primaryInbox','transformedGunTargetIds','EffectiveGunPickupId')
Get-Members 'EtgMultiplayerPlayerShots.cs' @('CloneShotSource820')
Get-Members 'EtgMultiplayerPlayerMeshes.cs' @(
    'MeshWireSignature','ServiceLocalPlayerMesh','RelayPlayerMeshPacket','MeshSendFramesPerTick',
    'MaxQueuedMeshSendBytes','meshChunkSends','meshChunkEnvelopes','CreateMeshChunkEnvelopes',
    'meshFramesStartedThisTick','meshSkippedUnchanged','meshBudgetDeferrals',
    'meshFrameSendMsMax','meshFrameBytesMax','meshDirtyLatencyMsMax')
Get-Members 'EtgMultiplayerWorld.cs' @('IsWorldSessionEnvelopeReady','CurrentWorldFloor','TryWrapWorldPacketInto')
$hazardIndex = New-TestInputIndex -SourceFiles (Join-Path $src 'Networking/EtgMultiplayerMovingHazardWire.cs')
(Get-TestMember -Index $hazardIndex -Id 'T:EtgMultiplayer.MovingHazardWire').Source -creplace '\b(StructLayout|LayoutKind|FieldOffset)\b','System.Runtime.InteropServices.$1'
Get-Members 'EtgMultiplayerMovingHazards.cs' @('NextSequence','AcceptSequence','ComputeMovingHazardCorrection','ShouldCorrectSpinningTrapAngle') 'MovingHazardReplication'
'private static class WireProtocol {'
Get-Members 'EtgMultiplayerProtocol.cs' @(
    'Revision','EnvelopeSize','DatagramBudget','MaxInnerPayload','Magic','ReservedMustBeZero','MsgWorldEnvelope',
    'OffsetMagic','OffsetEnvelopeType','OffsetScope','OffsetFloor','OffsetSessionEpoch','OffsetWireSessionId',
    'OffsetOriginBinding','OffsetInnerLength','OffsetReserved','ScopeControl','ScopeRun','ScopeFloor',
    'ScopeUnknown','RunScopedTypes','ControlScopedTypes','ScopeOf') 'WireProtocol'
'}'
'private static class EnvelopeCodec {'
Get-Members 'EtgMultiplayerProtocol.cs' @('WriteInto','cachedWireSessionId','wireSessionIdBytes') 'EnvelopeCodec'
@'
    public static byte[] RentForSend(byte[] b,int n,byte scope,ushort floor,uint epoch,Guid session,uint binding)
    { return b; }
    public static void ReturnAfterSend(byte[] b) {}
}
'@
Get-Members 'EtgMultiplayerEnvMechanisms.cs' @(
    'SupplyDropAdmission','TryAdmitSupplyDrop','ClientSupplyDropDoEffectPrefix')
Get-Members 'EtgMultiplayerItemSustainedTxns.cs' @('RemoteMineExtantEffectField','ClientRemoteMineDetonatePrefix')
'private static class MasteryHiddenFloorRules {'
Get-Members 'EtgMultiplayerMasteryHiddenFloorRules.cs' @('ShouldSendClientRemoteMineDetonateRequest') 'MasteryHiddenFloorRules'
'}'

Get-Members 'EtgMultiplayerCombat.cs' @('NativeCombatOwner','nativeCombatOwner','NativeCombatOwnerSlot',
    'EnterNativeCombatOwner','CaptureNativeCombatOwner','LocalCombatOwnerSlot')
'private static class DirectItemDamage {'
Get-Members 'EtgMultiplayerCombat.cs' @('Apply') 'DirectItemDamage'
'}'

# Compile the actual boundary and loop header with a deterministic draw, replacing only game effects.
$sustained = Get-SourceText 'EtgMultiplayerItemSustainedTxns.cs'
$summons = Get-SourceText 'EtgMultiplayerRoomDamageControlSummons.cs'
$absorb = [regex]::Match($sustained,'if\s*\((sqrDist\s*<\s*[\d.]+f)\)\s*\{\s*projectile\.DieInAir\(\);')
$loop = [regex]::Match($summons,'(?m)^\s*(?:float|int)\s+\w+\s*=[^\r\n]*prefab\.MaxEnemiesToSpawn[^\r\n]*;\s*for\s*\([^\r\n]+\)')
if (!$absorb.Success -or !$loop.Success) { throw 'Cannot isolate native parity decisions' }
'private static bool Absorbs(float sqrDist) { return ' + $absorb.Groups[1].Value + '; }'
'private static int Attempts(float drawValue) { UnityEngine.Random.Draw=drawValue; var prefab=new Puzzle(); int n=0;'
$loop.Value
' n++; return n; }'

@'
private static void Require(bool ok, string message) { if (!ok) throw new Exception(message); }
private enum PeerHandle { Source, Recipient }
private readonly Dictionary<PeerHandle,Peer> peers = new Dictionary<PeerHandle,Peer>();
private PeerHandle manualPeer = PeerHandle.Source;
private uint sessionEpoch = 1;
private Guid wireSessionId = Guid.NewGuid();
private uint LocalOriginBinding() { return 7; }
private long worldPacketsDroppedNoSession;
private int forwarded;
private void SendTo(byte[] b, PeerHandle to) {
    Require(to == PeerHandle.Recipient && b[5] == 2, "noncanonical relay");
    forwarded++;
}
private int CountAssigned() { return 1; }
private void SendWorldPacket(byte[] b, PeerHandle to) { throw new Exception("unexpected single"); }
private void BroadcastWorldPacket(byte[] b) { throw new Exception("unexpected broadcast"); }
private struct TransportSendPolicy {}
private interface IReadySendBatch {}
private class Batch : IReadySendBatch {}
private readonly Batch activeTransport = new Batch();
private struct SteamSocketSend {
    public PeerHandle Peer;
    public TransportSendPolicy Policy;
    public byte[] Buffer;
    public int Count;
}
private int? RejectSendTo(byte[] b, PeerHandle to, out TransportSendPolicy policy) {
    policy = new TransportSendPolicy(); return null;
}
private int batches;
private byte[][] first = new byte[29][];
private void SubmitReadySends(IReadySendBatch batch, SteamSocketSend[] sends, int count, bool retry) {
    Require(batch == activeTransport && count == 29 && retry, "batch shape");
    int sum=0;
    for(int i=0;i<count;i++) {
        byte[] b=sends[i].Buffer;
        int h=WireProtocol.EnvelopeSize;
        Require(b.Length==sends[i].Count && BitConverter.ToUInt16(b,32)==b.Length-h
            && b[h+6]==(i==28 ? 32 : 72) && BitConverter.ToUInt16(b,h+28)==72*i
            && BitConverter.ToUInt32(b,h+12)==(uint)(batches+1), "alias, size or sequence");
        if (batches==0) first[i]=b;
        Require(first[i]==b, "not reused");
        sum += b.Length;
    }
    Require(sum == 31572, "wire size");
    batches++;
    Array.Clear(sends,0,count);
}
private void FullFrames(LocalPlayerMesh local, int n) {
    for(int i=0;i<n;i++) {
        meshFramesStartedThisTick=0;
        int budget=12288;
        local.frame.shot.position.x = (float)(batches%2);
        ServiceLocalPlayerMesh(local,(uint)(batches+1),ref budget);
    }
}
private void CheckBatch(Func<long> allocated) {
    PlayerMeshFrame f=new PlayerMeshFrame { vertexCount=2048, pattern=QuadPattern, flags=1,
        vertices=new Vector3[2048], uv=new Vector2[2048], colors=new Color32[2048] };
    f.shot.id=9; f.shot.kind=3; f.shot.template=65535;
    LocalPlayerMesh l=new LocalPlayerMesh { frame=f, isBeam=true };
    FullFrames(l,32);
    long before=allocated();
    FullFrames(l,512);
    long delta=allocated()-before;
    Require(batches==544 && meshQueuedSendBytes==0 && delta==0,"batch allocation: "+delta);
    Console.WriteLine("PASS 512 warm 29-chunk client frames: "+delta+" B, 31572 wire bytes/frame, distinct reused envelopes");
}
private static byte[] Chunk(uint seq, int start) {
    return MakeRawGenericBeamPacket(1,99,seq,65535,76,start,start==0?72:4,QuadPattern,
        Vector3.zero,0f,new Color32(),0,0,1,0,0,0f,0f,1,1,1,1,1,new Color32());
}
private void CheckRelay() {
    IsClient=false;
    peers[PeerHandle.Source]=new Peer { assignedSlot=2, handle=PeerHandle.Source };
    peers[PeerHandle.Recipient]=new Peer { assignedSlot=3, handle=PeerHandle.Recipient };
    byte[] head=Chunk(2,0), tail=Chunk(2,72);
    RelayPlayerMeshPacket(tail,PeerHandle.Source,false);
    Require(forwarded==1,"partial not relayed");
    for(int i=0;i<512;i++) RelayPlayerMeshPacket(tail,PeerHandle.Source,false);
    Require(forwarded==1,"partial duplicate");
    RelayPlayerMeshPacket(head,PeerHandle.Source,false);
    RelayPlayerMeshPacket(tail,PeerHandle.Source,false);
    RelayPlayerMeshPacket(Chunk(1,0),PeerHandle.Source,false);
    Require(forwarded==2 && playerMeshFramesReceived==1,"committed duplicate/stale");
    RelayPlayerMeshPacket(MakeEndsPacket(1,99),PeerHandle.Source,true);
    RelayPlayerMeshPacket(Chunk(3,0),PeerHandle.Source,false);
    Require(forwarded==3 && genericBeamReceiver.ActiveCount==0,"ended chunk");
    IsClient=true;
    Console.WriteLine("PASS host relay: accepted partial and completion only; duplicate, stale and ended chunks not forwarded");
}
private void CheckChildren(Func<long> allocated) {
    PlayerController user=GameManager.Instance.PrimaryPlayer;
    Projectile p=new Projectile { Owner=user, sprite=null };
    p.beam=new BasicBeamController { Owner=user, projectile=p };
    tk2dBaseSprite body=new tk2dTiledSprite(), muzzle=new tk2dTiledSprite(), left=new tk2dTiledSprite(),
        right=new tk2dTiledSprite(), pierce=new tk2dTiledSprite();
    p.SetChildSprites(body,muzzle,left,right);
    RegisterLocalBeamImmediate(p.beam,false);
    localBeamRegistry[p.beam].bodySprite=body;
    DiscoverLocalPlayerMeshesFromRegistry(false);
    Require(localPlayerMeshes.Count==4,"muzzle and two impacts");
    uint old=localPlayerMeshes[left.filter].frame.shot.id;
    uint stable=localPlayerMeshes[right.filter].frame.shot.id;
    p.SetChildSprites(body,muzzle,left,right,pierce);
    DiscoverLocalPlayerMeshesFromRegistry(false);
    Require(localPlayerMeshes.Count==5 && localPlayerMeshes.ContainsKey(pierce.filter),"late piercing impact");
    p.SetChildSprites(body,pierce,right,muzzle);
    DiscoverLocalPlayerMeshesFromRegistry(false);
    Require(localPlayerMeshes.Count==4 && !localPlayerMeshes.ContainsKey(left.filter)
        && pendingPlayerMeshEnds.ContainsKey(old) && localPlayerMeshes[right.filter].frame.shot.id==stable,"detached ID");
    tk2dBaseSprite[] more={body,muzzle,left,right,pierce}, fewer={body,pierce,right,muzzle};
    for(int i=0;i<128;i++) {
        p.SetChildSprites((i&1)==0 ? more : fewer);
        DiscoverLocalPlayerMeshesFromRegistry(false);
        pendingPlayerMeshEnds.Clear();
    }
    long before=allocated();
    for(int i=0;i<8192;i++) {
        p.SetChildSprites((i&1)==0 ? more : fewer);
        DiscoverLocalPlayerMeshesFromRegistry(false);
        Require(localPlayerMeshes.Count==((i&1)==0 ? 5 : 4) && pendingPlayerMeshEnds.Count==(i&1),"live churn");
        pendingPlayerMeshEnds.Clear();
    }
    long delta=allocated()-before;
    Require(delta==0 && localPlayerMeshes.Count==4 && localPlayerMeshes[right.filter].frame.shot.id==stable,"child allocation: "+delta);
    p.SetChildSprites(body,left);
    DiscoverLocalPlayerMeshesFromRegistry(false);
    Require(localPlayerMeshes[left.filter].frame.shot.id!=old && pendingPlayerMeshEnds.ContainsKey(stable),"child resurrection");
    Console.WriteLine("PASS muzzle, dual impacts, late piercing impact, retired IDs and fresh replacements; 8192 warm churn scans: "+delta+" B");
}

private class Puzzle { public float MaxEnemiesToSpawn=6f; }
private class SupplyDropItem : PlayerItem { public int improvementSynergy; public GameObject gameObject=new GameObject(); }
private class RemoteMineItem : PlayerItem { public RemoteMineController m_extantEffect; }
private class RemoteMineController {
    public GameObject gameObject=new GameObject();
    public Transform transform=new Transform();
    public MineSprite sprite=new MineSprite();
}
private class MineSprite { public Vector2 WorldCenter=new Vector2(1,2); }
private static class AkSoundEngine { internal static int played; public static void PostEvent(string name,GameObject go) { played++; } }
private const byte SupplyDropTrapAction=1, RemoteMineDetonateTrapAction=2;
private bool admit;
private int attempts;
private bool SendCustomEnvironmentTrapRequest(int id, Vector2 pos, byte action) { attempts++; return admit; }

private void CheckItems(PlayerController user) {
    SupplyDropItem drop=new SupplyDropItem { LastOwner=user, PickupObjectId=33 };
    SupplyDropItem state;
    Require(!SupplyDropAdmission.Prefix(drop,user,out state) && SupplyDropAdmission.admitted==null,"refused use consumed");
    SupplyDropAdmission.Finalizer(state);
    Require(ClientSupplyDropDoEffectPrefix(drop,user) && AkSoundEngine.played==0,"suppressed refused effect");
    RemoteMineController mine=new RemoteMineController();
    RemoteMineItem item=new RemoteMineItem { LastOwner=user, PickupObjectId=44, m_extantEffect=mine };
    Require(!ClientRemoteMineDetonatePrefix(item,user) && item.m_extantEffect==mine && mine.gameObject.activeInHierarchy,
        "refused mine was cleared or detonated");
    admit=true;
    int n=attempts;
    Require(SupplyDropAdmission.Prefix(drop,user,out state) && !ClientSupplyDropDoEffectPrefix(drop,user)
        && AkSoundEngine.played==1 && attempts==n+1,"double admission or effect");
    SupplyDropAdmission.Finalizer(state);
    Require(ClientRemoteMineDetonatePrefix(item,user) && item.m_extantEffect==null && !mine.gameObject.activeInHierarchy,
        "accepted mine not retired");
    Require(Absorbs(1.99999f) && !Absorbs(2f) && !Absorbs(2.0001f),"squared distance");
    Require(Attempts(2f)==2 && Attempts(2.3f)==3 && Attempts(3f)==3,"ritual draw");
    Console.WriteLine("PASS Supply Drop and Remote Mine refusal preserves state; retry admitted once");
    Console.WriteLine("PASS Relodestone squared distance < 2.0; Puzzle Box draw 2.3 -> 3 attempts");
}
private Guid ParticipantForSlot(int slot) { return Guid.Empty; }
private enum CoreDamageTypes { Normal }
private enum DamageCategory { Normal }
private class PixelCollider {}
private class HealthHaver {
    public int uplinks;
    public bool fail;
    public void ApplyDamage(float amount, Vector2 direction, string source, CoreDamageTypes types,
        DamageCategory category, bool ignoreFrames, PixelCollider collider, bool ignoreCaps) {
        if (Instance.NativeCombatOwnerSlot()==0 && nativeCombatOwner.relayOnClient) uplinks++;
        if (fail) throw new InvalidOperationException();
    }
}
private void CheckOwnerScope(PlayerController player) {
    HealthHaver target=new HealthHaver();
    NativeCombatOwner previous=CaptureNativeCombatOwner(-1,false);
    nativeCombatOwner=previous;
    DirectItemDamage.Apply(target,1,Vector2.zero,"item",0,0,false,null,false,new PlayerItem { LastOwner=player });
    DirectItemDamage.Apply(target,1,Vector2.zero,"item",0,0,false,null,false,new PlayerController());
    Require(target.uplinks==1 && nativeCombatOwner==previous,"non-owner relayed");
    target.fail=true;
    try { DirectItemDamage.Apply(target,1,Vector2.zero,"item",0,0,false,null,false,player); }
    catch (InvalidOperationException) {}
    Require(target.uplinks==2 && nativeCombatOwner==previous,"owner scope leaked");
    nativeCombatOwner=null;
    Console.WriteLine("PASS direct item damage: local owner only, previous scope restored after exception");
}
private static void CheckMovingHazards() {
    var hazards=new[] {
        new MovingHazardWire.Record { Id=7, Kind=MovingHazardWire.KindMovingPlatform, CurrentIndex=3, X=2f, Y=-1f,
            Flags=MovingHazardWire.FlagNodeDelay, WaitSeconds=.75f, WaitSequence=9 },
        new MovingHazardWire.Record { Id=8, Kind=MovingHazardWire.KindSpinningTrap, Value=3f }
    };
    uint sent=uint.MaxValue, last=uint.MaxValue, received;
    byte[] packet=MovingHazardWire.Encode(NextSequence(ref sent),WireProtocol.Revision,hazards);
    MovingHazardWire.Record[] rows;
    Require(packet.Length==68 && packet[4]==0x7f && packet[7]==255 && packet[6]==2,"hazard wire layout");
    Require(MovingHazardWire.TryRead(packet,WireProtocol.Revision,out received,out rows)
        && received==1 && AcceptSequence(ref last,received) && !AcceptSequence(ref last,received)
        && !AcceptSequence(ref last,uint.MaxValue) && last==1,"hazard wrap/duplicate/stale");
    Require(rows.Length==2 && rows[0].Id==7 && rows[0].WaitSeconds==.75f && rows[0].WaitSequence==9
        && rows[1].Id==8 && rows[1].Value==3f,"hazard round trip");
    float correctedX,correctedY;
    Require(ComputeMovingHazardCorrection(0,0,rows[0].X,rows[0].Y,3,rows[0].CurrentIndex,out correctedX,out correctedY)==1
        && correctedX==1f && correctedY==-.5f && !ShouldCorrectSpinningTrapAngle(358,rows[1].Value)
        && ShouldCorrectSpinningTrapAngle(357,rows[1].Value),"hazard phase correction");
    packet[17]=0;
    Require(!MovingHazardWire.Valid(packet,WireProtocol.Revision)
        && !MovingHazardWire.TryRead(packet,WireProtocol.Revision,out received,out rows) && rows==null,"delay without flag");
    Console.WriteLine("PASS moving hazards: 0x7F platform wait and spin, wrap, duplicate/stale rejection, unflagged delay rejected");
}
private int RunR2Stress() {
    var method=typeof(GC).GetMethod("GetAllocatedBytesForCurrentThread",Type.EmptyTypes);
    Require(method!=null,"allocation counter required");
    Func<long> allocated=(Func<long>)Delegate.CreateDelegate(typeof(Func<long>),method);
    allocated();
    GameManager.Instance.PrimaryPlayer=new PlayerController();
    CheckRelay();
    CheckBatch(allocated);
    CheckChildren(allocated);
    CheckMovingHazards();
    CheckItems(GameManager.Instance.PrimaryPlayer);
    CheckOwnerScope(GameManager.Instance.PrimaryPlayer);
    return 0;
}
'@
