using System;
using System.Collections.Generic;
using EtgMultiplayer;
using UnityEngine;

// Native inventory objects are not instantiated. The packet and state encoders,
// decoders and map are the product sources, with different local tables per end.
namespace UnityEngine { public struct Vector2 { public float x,y; public Vector2(float x,float y){this.x=x;this.y=y;} } }
namespace EtgMultiplayer
{
    public class PickupObject { public int PickupObjectId; }
    public class Gun : PickupObject { }
    public partial class EtgMultiplayerPlugin
    {
        const uint Magic=0x4D475445; const byte ProtocolRevision=255;
        const byte MsgPickupDrop=0x50, MsgPickupSpawn=0x51, MsgPickupRemove=0x53, MsgSellPickup=0x5D;
        const int NpcJailKeyId=392, PickupHeaderSize=40, PickupStateMinimum=31, MaxPickupStateBytes=900;
        static EtgMultiplayerPlugin Instance; CompatPickupWireMap pickupWireMap;
        static bool IsFinite(float x){return !float.IsNaN(x) && !float.IsInfinity(x);}
        static int checks, failures;
        static void Check(bool value,string name){checks++; if(!value){failures++;Console.WriteLine("FAIL "+name);}}
        static EtgMultiplayerPlugin End(int primary,int merge)
        {
            var items=new List<PickupObject>(); for(int i=0;i<=Math.Max(primary,merge);i++) items.Add(null);
            items[0]=new Gun{PickupObjectId=0}; items[primary]=new Gun {PickupObjectId=primary}; items[merge]=new Gun{PickupObjectId=merge};
            var keys=new CompatPickupCatalog(); keys.Register("example:b",primary);keys.Register("example:a",merge);
            return new EtgMultiplayerPlugin{pickupWireMap=CompatPickupWireMap.Build(items,keys)};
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
                Check(Same(packet,copy) && state.pickupId==830 && state.mergedGunIds[0]==837,"borrowed-and-sender-unmodified-"+op);
                byte[] invalid=(byte[])packet.Clone(); invalid[40]=255;invalid[41]=255;
                Check(client.ReadForGroundTest(invalid,out id,out pos)==null,"unknown-primary-"+op);
                invalid=(byte[])packet.Clone();invalid[69]=255;invalid[70]=255;
                Check(client.ReadForGroundTest(invalid,out id,out pos)==null,"unknown-merge-"+op);
            }
            var stock=new PickupState{pickupId=0,kind=1};Instance=host;var stockMessage=host.BuildForGroundTest(MsgPickupSpawn,stock,owner);int num;Vector2 xy;
            Instance=client;var stockRead=client.ReadForGroundTest(stockMessage,out num,out xy);Check(stockRead!=null && stockRead.pickupId==0,"zero-stock-id");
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
            Instance=host;
            var unknown = new PickupState{pickupId=5031,kind=1};
            Check(host.BuildForGroundTest(MsgPickupSpawn,unknown,owner)==null,"no-send-unregistered-primary");
            unknown.pickupId=830;unknown.mergedGunIds.Add(837);unknown.mergedGunIds.Add(5031);
            Check(host.BuildForGroundTest(MsgPickupDrop,unknown,owner)==null && unknown.mergedGunIds[0]==837,"no-send-partially-mapped-merges");
            Check(Same(EncodePickupState(state),disk),"no-persistence-mutation");
            Console.WriteLine("checks="+checks+" failures="+failures);return failures==0?0:1;
        }
    }
}
