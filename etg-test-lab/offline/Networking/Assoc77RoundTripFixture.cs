using System;
using System.Collections.Generic;
using UnityEngine;
namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {
 private const byte MsgHello=9,MsgSlotAssign=3,HelloRequesterBoundBlankAck=8;private int PacketSize=24;
 private Guid admissionAttemptId=Guid.NewGuid(),connectionProcessId=Guid.NewGuid();
 private byte[] lastHandshake;private bool dropAssignment,teamEntryCommitted;
 private sealed class IdCursor{public bool NonWrapping;}private IdCursor playerMeshIdCursor=new IdCursor();
 private static class ContentManifest{internal const int HelloSize=64,HelloFingerprintOffset=40,HelloAttemptOffset=44,HelloCompatibilityOffset=60;}
 private static class Foyer{public static bool DoMainMenu;}
 private static class IdentityWireBits{public static void Write(byte[] d,int i,uint n){BitConverter.GetBytes(n).CopyTo(d,i);}public static void Write(byte[] d,int i,int n){BitConverter.GetBytes(n).CopyTo(d,i);}}
 private static Guid ReadParticipantId(byte[] b,int i){var g=new byte[16];Array.Copy(b,i,g,0,16);return new Guid(g);}
 private static void EnsureWireSession(EtgMultiplayerPlugin p){if(p.wireSessionId==Guid.Empty)p.wireSessionId=Guid.NewGuid();}
 private static uint BindPeerOrigin(EtgMultiplayerPlugin p,Peer peer){return peer.originBinding;}
 private uint LocalContentFingerprint(){return 1;}private void ClearPendingGoopBaselineRefusal(){} private void RetireBigShotgunRequests(){}
 private byte[] BuildPacket(byte op,int slot,Vector3 v,byte rev){var b=new byte[24];BitConverter.GetBytes(Magic).CopyTo(b,0);b[4]=op;b[5]=(byte)slot;b[6]=rev;return b;}
 /*SRC_BUILDER*/ /*SRC_SEND*/ /*SRC_SESSION*/
 private void SendOffer14(){var port=this;uint content=LocalContentFingerprint();/*SRC_HELLO*/port.SendTo(packet,port.manualPeer);}
 private void Apply14(byte[] data,Peer connection){/*SRC_APPLY*/wireSessionId=ReadParticipantId(data,24);localOriginBinding=BitConverter.ToUInt32(data,40);mySlot=data[5];}
 private void Offer14(byte[] packet,Peer peer){/*SRC_HOST*/ApplyMeshRosterPolicy(this,peer);}
 private static void Neg14(EtgMultiplayerPlugin h,Peer src,EtgMultiplayerPlugin s,Peer server,bool capable){
  s.IsClient=true;s.hosting=false;s.manualPeer=server.handle;s.wireSessionId=Guid.Empty;s.participantId=src.participantId;
  if(capable)s.SendOffer14();else{s.admissionAttemptId=Guid.Empty;s.SendOffer14();s.admissionAttemptId=Guid.NewGuid();}
  h.Offer14(s.lastHandshake,src);var a=BuildSlotAssignment(h,src);h.currentEnvelopeBinding=src.originBinding;
  Check(!h.NegotiatedMarker77Source(src.handle),"construction does not grant history");h.dropAssignment=true;h.SendTo(a,src.handle);h.dropAssignment=false;
  Check(!h.NegotiatedMarker77Source(src.handle),"failed assignment does not grant history");h.SendTo(a,src.handle);
  Check(s.TryAdmitSlotAssignment(h.lastHandshake),"real assignment admitted");s.Apply14(h.lastHandshake,server);
  Check(h.NegotiatedMarker77Source(src.handle)==capable&&s.NegotiatedMarker77Source(server.handle)==capable,"actual successful send and client admission");
 }
 private static bool p16SoleArt;
 private sealed class Format16 { /*FREEZE16*/ }
 private static byte[] Route14(bool fallback,bool old,byte[] frozen, Guid wire, Guid identity,bool ordinaryFirst=false){
  var h=new EtgMultiplayerPlugin();h.wireSessionId=wire;var src=h.Join(1);src.participantId=identity;var s=new EtgMultiplayerPlugin();var server=s.Join(0);Neg14(h,src,s,server,true);
  byte[] held=frozen;if(held==null){s.capturePayload=true;var proj=s.Make(false);s.CaptureLocalPlayerShot(proj);var local=s.localPlayerShots[proj];var mesh=new Format16();
  if(ordinaryFirst)Check(!mesh.FreezeTrailFormat(0,0),"first published ordinary format");
  p16SoleArt=fallback;try{local.fallbackFormat=fallback && mesh.FreezeTrailFormat(local.frame.id,local.productionLease);
  if(ordinaryFirst)Check(mesh.formatFrozen&&mesh.associatedShot==0&&!local.fallbackFormat,"late binding cannot promote frozen ordinary mesh");
  s.Step();held=s.currentPayload;}finally{p16SoleArt=false;}}Check(held!=null&&held[4]==0x77&&held[5]==1&&BitConverter.ToUInt32(held,16)==src.originBinding&&held[PlayerShotHeaderSize+9]==(fallback?(ordinaryFirst?0:129):1),"original client-generated frozen header and row");
  var frozenBytes=(byte[])held.Clone();var target=h.Join(2);var other=new EtgMultiplayerPlugin();var c=other.Join(0);Neg14(h,target,other,c,!old);h.currentEnvelopeBinding=src.originBinding;
  if(old){var rev=BuildSlotAssignment(h,src);h.SendTo(rev,src.handle);Check(s.TryAdmitSlotAssignment(rev),"real revoke admitted");s.Apply14(rev,server);}
  Check(src.associatedMeshes==!old && server.associatedMeshes==!old&&h.NegotiatedMarker77Source(src.handle),"sticky in-flight history after revoke");
  h.Step();h.capturePayload=true;h.playerShotOwners[1]=new PlayerShotOwnerLease{owner=src,lifetime=h.playerShotLifetime,session=h.wireSessionId,epoch=h.sessionEpoch,floor=h.hostFloorCounter,slot=1,binding=src.originBinding};
  var bad=(byte[])held.Clone();bad[PlayerShotHeaderSize+9]=0x80;h.RelayPlayerShotPacket(bad,src.handle,false);Check(h.playerShotProduction.Count==0,"invalid marker rejected");
  h.RelayPlayerShotPacket(held,src.handle,false);h.Step();var outp=h.currentPayload;
  Check(outp!=null&&h.lastPeer.Equals(target.handle)&&outp.Length==held.Length,"actual emitted target");for(int i=0;i<held.Length;i++)Check(frozenBytes[i]==held[i]&&outp[i]==(old&&fallback&&i==PlayerShotHeaderSize+9?0:held[i]),"relay byte "+i);
  src.connectionGeneration++;server.connectionGeneration++;Check(!h.NegotiatedMarker77Source(src.handle)&&!s.NegotiatedMarker77Source(server.handle),"new generation refuses old history");return held;
 }
 public static string P10Only(){Route14(true,false,null,Guid.NewGuid(),Guid.NewGuid(),true);foreach(bool f in new[]{false,true}){Guid w=Guid.NewGuid(),id=Guid.NewGuid();var frozen=Route14(f,false,null,w,id);Check(ReferenceEquals(frozen,Route14(f,true,frozen,w,id)),"both recipient scenarios used same frozen buffer");}return "P14 actual assignment send/admit, frozen 77 peer byte equality; checks="+checks;}
} }