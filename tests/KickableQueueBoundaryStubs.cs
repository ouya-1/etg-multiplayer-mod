using System;
using System.Collections.Generic;
namespace EtgMultiplayer
{
    public class CrestOfferingFrame { public uint operation; }
    public struct TorchEvent { public bool Request;public int Slot,Id;public uint Revision;public float X,Y; }
    public struct DemonFaceWaterEvent { public bool Request;public int Slot,Id;public uint Sequence;public float X,Y; }
    public struct CrestDoorEvent { public int Id;public uint Sequence;public float X,Y; }
    public static class TorchWire { public const byte EnvironmentKind=11;public static TorchEvent Read(byte[] data) { throw new NotSupportedException(); } }
    public static class DemonFaceWaterWire { public const byte EnvironmentKind=12;public static DemonFaceWaterEvent Read(byte[] data) { throw new NotSupportedException(); } }
    public static class RatTrapdoorWire { public const byte EnvironmentKind=14,State=1;public static object Read(byte[] data) { throw new NotSupportedException(); } }
    public static class RatMazeWire { public const byte EnvironmentKind=18; }
    public static class CrestDoorWire
    {
        public const byte EnvironmentKind=15,RequestStatus=1;
        public static bool TryReadRequest(byte[] data,uint magic,byte revision,byte slot,out CrestDoorEvent value)
        { value=new CrestDoorEvent();throw new NotSupportedException(); }
    }
    public partial class EtgMultiplayerPlugin
    {
        private const byte BigShotgunEnvironmentKind=16,EnvironmentHangingRequest=21;
        private const byte EnvironmentCursePot=8,EnvironmentChest=3,EnvironmentMajor=2;
        private const float EnvironmentRequestTotalTimeout=4f;
        private int environmentActorSlot;
        private float environmentActorExpiresAt,trapIndexRefreshAt;
        private PendingEnvironmentRequest resolvingEnvironmentTrap;
        private void ApplyEnvironmentTrapRequest(int id,int slot,uint txn,PeerHandle source,UnityEngine.Vector2 position,
            byte direction,byte[] packet,bool retryOnIndexMiss) { throw new NotSupportedException("Wrong trap route"); }
        private sealed class CrestOfferingTransaction { }
        private readonly Dictionary<uint,CrestOfferingTransaction> crestOfferings=new Dictionary<uint,CrestOfferingTransaction>();
        private void RejectCrestOffering(CrestOfferingTransaction transaction) { throw new NotSupportedException(); }
        private void BeginCrestOffering(CrestOfferingTransaction transaction,int slot) { throw new NotSupportedException(); }
        private byte ApplyBigShotgunRequest(byte[] packet,int slot) { throw new NotSupportedException(); }
        private byte ApplyRatTrapdoorRequest(object packet) { throw new NotSupportedException(); }
        private byte ApplyDemonFaceWaterRequest(DemonFaceWaterEvent packet) { throw new NotSupportedException(); }
        private byte ApplyCrestDoorRequest(byte[] packet,int slot) { throw new NotSupportedException(); }
        private void HandleRatMazeInput(byte[] packet,Peer peer) { throw new NotSupportedException(); }
        private byte ApplyHangingInteractionRequest(byte[] packet,int slot) { throw new NotSupportedException(); }
    }
}
