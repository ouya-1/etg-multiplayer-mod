internal struct PeerHandle {
    private readonly int value;internal PeerHandle(int v){value=v;}internal bool IsValid {get{return value!=0;}}
}
private readonly Dictionary<PeerHandle,Peer> peers=new Dictionary<PeerHandle,Peer>();
private PeerHandle manualPeer=new PeerHandle(1);
private readonly Dictionary<PeerHandle,byte[]> lastSent=new Dictionary<PeerHandle,byte[]>();
private readonly List<byte[]> proofPackets=new List<byte[]>();
private void SendTo(byte[] envelope,PeerHandle to){var copy=(byte[])envelope.Clone();lastSent[to]=copy;proofPackets.Add(copy);}
private Peer AddAssocPeer(int handle,int slot,bool capable){
    var h=new PeerHandle(handle);var p=new Peer{handle=h,assignedSlot=slot};
    ConfigureAssociation(p,capable);peers[h]=p;return p;
}
private void NewAssocScope(int slot){
    ClearPlayerMeshState();teammateShots.Clear();peers.Clear();lastSent.Clear();currentEnvelopeBinding=1;mySlot=1;
    fixtureAssocOwner=new PlayerShotOwnerLease{slot=slot,floor=1,binding=1,epoch=17,session=Guid.NewGuid()};
}
private void AssertRelayBytes(Peer peer,byte[] expected){
    byte[] w;bool sent=lastSent.TryGetValue(peer.handle,out w);Check("sent to actual peer "+peer.assignedSlot,sent);
    if(!sent)return;
    int h=WireProtocol.EnvelopeSize;
    Check("exact floor envelope length and identity",w.Length==h+expected.Length&&w[5]==WireProtocol.ScopeFloor&&BitConverter.ToUInt16(w,32)==expected.Length
        &&BitConverter.ToUInt32(w,8)==fixtureAssocOwner.epoch&&BitConverter.ToUInt32(w,28)==fixtureAssocOwner.binding&&BitConverter.ToUInt16(w,6)==fixtureAssocOwner.floor);
    var guid=fixtureAssocOwner.session.ToByteArray();bool equal=true;for(int i=0;i<16;i++)equal&=w[12+i]==guid[i];Check("relay preserved session",equal);
    equal=w.Length==h+expected.Length;for(int i=0;equal&&i<expected.Length;i++)equal&=w[h+i]==expected[i];Check("exact recipient wire kind="+expected[20]+" size="+expected.Length,equal);
}
private void TestP8Relay(Gun gun){
    TestP11SessionProof();
    // Each AddAssocPeer goes through the real offer and assignment admission.
    ushort g=(ushort)pickupWireMap.ToWirePickupId(gun.PickupObjectId,true);
    uint serial=700;
    foreach(bool newSource in new bool[]{false,true}){
        const int slot=2;IsClient=false;NewAssocScope(slot);
        var source=AddAssocPeer(1,slot,newSource);var modern=AddAssocPeer(2,1,true);var old=AddAssocPeer(3,3,false);
        uint mesh=++serial,shot=++serial;
        var head=TrailRoute(slot,mesh,shot,g,0,1,true);var tail=TrailRoute(slot,mesh,shot,g,72,1,true);
        if(!newSource){RelayPlayerMeshPacket(head.Associated,source.handle,false);Check("legacy source cannot claim kind5",lastSent.Count==0);}
        var session=fixtureAssocOwner.session;
        var sentModern=new List<byte[]>();var sentOld=new List<byte[]>();
        foreach(var p in new[]{tail,head}){
            lastSent.Clear();RelayPlayerMeshPacket(newSource?p.Associated:p.Canonical,source.handle,false);
            Check("relay sends exactly two, never source",lastSent.Count==2&&!lastSent.ContainsKey(source.handle));
            AssertRelayBytes(modern,newSource?p.Associated:p.Canonical);AssertRelayBytes(old,p.Canonical);
            sentModern.Add(lastSent[modern.handle]);sentOld.Add(lastSent[old.handle]);
            Check("canonical trailer exactly stripped",p.Associated.Length==24+p.Canonical.Length&&p.Canonical[20]==1&&p.Associated[20]==5);
        }
        Check("relay accounted actual mesh ID",source.highestPlayerMeshId==mesh);
        foreach(bool newDest in new[]{false,true}){
            // Actually deliver the bytes captured at the relay transport port, tail first.
            IsClient=true;NewAssocScope(slot);fixtureAssocOwner.session=session;AddAssocPeer(1,0,newDest);
            // 77 relay bytes are tested at the real producer/relay send port in W20-12, not invented here.
            var sent=newDest?sentModern:sentOld;int ix=0;
            foreach(var outer in sent){
                int prior=rangeDeliveries;
                HandlePacketRange(outer,0,outer.Length,manualPeer,true);
                Check("recipient admits actual transport datagram",rangeDeliveries==prior+1);
                if(ix++==0)Check("lost head cannot upload mesh",!teammateMeshes.ContainsKey(PlayerShotKey(slot,mesh)));
            }
            var live=teammateMeshes[PlayerShotKey(slot,mesh)];ApplyPlayerMeshVisual(live);
            Check("actual receiver display after relay",live.renderer.enabled&&PlayerShotHasIndexedMesh(live.mesh));
        }
    }
    {
        const int slot=2;IsClient=false;NewAssocScope(slot);var upstream=AddAssocPeer(1,slot,true);
        var modern=AddAssocPeer(2,1,true);var old=AddAssocPeer(3,3,false);
        uint mesh=++serial, shot=++serial;
        RelayPlayerMeshPacket(MakeEndsPacket(slot,mesh),upstream.handle,true);
        Check("normal 7A reaches both",lastSent.ContainsKey(modern.handle)&&lastSent.ContainsKey(old.handle));
        lastSent.Clear();proofPackets.Clear();var r=TrailRoute(slot,mesh,shot,g,0,1,true);
        RelayPlayerMeshPacket(r.Associated,upstream.handle,false);
        Check("End-first relay emits only reliable terminal, never drawable geometry",lastSent.Count==1&&lastSent.ContainsKey(modern.handle)&&proofPackets.Count==1);
        var end=proofPackets[0];int h=WireProtocol.EnvelopeSize;PlayerShotOwnerLease l;
        var body=AdmittedBody(slot,shot,g);Check("host retained association tombstone",body!=null&&!body.visual.renderer.enabled);
        IsClient=true;NewAssocScope(slot);AddAssocPeer(1,0,true);
        Check("repeated terminal is 7A",end.Length==h+12&&end[h+4]==0x7a&&HandlePlayerMeshEnds(PacketInput.CopyOwned(end,h,end.Length-h),out l));
        Check("End then delayed 79 cannot create geometry",HandleTransportPlayerMesh(r.Associated,out l)&&l==null&&!teammateMeshes.ContainsKey(PlayerShotKey(slot,mesh)));
        IsClient=true;NewAssocScope(slot);AddAssocPeer(1,0,true);
        var tail=TrailRoute(slot,mesh,shot,g,72,1,true);
        Check("79 before End can complete a live mesh",HandleTransportPlayerMesh(r.Associated,out l)&&HandleTransportPlayerMesh(tail.Associated,out l)&&teammateMeshes.ContainsKey(PlayerShotKey(slot,mesh)));
        Check("later End retires live mesh",HandlePlayerMeshEnds(PacketInput.CopyOwned(end,h,end.Length-h),out l)&&!teammateMeshes.ContainsKey(PlayerShotKey(slot,mesh)));
        body=AdmittedBody(slot,shot,g);Check("known association suppresses late 77",body!=null&&!body.visual.renderer.enabled);
    }
    foreach(bool client in new[]{false,true})foreach(bool capable in new[]{false,true})foreach(bool meshFirst in new[]{false,true}){
        int slot=client?0:2;IsClient=client;NewAssocScope(slot);var src=AddAssocPeer(1,slot,capable);
        Check("per-source negotiated admission",AcceptAssociatedSource(src.handle)==capable);
        uint mesh=++serial,shot=++serial;
        var head=TrailRoute(slot,mesh,shot,g,0,1,capable);var tail=TrailRoute(slot,mesh,shot,g,72,1,capable);
        PlayerShot body=meshFirst?null:AdmittedBody(slot,shot,g,capable);
        Action<CompatBeamMeshCodec.TrailPacket> receive=delegate(CompatBeamMeshCodec.TrailPacket p){
            var b=p.ForRecipient(capable);
            byte[] outer=EnvelopeCodec.RentForSend(b,b.Length,WireProtocol.ScopeFloor,1,fixtureAssocOwner.epoch,fixtureAssocOwner.session,fixtureAssocOwner.binding);
            try {
                byte[] padded=new byte[outer.Length+12];Array.Copy(outer,0,padded,7,outer.Length);
                int prior=rangeDeliveries,rejected=rangeRejected;
                if(capable){
                    var damaged=(byte[])padded.Clone();damaged[7+WireProtocol.EnvelopeSize+b.Length-1]^=128;
                    HandlePacketRange(damaged,7,outer.Length,src.handle,false);
                    Check("corrupt trailer blocked at actual socket range",rangeDeliveries==prior&&rangeRejected==rejected+1);
                    ConfigureAssociation(src,false);HandlePacketRange(padded,7,outer.Length,src.handle,false);ConfigureAssociation(src,true);
                    Check("unnegotiated kind5 blocked at real ingress",rangeDeliveries==prior&&rangeRejected==rejected+2);
                }
                HandlePacketRange(padded,7,outer.Length,src.handle,false);
                Check("real valid socket range delivered",rangeDeliveries==prior+1);
                if(!client)Check("host relay admitted",src.highestPlayerMeshId==mesh);
            } finally {EnvelopeCodec.ReturnAfterSend(outer);}
        };
        receive(tail);
        Check("lost first 79 has no drawable mesh",!teammateMeshes.ContainsKey(PlayerShotKey(slot,mesh)));
        if(!meshFirst)Check("first loss negotiated fallback only; mixed stays legacy",body!=null&&body.visual.renderer.enabled==capable);
        receive(head);
        var visual=teammateMeshes[PlayerShotKey(slot,mesh)];Check("before upload",visual.renderer==null);
        ApplyPlayerMeshVisual(visual);
        if(meshFirst)body=AdmittedBody(slot,shot,g,capable);
        Check("completed 79 uploaded and 77 not visible",visual.renderer.enabled&&PlayerShotHasIndexedMesh(visual.mesh)&&body!=null&&!body.visual.renderer.enabled);
    }
}
