using System;
using System.Collections.Generic;
using System.Linq;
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
    // Native MidGameSerialize emits either no link or [cached gun ID, sequential kills].
    public class MetronomeItem : PassiveItem
    {
        public int? linkedGun;
        public int kills;
        public override void MidGameSerialize(List<object> data)
        {
            if (linkedGun.HasValue) { data.Add(linkedGun.Value); data.Add(kills); }
        }
    }
    public class CustomMetronome : MetronomeItem
    {
        public override void MidGameDeserialize(List<object> data) { }
    }
    public class OpaquePassive : PassiveItem
    {
        public override void MidGameSerialize(List<object> data) { data.Add(830); data.Add(830); }
    }
    public static class ArkController { public static bool IsResettingPlayers; }
    public partial class EtgMultiplayerPlugin
    {
        // Out-of-scope drop gates and persistence. Count calls so a refusal after
        // persistence cannot pass for a pre-drop refusal.
        bool sessionStarted=true, droppingGunSoulIntoPile, localDowned, settlementPending, settlementFinalized,
            CheckpointLocalBlocked, ClientRecoveryBlocked, shareKeyConsumed;
        int npcShopPurchasing, persisted;
        static bool ReadShareKey(bool held){return false;}
        PickupObject PrivatePickupToShare(){return null;}
        bool PersistClientRecovery(){persisted++;return true;}
        void LogBoth(string ignored){}
        const uint Magic=0x4D475445; const byte ProtocolRevision=255;
        const byte MsgPickupDrop=0x50, MsgPickupSpawn=0x51, MsgPickupRemove=0x53, MsgSellPickup=0x5D;
        const int NpcJailKeyId=392, PickupHeaderSize=40, PickupStateMinimum=31, MaxPickupStateBytes=900;
        private List<PickupObject> installed;
        private static EtgMultiplayerPlugin current;
        private static EtgMultiplayerPlugin Instance { get { return current; } set { current=value; PickupObjectDatabase.items=value.installed; } }
        CompatPickupWireMap pickupWireMap;
        Pr05PickupWireMap pr05Map;
        bool IsClient; int myFloor=1,hostFloorCounter=1;
        static bool IsFinite(float x){return !float.IsNaN(x) && !float.IsInfinity(x);}
        static int checks, failures;
        static void Check(bool value,string name){checks++; if(!value){failures++;Console.WriteLine("FAIL "+name);}}
        static EtgMultiplayerPlugin End(int primary,int merge,bool addEarlierKey=false,int hole=-1,bool missingLinkedKey=false)
        {
            var items=new List<PickupObject>(); for(int i=0;i<=Math.Max(primary,merge);i++) items.Add(null);
            items[0]=new Gun{PickupObjectId=0}; items[73]=new PickupObject{PickupObjectId=73}; items[primary]=new Gun {PickupObjectId=primary}; items[merge]=new Gun{PickupObjectId=merge};
            items[1]=new Gun{PickupObjectId=1}; items[74]=new OpaquePassive{PickupObjectId=74};
            items[119]=new MetronomeItem{PickupObjectId=119};
            items[829]=new Gun{PickupObjectId=829}; // installed but never registered
            var keys=new CompatPickupCatalog(); keys.Register(missingLinkedKey?"example:replacement":"example:b",primary);keys.Register("example:a",merge);
            if(addEarlierKey){items[11]=new Gun{PickupObjectId=11};keys.Register("example:0",11);}
            if(hole>=0){
                items[11]=new Gun{PickupObjectId=11};items[900]=new Gun{PickupObjectId=900};
                keys.Register("example:hole",hole);keys.Register("example:other-hole",hole==11?900:11);
                // A legitimate PR05 directory mark on an external template of the exact native class.
                int template=hole==11?836:938;items[template]=new MetronomeItem{PickupObjectId=template};
                keys.Register("example:z-metronome",template);
                items[824]=new Gun{PickupObjectId=824};keys.Register("example:r",824);
                items[76]=new CustomMetronome{PickupObjectId=76,linkedGun=830,kills=830};
            }
            var map=CompatPickupWireMap.Build(items,keys);
            var old=PreGroundWireMap.Build(items,keys);
            byte[] oldOffer=new byte[80]; CompatCatalogHello.Write(oldOffer,64,old.CatalogStamp,old.LayoutStamp);
            Check(!CompatCatalogHello.Matches(oldOffer,64,map.CatalogStamp,map.LayoutStamp),"pre-ground-and-mapped-layouts-do-not-negotiate");
            var beforeStamp=PreStampWireMap.Build(items,keys);
            CompatCatalogHello.Write(oldOffer,64,beforeStamp.CatalogStamp,beforeStamp.LayoutStamp);
            Check(!CompatCatalogHello.Matches(oldOffer,64,map.CatalogStamp,map.LayoutStamp),"pre-trailer-candidate-cannot-negotiate");
            return new EtgMultiplayerPlugin{pickupWireMap=map,pr05Map=Pr05PickupWireMap.Build(items,keys),installed=items};
        }
        static bool Same(byte[] a,byte[] b){if(a==null||b==null||a.Length!=b.Length)return false;for(int i=0;i<a.Length;i++)if(a[i]!=b[i])return false;return true;}
        static void DroppedMetronome(Guid owner)
        {
            var sender=End(830,940,false,11); var receiver=End(940,830,false,900);
            var metro=(MetronomeItem)sender.installed[119]; metro.SetPickedThisRun(true);
            metro.kills=830; // also a valid local ID; must never be mapped
            int operation; Vector2 xy;
            foreach(int local in new[]{830,11})
            {
                int expected=local==830?940:900;
                Instance=sender; metro.linkedGun=local;
                var captured=CapturePickupState(metro);
                Check(captured!=null && captured.extra.SequenceEqual(new object[]{local,830}),"metro-capture-local-"+local);
                int calls=sender.persisted;
                Check(EquipmentDropAllowedPrefix(metro) && sender.persisted==calls+1,"metro-valid-passes-pre-drop-"+local);
                if(captured==null)continue;
                var old=Pr05.Drop(captured,owner);
                var packet=BuildPickupMessage(MsgPickupDrop,17,captured,new Vector2(2,3),owner,1);
                Check(packet!=null,"metro-linked-drop-produced-"+local); if(packet==null)continue;
                var saved=(byte[])packet.Clone(); int wire=sender.pickupWireMap.ToWirePickupId(local,true);
                Check((packet[43]&0xc0)==0xc0 && packet.Length==old.Length+8 &&
                    BitConverter.ToUInt64(packet,packet.Length-8)==sender.pickupWireMap.CatalogStamp &&
                    BitConverter.ToInt32(packet,72)==wire,"metro-link-alone-stamps-external-packet-"+local);
                Instance=receiver;
                Check(receiver.installed[local] is Gun && receiver.pickupWireMap.ToWirePickupId(local,true)!=wire &&
                    receiver.pickupWireMap.FromWirePickupId(wire,true)==expected,"metro-old-slot-is-valid-different-gun-"+local);
                var read=ReadPickupMessage(packet,out operation,out xy);
                Console.WriteLine("METRO sender="+local+" peer="+(read==null?"refused":string.Join(",",read.extra))+" expected="+expected+",830");
                Check(read!=null && read.pickupId==119 && read.kind==2 && read.flags==1 &&
                    read.extra.SequenceEqual(new object[]{expected,830}),"metro-link-resolves-key-not-other-valid-gun-"+local);
                Check(operation==17 && xy.x==2 && xy.y==3 && packet[4]==MsgPickupDrop && packet[22]==1 &&
                    new Guid(packet.Skip(24).Take(16).ToArray())==owner && Same(packet,saved) &&
                    captured.extra.SequenceEqual(new object[]{local,830}),"metro-operation-owner-and-original-packet-"+local);
                Check(ReadPickupMessage(old,out operation,out xy)==null,"metro-refuse-real-PR05-unmarked-raw-link-"+local);

                // Synthesize the previous directory-only mark on a complete, valid PR05 payload:
                // both the suggested wire ID and stamp are valid; only provenance is missing.
                var oldMarked=new byte[old.Length+8]; Array.Copy(old,oldMarked,old.Length);
                oldMarked[43]|=0x80; BitConverter.GetBytes((ushort)(oldMarked.Length-PickupHeaderSize)).CopyTo(oldMarked,20);
                BitConverter.GetBytes(sender.pickupWireMap.CatalogStamp).CopyTo(oldMarked,old.Length);
                BitConverter.GetBytes(wire).CopyTo(oldMarked,72);
                Check(ReadPickupMessage(oldMarked,out operation,out xy)==null,"metro-old-directory-mark-is-not-a-typed-link-"+local);
                if(local==830){
                    var noKey=End(940,830,false,900,true); Instance=noKey;
                    Check(ReadPickupMessage(saved,out operation,out xy)==null,"metro-link-only-refuses-different-key-set");
                    Instance=receiver;
                    // Use a registered external passive: the external bits and directory still match.
                    foreach(int bad in new[]{65000,receiver.pickupWireMap.ToWirePickupId(938)}){
                        var wrong=(byte[])saved.Clone();BitConverter.GetBytes(bad).CopyTo(wrong,72);
                        Check(ReadPickupMessage(wrong,out operation,out xy)==null,"metro-refuse-unknown-or-nongun-wire-"+bad);
                    }
                    var cut=saved.Take(saved.Length-1).ToArray();
                    BitConverter.GetBytes((ushort)(cut.Length-PickupHeaderSize)).CopyTo(cut,20);
                    Check(ReadPickupMessage(cut,out operation,out xy)==null,"metro-refuse-truncated-packet");
                }
            }
            foreach(int? stock in new int?[]{0,1,null}){
                Instance=sender;metro.linkedGun=stock;var captured=CapturePickupState(metro);
                var packet=captured==null?null:BuildPickupMessage(MsgPickupDrop,17,captured,new Vector2(2,3),owner,1);
                var old=captured==null?null:Pr05.Drop(captured,owner); Instance=receiver;
                var read=old==null?null:ReadPickupMessage(old,out operation,out xy);
                Check(packet!=null && Same(packet,old) && (packet[43]&0xc0)==0 && read!=null &&
                    read.extra.SequenceEqual(stock.HasValue?new object[]{stock.Value,830}:new object[0]),"metro-old-stock-and-empty-compatible-"+(stock.HasValue?stock.ToString():"empty"));
            }
            Instance=sender;
            foreach(int bad in new[]{829,74}){ // installed unnamed gun; installed named non-gun
                metro.linkedGun=bad; int calls=sender.persisted;
                Check(CapturePickupState(metro)==null,"metro-capture-refuses-unsendable-"+bad);
                Check(!EquipmentDropAllowedPrefix(metro) && sender.persisted==calls,"metro-stops-before-native-drop-and-persist-"+bad);
                var raw=CapturePickupStateCore(metro);
                Check(BuildPickupMessage(MsgPickupDrop,17,raw,new Vector2(2,3),owner,1)==null,"metro-no-packet-for-unsendable-"+bad);
            }
            Instance=sender;
            var oldTemplate=(MetronomeItem)sender.installed[836];oldTemplate.SetPickedThisRun(true);
            foreach(int link in new[]{824,11,0}){
                oldTemplate.linkedGun=link;oldTemplate.kills=830;Instance=sender;
                var old=Pr05.Drop(CapturePickupStateCore(oldTemplate),owner);Instance=receiver;
                var read=ReadPickupMessage(old,out operation,out xy);
                Check((old[43]&0xc0)==0x80 && (link==0
                    ? read!=null && read.pickupId==938 && read.extra.SequenceEqual(new object[]{0,830})
                    : read==null),"PR05-template-mark-cannot-authorize-raw-external-link-"+link);
            }
            foreach(int id in new[]{74,76}){
                Instance=sender;var opaque=CapturePickupState(sender.installed[id]);
                var plain=BuildPickupMessage(MsgPickupDrop,17,opaque,new Vector2(2,3),owner,1);
                Instance=receiver; var unchanged=plain==null?null:ReadPickupMessage(plain,out operation,out xy);
                Check(unchanged!=null && unchanged.extra.SequenceEqual(new object[]{830,830}) && (plain[43]&0xc0)==0,"other-passive-or-subclass-same-extra-is-opaque-"+id);
            }
            foreach(int mainId in new[]{830,0}){ // existing PR05 mark: external template alone, external merge alone
                Instance=sender;var gun=new PickupState{pickupId=mainId,kind=1,flags=1};if(mainId==0)gun.mergedGunIds.Add(830);
                var old=Pr05.Drop(gun,owner);Instance=receiver;var read=ReadPickupMessage(old,out operation,out xy);
                Check((old[43]&0xc0)==0x80 && read!=null && read.pickupId==(mainId==0?0:940) &&
                    read.mergedGunIds.SequenceEqual(mainId==0?new[]{940}:new int[0]),"PR05-stamped-gun-template-or-merge-remains-readable-"+mainId);
            }
        }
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
            DroppedMetronome(owner);
            Console.WriteLine("checks="+checks+" failures="+failures);return failures==0?0:1;
        }
    }
}
