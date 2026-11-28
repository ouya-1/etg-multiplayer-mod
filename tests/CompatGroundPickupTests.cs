using System;
using System.Collections.Generic;
using EtgMultiplayer;
using UnityEngine;

// Native inventory objects are not instantiated. The packet and state encoders,
// decoders and map are the product sources, with different local tables per end.
namespace UnityEngine { public struct Vector2 { public float x,y; public Vector2(float x,float y){this.x=x;this.y=y;} } }
namespace EtgMultiplayer
{
    public static class PickupObjectDatabase
    {
        public static List<PickupObject> items;
        public static PickupObject GetById(int id) { return id >= 0 && id < items.Count ? items[id] : null; }
    }
    public class MetronomeItem : PassiveItem { }
    public partial class EtgMultiplayerPlugin
    {
        const uint Magic=0x4D475445; const byte ProtocolRevision=255;
        const byte MsgPickupDrop=0x50, MsgPickupSpawn=0x51, MsgPickupRemove=0x53, MsgSellPickup=0x5D;
        const int NpcJailKeyId=392, PickupHeaderSize=40, PickupStateMinimum=31, MaxPickupStateBytes=900;
        private List<PickupObject> installed;
        private static EtgMultiplayerPlugin current;
        private static EtgMultiplayerPlugin Instance { get { return current; } set { current=value; PickupObjectDatabase.items=value.installed; } }
        CompatPickupWireMap pickupWireMap;
        bool IsClient; int myFloor=1,hostFloorCounter=1;
        static bool IsFinite(float x){return !float.IsNaN(x) && !float.IsInfinity(x);}
        static int checks, failures;
        static void Check(bool value,string name){checks++; if(!value){failures++;Console.WriteLine("FAIL "+name);}}
        static EtgMultiplayerPlugin End(int primary,int merge,bool addEarlierKey=false)
        {
            var items=new List<PickupObject>(); for(int i=0;i<=Math.Max(primary,merge);i++) items.Add(null);
            items[0]=new Gun{PickupObjectId=0}; items[73]=new PickupObject{PickupObjectId=73}; items[primary]=new Gun {PickupObjectId=primary}; items[merge]=new Gun{PickupObjectId=merge};
            var keys=new CompatPickupCatalog(); keys.Register("example:b",primary);keys.Register("example:a",merge);
            if(addEarlierKey){items[11]=new Gun{PickupObjectId=11};keys.Register("example:0",11);}
            var map=CompatPickupWireMap.Build(items,keys);
            var old=PreGroundWireMap.Build(items,keys);
            byte[] oldOffer=new byte[80]; CompatCatalogHello.Write(oldOffer,64,old.CatalogStamp,old.LayoutStamp);
            Check(!CompatCatalogHello.Matches(oldOffer,64,true,map.CatalogStamp,map.LayoutStamp),"pre-ground-and-mapped-layouts-do-not-negotiate");
            var beforeStamp=PreStampWireMap.Build(items,keys);
            CompatCatalogHello.Write(oldOffer,64,beforeStamp.CatalogStamp,beforeStamp.LayoutStamp);
            Check(!CompatCatalogHello.Matches(oldOffer,64,true,map.CatalogStamp,map.LayoutStamp),"pre-trailer-candidate-cannot-negotiate");
            return new EtgMultiplayerPlugin{pickupWireMap=map,installed=items};
        }
        static bool Same(byte[] a,byte[] b){if(a==null||b==null||a.Length!=b.Length)return false;for(int i=0;i<a.Length;i++)if(a[i]!=b[i])return false;return true;}
        static int Main()
        {
            var host=End(830,837);var client=End(940,927); Guid owner=new Guid("10000000-0000-0000-0000-000000000019");
            var state=new PickupState{pickupId=830,kind=1,ammo=21,clip=3};state.mergedGunIds.Add(837);state.extra.Add(837);state.extra.Add("extra-not-an-id");
            byte[] disk=EncodePickupState(state);Check(BitConverter.ToUInt16(disk,0)==830 && BitConverter.ToUInt16(disk,29)==837,"local-format-unchanged");
            foreach(byte op in new byte[]{MsgPickupSpawn,MsgPickupDrop,MsgPickupRemove,MsgSellPickup})
            {
                Instance=host;byte[] packet=host.BuildForGroundTest(op,state,owner);
                Check(packet!=null && packet[4]==op && packet[22]==1 && BitConverter.ToInt32(packet,8)==17,"header-"+op);
                if(packet==null)continue;
                Check(BitConverter.ToUInt16(packet,40)==825 && BitConverter.ToUInt16(packet,69)==824,"wire-not-local-"+op);
                byte[] copy=(byte[])packet.Clone();Instance=client;int id;Vector2 pos;var got=client.ReadForGroundTest(packet,out id,out pos);
                Check(got!=null && got.pickupId==940 && got.mergedGunIds.Count==1 && got.mergedGunIds[0]==927,"peer-local-"+op);
                Check(got!=null && got.ammo==21 && got.clip==3 && (int)got.extra[0]==837 && (string)got.extra[1]=="extra-not-an-id" && id==17 && pos.x==2 && pos.y==3,"opaque-state-"+op);
                Check(got!=null && got.flags==state.flags && (packet[43]&128)!=0,"wire-marker-not-local-state-"+op);
                byte[] untagged=(byte[])packet.Clone();untagged[43]&=127;
                Check(client.ReadForGroundTest(untagged,out id,out pos)==null,"old-unmarked-raw-external-refused-"+op);
                Check(Same(packet,copy) && state.pickupId==830 && state.mergedGunIds[0]==837,"borrowed-and-sender-unmodified-"+op);
                byte[] invalid=(byte[])packet.Clone(); invalid[40]=255;invalid[41]=255;
                Check(client.ReadForGroundTest(invalid,out id,out pos)==null,"unknown-primary-"+op);
                invalid=(byte[])packet.Clone();invalid[69]=255;invalid[70]=255;
                Check(client.ReadForGroundTest(invalid,out id,out pos)==null,"unknown-merge-"+op);
                invalid=(byte[])packet.Clone();invalid[69]=73;invalid[70]=0;
                Check(client.ReadForGroundTest(invalid,out id,out pos)==null,"valid-pickup-not-a-gun-"+op);
            }
            var stock=new PickupState{pickupId=0,kind=1};Instance=host;var stockMessage=host.BuildForGroundTest(MsgPickupSpawn,stock,owner);int num;Vector2 xy;
            Instance=client;var stockRead=client.ReadForGroundTest(stockMessage,out num,out xy);Check(stockRead!=null && stockRead.pickupId==0,"zero-stock-id");
            var stockPayload=new byte[stockMessage.Length-PickupHeaderSize]; Array.Copy(stockMessage,PickupHeaderSize,stockPayload,0,stockPayload.Length);
            Check(Same(stockPayload,EncodePickupState(stock)),"stock-only-payload-byte-compatible");
            var spurious=(byte[])stockMessage.Clone();spurious[43]|=128;
            Check(client.ReadForGroundTest(spurious,out num,out xy)==null,"stock-only-marker-refused");
            stock.mergedGunIds.Add(837);Instance=host;var mixed=host.BuildForGroundTest(MsgPickupSpawn,stock,owner);Instance=client;
            var mixedRead=mixed==null?null:client.ReadForGroundTest(mixed,out num,out xy);
            Check(mixedRead!=null && mixedRead.pickupId==0 && mixedRead.mergedGunIds[0]==927 && (mixed[43]&128)!=0,"external-merge-alone-requires-marker");
            var drop=new PickupState{pickupId=940,kind=1,ammo=11};drop.mergedGunIds.Add(927);
            Instance=client; var uplink=client.BuildForGroundTest(MsgPickupDrop,drop,owner); Instance=host;
            var received=uplink==null ? null : host.ReadForGroundTest(uplink,out num,out xy);
            Check(received!=null && received.pickupId==830 && received.mergedGunIds[0]==837 && received.ammo==11,"client-drop-host-resolves-own-ids");
            var wideHost=End(70003,70004); var widePeer=End(73120,73000);
            var wide=new PickupState {pickupId=70003,kind=1,ammo=5};
            for (int k=0;k<16;k++) wide.mergedGunIds.Add((k&1)==0?70004:0);
            byte[] large=null;
            try { Instance=wideHost; large=wideHost.BuildForGroundTest(MsgPickupDrop,wide,owner); }
            catch(System.IO.InvalidDataException) { /* Legacy codec validates the local ID as ushort. */ }
            bool wideOk=false;
            if(large!=null){ Instance=widePeer;var result=widePeer.ReadForGroundTest(large,out num,out xy);wideOk=result!=null && result.pickupId==73120 && result.mergedGunIds.Count==16;
                for(int k=0;wideOk && k<16;k++)wideOk=result.mergedGunIds[k]==((k&1)==0?73000:0); }
            Check(wideOk,"wide-local-ids-and-all-16-merge-slots");
            Instance=wideHost;
            var gun=new Gun {PickupObjectId=70003,ammo=5,DuctTapeMergedGunIDs=new List<int>(wide.mergedGunIds)};
            PickupState captured=null;
            try {captured=CapturePickupStateCore(gun);} catch(System.IO.InvalidDataException) { }
            Check(captured!=null && captured.pickupId==70003 && captured.mergedGunIds.Count==16 && captured.mergedGunIds[0]==70004,"native-capture-preserves-wide-merge-ids");
            Instance=host;
            byte[] saved = host.BuildForGroundTest(MsgPickupDrop,state,owner);
            var changed=End(830,837,true); Instance=changed;
            Check(saved!=null && changed.ReadForGroundTest(saved,out num,out xy)==null,"saved-external-packet-refuses-changed-directory");
            Instance=host;
            if (saved!=null) {
                int n=BitConverter.ToUInt16(saved,20); Check(n==disk.Length+8 && saved.Length==40+n,"external-stamp-inside-state-length");
                var broken=(byte[])saved.Clone();broken[40+n-1]^=1;
                Check(host.ReadForGroundTest(broken,out num,out xy)==null,"damaged-directory-stamp");
            }
            foreach(int n in new int[]{17,32}) {
                var many=new Gun{PickupObjectId=830,DuctTapeMergedGunIDs=new List<int>()};
                for(int j=0;j<n;j++)many.DuctTapeMergedGunIDs.Add(837);
                bool groundRejected=false, recoveryOK=false;
                try {groundRejected=CapturePickupState(many)==null;} catch(System.IO.InvalidDataException){groundRejected=true;}
                try {
                    var items=new List<RecoveryEquipment>{CaptureRecoveryEquipment(many)};
                    using(var buf=new System.IO.MemoryStream()) {
                        var writer=new System.IO.BinaryWriter(buf);WriteRecoveryEquipment(writer,items,1);writer.Flush();buf.Position=0;
                        var restored=new List<RecoveryEquipment>();ReadRecoveryEquipment(new System.IO.BinaryReader(buf),restored,1,1);
                        recoveryOK=restored.Count==1 && restored[0].mergedGuns.Count==n && restored[0].state.mergedGunIds.Count==16 && restored[0].mergedGuns[n-1]==837;
                    }
                } catch(System.IO.InvalidDataException) { }
                Check(groundRejected && recoveryOK,"ground-limit-does-not-break-disk-"+n);
            }
            var unknown = new PickupState{pickupId=5031,kind=1};
            Check(host.BuildForGroundTest(MsgPickupSpawn,unknown,owner)==null,"no-send-unregistered-primary");
            unknown.pickupId=830;unknown.mergedGunIds.Add(837);unknown.mergedGunIds.Add(5031);
            Check(host.BuildForGroundTest(MsgPickupDrop,unknown,owner)==null && unknown.mergedGunIds[0]==837,"no-send-partially-mapped-merges");
            unknown.mergedGunIds.Clear();unknown.mergedGunIds.Add(73);
            Check(host.BuildForGroundTest(MsgPickupSpawn,unknown,owner)==null,"no-send-non-gun-merge");
            Check(Same(EncodePickupState(state),disk),"no-persistence-mutation");
            Console.WriteLine("checks="+checks+" failures="+failures);return failures==0?0:1;
        }
    }
}
