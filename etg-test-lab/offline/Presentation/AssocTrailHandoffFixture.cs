// Fixture members for the isolated C#5 product projection. Only engine objects and
// raw 77 input are supplied by the harness. No native game code is loaded.
private PlayerShot AdmittedBody(int slot,uint shot,ushort gun,bool negotiated=true,bool genuine=false) {
    var packet=ShotPkt(slot,shot,false);
    Array.Copy(BitConverter.GetBytes(gun),0,packet,PlayerShotHeaderSize+4,2);
    packet[PlayerShotHeaderSize+8]=1;packet[PlayerShotHeaderSize+9]=CompatShotShell.ForTrailTarget((byte)(genuine?1:0),true,negotiated);
    PlayerShotProductionEntry.AdmittedRows rows;
    if (!HandlePlayerShots(packet,out rows,negotiated) || !rows.Test(0))return null;
    var s=teammateShots[PlayerShotKey(slot,shot)];
    // The isolated renderer supplies Unity allocation; production decides draw.
    if(s.visual==null)s.visual=new tk2dSprite(); DrawAdmitted77(s);return s;
}
private CompatBeamMeshCodec.TrailPacket TrailRoute(int slot,uint mesh,uint shot,ushort gun,int start,byte part,bool assoc, ulong overrideLease=0) {
    var p=MakeRawGenericBeamPacket((byte)slot,mesh,1,gun,76,start,start==0?72:4,QuadPattern,
        new Vector3(1,1,0),0,new Color32(),0,22,1,0,0,0,0,64,0,0,3,4,new Color32());
    p[20]=1;p[21]=part;
    byte[] wire=p;
    if(assoc&&!CompatBeamMeshCodec.TryWrapTrail(true,p,shot,overrideLease!=0?overrideLease:(shot==13?902UL:1000UL+shot),out wire))throw new Exception("wrap");
    CompatBeamMeshCodec.TrailPacket r;
    if(!CompatBeamMeshCodec.TryReadRoute(true,wire,IsCompletePlayerMesh,out r))throw new Exception("route");
    return r;
}
private enum CoreDamageTypes {None}
private const int PlayerShotHeaderSize=Shape.HeaderSize, PlayerShotSourceOffset=20;
private int shotHeaderRejected,shotFrameRejected,shotEndedLatchDrops,shotStaleSequenceDrops,shotDescriptionDrops,shotCapacityDrops,playerShotSnapshotsReceived,teammateShotPoolHits,teammateShotPoolMisses;
private sealed class ShotDiag {internal HashSet<uint> loggedEndedLatchIds=new HashSet<uint>();}
private readonly ShotDiag playerShotsState=new ShotDiag();
private sealed class ProjectileStatePort {internal float replicaPresentationTime=-1f;}
private readonly ProjectileStatePort projectilesState=new ProjectileStatePort();
private sealed class ShotClockDiag {internal void RecordAnomaly(){} internal void RecordGap(byte kind){}}
private readonly ShotClockDiag playerShotSourceClock=new ShotClockDiag();
private bool TakeShotDropLog(){return false;}
private void WriteShotDropLog(string kind,string text){}
private void ShotMakeLog(bool local,NetworkProjectile frame){}
private void LatchRemoteGunShot(PlayerShot s){}
private void SpawnRemoteFireCasing(PlayerShot s){}
// Motion-model eligibility and native gun casing are independent of 77 admission and rendering.
private void UpdateTeammateShotModel(PlayerShot s,bool existing,float mappedSource){}
private static class PlayerShotModel {internal static bool Trace {get{return false;}}}
private sealed class NoopLifecycle {public void RecordRetiredShot(){}}
private readonly NoopLifecycle playerShotLifecycleCounters=new NoopLifecycle();
private void ChallengeFriendlyFireVisualEnded(ulong k){}
private void ReleaseTeammateShotVisual(PlayerShot s){if(s.visual!=null)s.visual.renderer.enabled=false;}
private bool PlayerShotOwnerCurrent(PlayerShotOwnerLease l){return l!=null&&l==fixtureAssocOwner&&l.binding==currentEnvelopeBinding;}
private bool TryPlayerShotOwner(byte[] b,out PlayerShotOwnerLease l){return TryPlayerShotOwner(b[5],BitConverter.ToInt32(b,12),BitConverter.ToUInt32(b,16),out l);}
private bool IsCompletePlayerShotPacket(byte[] b,bool e){return Shape.IsComplete(b,e,0,-1,MaxPeers);}
private uint fixtureShotSeq;
private byte[] ShotPkt(int slot,uint shot,bool end){
 var p=new byte[PlayerShotHeaderSize+(end?4:52)];Array.Copy(BitConverter.GetBytes(Magic),p,4);
 p[4]=(byte)(end?0x78:0x77);p[5]=(byte)slot;p[6]=1;p[7]=ProtocolRevision;
 Array.Copy(BitConverter.GetBytes(++fixtureShotSeq),0,p,8,4);Array.Copy(BitConverter.GetBytes(1),0,p,12,4);
 Array.Copy(BitConverter.GetBytes(currentEnvelopeBinding),0,p,16,4);Array.Copy(BitConverter.GetBytes(shot),0,p,PlayerShotHeaderSize,4);return p;
}
private void TestAssocHandoff(Gun gun) {
    var prefab=new Projectile(); prefab.SetChildSprites(prefab.sprite,new tk2dBaseSprite());
    gun.singleModule.projectiles.Clear();gun.singleModule.projectiles.Add(prefab);
    ushort g=(ushort)pickupWireMap.ToWirePickupId(gun.PickupObjectId,true);
    foreach(int slot in new int[]{0,2}) {
        IsClient=slot==0;mySlot=1;currentEnvelopeBinding=1;
        foreach(bool meshFirst in new bool[]{false,true}) {
            ClearPlayerMeshState();teammateShots.Clear();Array.Copy(CreateEndedTeammateShotsBySlot(),endedTeammateShotsBySlot,endedTeammateShotsBySlot.Length);playerShotSourceOffset[slot]=default(SourceOffsetEstimator);
            fixtureAssocOwner=new PlayerShotOwnerLease{slot=slot,floor=1,binding=1};
            PlayerShotOwnerLease received;uint mesh=140,shot=13;
            var first=TrailRoute(slot,mesh,shot,g,0,1,true);var last=TrailRoute(slot,mesh,shot,g,72,1,true);
            PlayerShot body=meshFirst?null:AdmittedBody(slot,shot,g);
            var sibling=AdmittedBody(slot,14,g,true,true);
            var bad=ShotPkt(slot,98,false);bad[PlayerShotHeaderSize+8]=1;bad[PlayerShotHeaderSize+9]=0x81;
            PlayerShotProductionEntry.AdmittedRows neg;
            Check("never negotiated marker rejected before any shot",!HandlePlayerShots(bad,out neg,false)&&!neg.Test(0));
            bad[PlayerShotHeaderSize+9]=0x80;
            Check("marker without bit0 rejected even on negotiated sender",!HandlePlayerShots(bad,out neg,true)&&!neg.Test(0));
            Check("associated stripped only for old recipient",last.ForRecipient(false)==last.Canonical && last.Canonical[20]==1&&last.ForRecipient(true)==last.Associated);
            Check("late fragment admitted",HandleRoutedPlayerMesh(last,out received)&&received==fixtureAssocOwner);
            Check("first lost: body remains",meshFirst||body.visual.renderer.enabled);
            Check("no partial mesh",!teammateMeshes.ContainsKey(PlayerShotKey(slot,mesh)));
            Check("completion admitted",HandleRoutedPlayerMesh(first,out received)&&received==fixtureAssocOwner);
            var live=teammateMeshes[PlayerShotKey(slot,mesh)];
            Check("no draw before actual upload",live.renderer==null&&(meshFirst||body.visual.renderer.enabled));
            ApplyPlayerMeshVisual(live);
            if(meshFirst)body=AdmittedBody(slot,shot,g);
            Check("one visible after same-art upload slot="+slot+" meshFirst="+meshFirst,
                live.renderer!=null&&live.renderer.enabled&&PlayerShotHasIndexedMesh(live.mesh)&&!body.visual.renderer.enabled);
            Check("distinct admitted body still visible",sibling.visual.renderer.enabled);
            foreach(int offset in new[]{72,0})Check("same-art 79 for independently visible 77",HandleRoutedPlayerMesh(TrailRoute(slot,159,14,g,offset,1,true),out received));
            ApplyPlayerMeshVisual(teammateMeshes[PlayerShotKey(slot,159)]);DrawAdmitted77(sibling);
            Check("independent same-art visible bit survives ready 79",sibling.visual.renderer.enabled);
            foreach(int start in new int[]{72,0})Check("plain part2 accepted",HandleRoutedPlayerMesh(TrailRoute(slot,141,shot,g,start,2,false),out received)&&received!=null);
            var independent=teammateMeshes[PlayerShotKey(slot,141)];ApplyPlayerMeshVisual(independent);
            Check("part2 independently drawable",independent.renderer!=null&&independent.renderer.enabled&&live.renderer.enabled);
            Check("terminal",HandlePlayerMeshEnds(MakeEndsPacket((byte)slot,mesh),out received)&&!teammateMeshes.ContainsKey(PlayerShotKey(slot,mesh)));
            DrawAdmitted77(body);Check("ended association blocks old 77",!body.visual.renderer.enabled);
            PlayerShotProductionEntry.AdmittedRows rows;
            uint endId=meshFirst?26u:25u;
            var retiring=AdmittedBody(slot,endId,g);var retiredVisual=retiring.visual;
            Check("real 78 stops fallback and removes row",HandlePlayerShotEnds(ShotPkt(slot,endId,true),out rows)&&rows.Test(0)&&
                !teammateShots.ContainsKey(PlayerShotKey(slot,endId))&&!retiredVisual.renderer.enabled&&IsTeammateShotEnded(slot,endId));
            Check("late 77 cannot undo 78",AdmittedBody(slot,endId,g)==null);
            var reused=AdmittedBody(slot,32,g);Check("real pool reset new ID visible, old stays ended",ReferenceEquals(reused,retiring)&&reused.visual.renderer.enabled&&IsTeammateShotEnded(slot,endId));
            uint prior=145;Check("7A before 79",HandlePlayerMeshEnds(MakeEndsPacket((byte)slot,prior),out received));
            long beforeConflict=meshConflictRejects;
            var clash=TrailRoute(slot,prior,20,g,0,1,true,902);
            Check("same authenticated owner: shot13/20 cannot share lease902",!HandleRoutedPlayerMesh(clash,out received)&&received==null&&meshConflictRejects==beforeConflict+1);
            var old=TrailRoute(slot,prior,20,g,0,1,true);
            Check("validated late kind5 neither forwards nor reconstructs",HandleRoutedPlayerMesh(old,out received)&&received==null&&!teammateMeshes.ContainsKey(PlayerShotKey(slot,prior))&&!pendingPlayerMeshes.ContainsKey(PlayerShotKey(slot,prior)));
            var late=AdmittedBody(slot,20,g);Check("late 77 cannot revive",!late.visual.renderer.enabled);
            var otherGun=AdmittedBody(slot,20,(ushort)(g+1));Check("changed gun descriptor rejected for same admitted id",otherGun==null);
            currentEnvelopeBinding++;
            Check("retired binding rejected",!HandleRoutedPlayerMesh(old,out received)&&received==null);
            RetirePlayerMeshes(slot);fixtureAssocOwner=new PlayerShotOwnerLease{slot=slot,floor=1,binding=currentEnvelopeBinding};
            DestroyTeammateShot(PlayerShotKey(slot,20),temporary:true);playerShotSourceOffset[slot]=default(SourceOffsetEstimator); var fresh=AdmittedBody(slot,20,g);Check("fresh owner not poisoned",fresh.visual.renderer.enabled);
            currentEnvelopeBinding=1;
        }
    }
}
