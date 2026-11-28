using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

// The two MetronomeItem methods are compiled from the installed decompilation, not reimplemented here.
public partial class Gun { public static implicit operator bool(Gun gun) { return gun != null; } }
public class MetroOwner {
    public class Inventory { public List<Gun> AllGuns = new List<Gun>(); }
    public Inventory inventory = new Inventory();
    public static implicit operator bool(MetroOwner player) { return player != null; }
}
public partial class MetronomeItem {
    public Gun m_cachedGunReference; public int m_sequentialKills; public MetroOwner m_player;
}
public class InheritedMetro : MetronomeItem { }
public class OwnWriterMetro : MetronomeItem {
    public override void MidGameSerialize(List<object> data) { data.Add(824); data.Add(824); }
}
public class OwnReaderMetro : MetronomeItem {
    public override void MidGameDeserialize(List<object> data) { m_sequentialKills = (int)data[0]; }
}
namespace EtgMultiplayer {
public partial class EtgMultiplayerPlugin {
    // The sender's bare 824 is ALSO a valid wire number (the *other* gun). Both guns are held.
    private static void MetroInstall(bool peer, bool stock) {
        Install(false,"stock");
        if(stock)return;
        var db=PickupObjectDatabase.Objects;var keys=new CompatPickupCatalog();
        int a=peer?825:824, b=peer?824:825;
        db[a]=new Gun{PickupObjectId=a,Key="B"}; keys.Register("metro:b",a);
        db[b]=new Gun{PickupObjectId=b,Key="A"}; keys.Register("metro:a",b);
        // B's wire ID is 826: neither its sender slot 824 nor its receiver slot 825.
        db[829]=new Gun{PickupObjectId=829,Key="AB"};keys.Register("metro:ab",829);
        db[826]=new InheritedMetro{PickupObjectId=826};keys.Register("metro:x",826);
        db[827]=new OwnWriterMetro{PickupObjectId=827};keys.Register("metro:y",827);
        db[828]=new OwnReaderMetro{PickupObjectId=828};keys.Register("metro:z",828);
        Instance.pickupWireMap=CompatPickupWireMap.Build(db,keys);
    }
    private static readonly string[] MetroCases={"sub","sub-stock","sub-empty","exact","stock","own-writer","own-reader"};
    private static void MetroWrite(string prefix) {
        foreach(string scenario in MetroCases) {
            MetroInstall(false,scenario=="stock");
            int id=scenario.StartsWith("sub")?826:scenario=="own-writer"?827:scenario=="own-reader"?828:119;
            var metro=(MetronomeItem)PickupObjectDatabase.GetById(id);
            metro.m_cachedGunReference=scenario=="sub-empty"?null:(Gun)PickupObjectDatabase.GetById(scenario.EndsWith("stock")?1:824);
            metro.m_sequentialKills=824;
            var equipment=Item(2,id);equipment.state.flags=1;metro.MidGameSerialize(equipment.state.extra);
            var player=Player("stock",1);player.inventory.guns.Add(Item(1,1));if(scenario!="stock"){
                player.inventory.guns.Add(Item(1,824));player.inventory.guns.Add(Item(1,825));
            }
            foreach(string path in new[]{"inventory","resend"}) {
                var j=Journal(player,false);
                if(path=="inventory")j.inventory.passives.Add(equipment);
                else {
                    byte[] inner=BuildPickupMessage(MsgPickupDrop,830,equipment.state,new Vector2(2,3),Client,1);inner[5]=1;
                    j.drops.Add(new RecoveryDrop{operation=830,packet=EnvelopeCodec.Write(inner,WireProtocol.ScopeOf(MsgPickupDrop),0,j.epoch,Branch,1)});
                }
                File.WriteAllBytes(prefix+scenario+path,PackRecoveryFile(2,EncodeClientJournal(j)));
                if(path=="inventory")j.inventory.passives.Remove(equipment);
            }
        }
    }
    private static int MetroRun(string action) {
        if(action=="write-metro"){MetroWrite("pr09-");return 0;}
        MetroWrite("new-");
        foreach(string scenario in MetroCases)foreach(string path in new[]{"inventory","resend"}) {
            MetroInstall(true,scenario=="stock");
            foreach(string prefix in new[]{"pr09-","new-"}) {
                string label=prefix+scenario+"/"+path;
                var loaded=Load("journal",File.ReadAllBytes(prefix+scenario+path));
                if(prefix=="pr09-" && scenario=="sub"){Check(loaded==null,label+" ambiguous raw 824 (also wire A) rejected");continue;}
                Check(loaded!=null,label+" admitted");if(loaded==null)continue;
                RecoveryEquipment item;
                if(path=="inventory")item=loaded.inv.passives.Single();
                else {int op; Vector2 pos;item=new RecoveryEquipment{state=ReadPickupMessage(Inner(loaded.journal.drops.Single().packet),out op,out pos)};}
                if(scenario.StartsWith("own-")){Check(item.state.extra.SequenceEqual(new object[]{824,824}),label+" overridden layout left opaque");continue;}
                var owner=new MetroOwner();
                foreach(var gun in loaded.inv.guns){int id=gun.state.pickupId;owner.inventory.AllGuns.Add(new Gun{PickupObjectId=id,Key=PickupObjectDatabase.GetById(id).Key});}
                var metro=(MetronomeItem)Activator.CreateInstance(PickupObjectDatabase.GetById(item.state.pickupId).GetType());
                metro.m_player=owner;
                if(path=="inventory")Instance.DeserializeRecoveryItem(metro,item);
                else metro.MidGameDeserialize(item.state.extra); // Ground pickup after the native owner is assigned.
                Gun expected=scenario=="sub-empty"?null:scenario.EndsWith("stock")?owner.inventory.AllGuns.Single(g=>g.PickupObjectId==1):owner.inventory.AllGuns.Single(g=>g.Key=="B");
                Console.WriteLine("HELD "+label+" actual="+(metro.m_cachedGunReference==null?"none":metro.m_cachedGunReference.Key??"stock")+" kills="+metro.m_sequentialKills);
                Check(object.ReferenceEquals(metro.m_cachedGunReference,expected) && metro.m_sequentialKills==(expected==null?0:824),label+" cached held gun object and streak");
            }
        }
        Console.WriteLine("METRO-SUBCLASS checks="+checks+" failures="+failures);return failures==0?0:1;
    }
}
}
