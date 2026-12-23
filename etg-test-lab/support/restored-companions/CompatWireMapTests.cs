using System;
using System.Collections.Generic;
using System.IO;
using System.Globalization;
using EtgMultiplayer;

public class PickupObject { public int PickupObjectId; }
public class Gun : PickupObject { }
public class PlayerItem : PickupObject { }
public class PassiveItem : PickupObject { }
public class CurrencyPickup : PickupObject { public bool IsMetaCurrency; }
public class HealthPickup : PickupObject { }
public class AmmoPickup : PickupObject { }
public class KeyBulletPickup : PickupObject { }
public class SilencerItem : PickupObject { }
public class NPCCellKeyItem : PickupObject { }
internal static class CompatWireMapTests
{
    static int checks, failures;
    static bool Matches(byte[] offer, ulong catalog, ulong layout) {
#if PR09_MATCHES
        return CompatCatalogHello.Matches(offer,0,true,catalog,layout);
#else
        return CompatCatalogHello.Matches(offer,0,catalog,layout);
#endif
    }
    static void Check(bool ok, string label) { ++checks; if (!ok) { ++failures; Console.WriteLine("FAIL " + label); } }
    static List<PickupObject> Slots(int count) { var list = new List<PickupObject>(count); for(int i=0;i<count;i++) list.Add(null); return list; }
    static void Put(List<PickupObject> slots,int i) { slots[i] = new PickupObject { PickupObjectId=i }; }
    static int Main(string[] args)
    {
        // Independent stock-slot oracle from the checked-in native asset survey.
        string expected = File.ReadAllText(args[0]).Trim();
        var table = Slots(expected.Length); for(int i=0;i<table.Count;i++) Put(table,i);
        var full = CompatPickupWireMap.Build(table, new CompatPickupCatalog());
        bool stockOK = true; int count = 0;
        for(int i=0;i<expected.Length;i++) { bool stock=expected[i]=='1'; if(stock) count++; int want=stock?i:-1; stockOK &= full.ToWirePickupId(i)==want && full.FromWirePickupId(i)==want; }
        Check(expected.Length==824 && count==688 && stockOK, "824-stock-slots-with-136-holes");
        var stockTable=Slots(expected.Length); for(int i=0;i<expected.Length;i++) if(expected[i]=='1') Put(stockTable,i);
        var stockMap=CompatPickupWireMap.Build(stockTable,new CompatPickupCatalog());
        stockTable[73]=null;
        var missingStock=CompatPickupWireMap.Build(stockTable,new CompatPickupCatalog());
        Check(!stockMap.HasExternal && missingStock.HasExternal && missingStock.CatalogStamp!=stockMap.CatalogStamp,"missing-non-gun-stock-needs-trailer");
        var a=Slots(832); var b=Slots(832);
        foreach(int i in new int[]{0,11,823,827,828}) { Put(a,i); Put(b,i); }
        var ar=new CompatPickupCatalog(); var br=new CompatPickupCatalog();
        ar.Register("mod:z",11); ar.Register("mod:A",827); br.Register("mod:A",11); br.Register("mod:z",827);
        var host=CompatPickupWireMap.Build(a,ar); var peer=CompatPickupWireMap.Build(b,br);
        var oldHost=Pr09PickupWireMap.Build(a,ar); var oldPeer=Pr09PickupWireMap.Build(b,br);
        Check(oldHost.LayoutStamp!=oldPeer.LayoutStamp && host.CatalogStamp==oldHost.CatalogStamp && peer.CatalogStamp==oldPeer.CatalogStamp,"PR09 layout differed; persisted directory remains readable");
        Check(host.CatalogStamp==peer.CatalogStamp && host.LayoutStamp==peer.LayoutStamp,"same stable directory and online kinds despite different local slots");
        // Same complete installation, one named external pickup. Only the equipment semantics differ.
        Put(stockTable,73); stockTable[15]=new Gun {PickupObjectId=15};
        stockTable.Add(new PickupObject {PickupObjectId=824});
        var named=new CompatPickupCatalog(); named.Register("mod:gear",824);
        var current=CompatPickupWireMap.Build(stockTable,named);
        var prior=Pr06PickupWireMap.Build(stockTable,named);
        var offer=new byte[16];
        CompatCatalogHello.Write(offer,0,prior.CatalogStamp,prior.LayoutStamp);
        Check(current.HasExternal && !current.HasUnnamedExternal && prior.CatalogStamp==current.CatalogStamp && !Matches(offer,current.CatalogStamp,current.LayoutStamp),"PR07 refuses PR06 external-equipment semantics");
        CompatCatalogHello.Write(offer,0,current.CatalogStamp,current.LayoutStamp);
        Check(!Matches(offer,prior.CatalogStamp,prior.LayoutStamp),"PR06 refuses PR07 external-equipment semantics");
        var pr07 = Pr07PickupWireMap.Build(stockTable,named);
        Check(pr07.CatalogStamp==current.CatalogStamp && !Matches(offer,pr07.CatalogStamp,pr07.LayoutStamp),"PR07 rejects PR08 external world-item semantics");
        CompatCatalogHello.Write(offer,0,pr07.CatalogStamp,pr07.LayoutStamp);
        Check(!Matches(offer,current.CatalogStamp,current.LayoutStamp),"PR08 rejects PR07 external world-item semantics");
        // The published draft advertised the world bit before it converted chest contents.
        var boxed = new List<PickupObject>(stockTable);
        while (boxed.Count <= 900) boxed.Add(null);
        boxed[824] = new Gun {PickupObjectId=824}; boxed[900] = new Gun {PickupObjectId=900};
        var boxKeys = new CompatPickupCatalog(); boxKeys.Register("mod:a",900); boxKeys.Register("mod:b",824);
        var draft = WorldDraftPickupWireMap.Build(boxed,boxKeys); var ready = CompatPickupWireMap.Build(boxed,boxKeys);
        CompatCatalogHello.Write(offer,0,ready.CatalogStamp,ready.LayoutStamp);
        Check(ready.ToWirePickupId(900)==824 && !Matches(offer,draft.CatalogStamp,draft.LayoutStamp),"raw-ID draft cannot deliver gun B instead of named gun A");
        CompatCatalogHello.Write(offer,0,draft.CatalogStamp,draft.LayoutStamp);
        Check(!Matches(offer,ready.CatalogStamp,ready.LayoutStamp),"final world receiver rejects draft even with identical slots");
        // PR08 consumes legacy 0x0E bodies. Neither peer can admit the other merely because its slots match.
        var pr08 = Pr08PickupWireMap.Build(boxed,boxKeys);
        CompatCatalogHello.Write(offer,0,pr08.CatalogStamp,pr08.LayoutStamp);
        Check(pr08.CatalogStamp==ready.CatalogStamp && !Matches(offer,ready.CatalogStamp,ready.LayoutStamp),"PR09 refuses legacy PR08 checkpoint semantics on the same extended layout");
        CompatCatalogHello.Write(offer,0,ready.CatalogStamp,ready.LayoutStamp);
        Check(!Matches(offer,pr08.CatalogStamp,pr08.LayoutStamp),"PR08 refuses PR09 stamped checkpoint semantics");
        // Bit-6 PR09 saved raw Metronome links: 824 was the local slot for mod:b,
        // but is the wire ID for mod:a. Keep the disk directory; change negotiation.
        var metroDraft = Pr09DraftPickupWireMap.Build(boxed,boxKeys);
        CompatCatalogHello.Write(offer,0,metroDraft.CatalogStamp,metroDraft.LayoutStamp);
        Check(metroDraft.CatalogStamp==ready.CatalogStamp && !Matches(offer,ready.CatalogStamp,ready.LayoutStamp),"current rejects PR09 raw Metronome link on identical installed directory");
        CompatCatalogHello.Write(offer,0,ready.CatalogStamp,ready.LayoutStamp);
        Check(!Matches(offer,metroDraft.CatalogStamp,metroDraft.LayoutStamp),"PR09 raw-link draft rejects new sender before drop delivery");
        stockTable[824]=new PlayerItem {PickupObjectId=824};
        var active=CompatPickupWireMap.Build(stockTable,named);
        stockTable[824]=new PassiveItem {PickupObjectId=824};
        var passive=CompatPickupWireMap.Build(stockTable,named);
        Check(active.CatalogStamp==passive.CatalogStamp && active.CatalogStamp==current.CatalogStamp,"PR05 disk stamp does not encode equipment class");
        CompatCatalogHello.Write(offer,0,active.CatalogStamp,active.LayoutStamp);
        Check(!Matches(offer,passive.CatalogStamp,passive.LayoutStamp),"active client and passive host refuse the same external key");
        CompatCatalogHello.Write(offer,0,passive.CatalogStamp,passive.LayoutStamp);
        Check(!Matches(offer,active.CatalogStamp,active.LayoutStamp),"passive client and active host refuse the same external key");
        Check(!Matches(offer,current.CatalogStamp,current.LayoutStamp),"non-equipment cannot impersonate the external passive");
        stockTable[824]=new PassiveItem {PickupObjectId=824};
        var twin=CompatPickupWireMap.Build(stockTable,named);
        Check(Matches(offer,twin.CatalogStamp,twin.LayoutStamp),"same external passive still negotiates");
        stockTable[824]=new CurrencyPickup {PickupObjectId=824};
        var coin=CompatPickupWireMap.Build(stockTable,named);
        stockTable[824]=new CurrencyPickup {PickupObjectId=824, IsMetaCurrency=true};
        var credit=CompatPickupWireMap.Build(stockTable,named);
        CompatCatalogHello.Write(offer,0,coin.CatalogStamp,coin.LayoutStamp);
        Check(!Matches(offer,current.CatalogStamp,current.LayoutStamp),"world coin vs non-currency refused before seating");
        Check(!Matches(offer,credit.CatalogStamp,credit.LayoutStamp),"team and personal currency cannot share authority");
        Check(Matches(offer,coin.CatalogStamp,coin.LayoutStamp) && coin.CatalogStamp==credit.CatalogStamp && coin.CatalogStamp==current.CatalogStamp,"same coin negotiates; PR05 disk directory unaffected");
        Check(host.HasExternal && host.HasUnnamedExternal,"unknown-external-not-stock");
        var alternate=new CompatPickupCatalog(); alternate.Register("mod:A",827); alternate.Register("mod:Z",11);
        Check(CompatPickupWireMap.Build(a,alternate).CatalogStamp!=host.CatalogStamp,"same-ids-different-keys");
        a[827]=new Gun {PickupObjectId=827};
        Check(CompatPickupWireMap.Build(a,ar).CatalogStamp!=host.CatalogStamp,"gun-vs-item");
        Check(host.ToWirePickupId(0)==0 && peer.FromWirePickupId(823)==823,"installed-stock-unchanged");
        Check(host.ToWirePickupId(827)==824 && host.ToWirePickupId(11)==825,"ordinal-not-slot-order");
        Check(peer.FromWirePickupId(host.ToWirePickupId(11))==827 && host.FromWirePickupId(peer.ToWirePickupId(11))==827,"both-directions-swapped");
        Check(host.ToWirePickupId(828)==-1 && host.FromWirePickupId(828)==-1 && host.FromWirePickupId(11)==-1,"unknown-external-and-hole-refused");
        Check(host.FromWirePickupId(1)==-1 && host.ToWirePickupId(1)==-1,"absent-stock-refused");
        foreach(int bad in new int[]{-1,int.MinValue,65535,65536,int.MaxValue}) Check(peer.FromWirePickupId(bad)==-1,"wire-out-of-range");
        b[823].PickupObjectId=12; Check(CompatPickupWireMap.Build(b,br).FromWirePickupId(823)==-1,"forged-local-slot");
        // Exercise the exact capacity, then one excess key. No partial table or ID wrap.
        var huge=Slots(65536); var r=new CompatPickupCatalog();
        for(int i=824;i<65535;i++) { Put(huge,i); r.Register("m:"+i.ToString("D5",CultureInfo.InvariantCulture),i); }
        var limit=CompatPickupWireMap.Build(huge,r);
        Check(limit!=null && limit.FromWirePickupId(65534)==65534 && limit.ToWirePickupId(65534)==65534,"final-representable-id");
        Put(huge,65535); r.Register("m:last",65535);
        Check(CompatPickupWireMap.Build(huge,r)==null,"excess-capacity-no-partial-map");
        Console.WriteLine("checks="+checks+" failures="+failures); return failures==0 ? 0 : 1;
    }
}
