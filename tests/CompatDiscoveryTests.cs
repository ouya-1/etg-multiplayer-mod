using System;
using System.Collections.Generic;
using System.Text;
using EtgMultiplayer;

// Only Unity's component lookup and the installed list are substitutes.
public class EncounterTrackable { public string EncounterGuid; }
public class PickupObject
{
    public int PickupObjectId;
    public EncounterTrackable encounterTrackable, component;
    public T GetComponent<T>() where T : class { return component as T; }
}
internal static class CompatDiscoveryTests
{
    static int checks, failures;
    static void Check(bool ok, string name) { checks++; if (!ok) { failures++; Console.WriteLine("FAIL " + name); } }
    static PickupObject Item(int id, string guid) { return new PickupObject { PickupObjectId = id, encounterTrackable = new EncounterTrackable { EncounterGuid = guid } }; }
    static bool Resolves(CompatPickupCatalog c, string key, int id) { int got; byte[] bytes = Encoding.ASCII.GetBytes(key); return c.TryResolveField(bytes, 0, bytes.Length, out got) && got == id; }
    static int Main()
    {
        const string a = "MOD:炮 / Gun", b = "MOD:炮 / gun";
        string ak, bk, pKey;
        var host = CompatPickupDiscovery.Build(new List<PickupObject> { Item(0,a), Item(1,b) }, new CompatPickupCatalog());
        var peer = CompatPickupDiscovery.Build(new List<PickupObject> { Item(0,b), Item(1,a) }, new CompatPickupCatalog());
        Check(host.TryGetKey(0,out ak), "discover-first"); Check(host.TryGetKey(1,out bk), "discover-second");
        if (ak == null || bk == null) return 1;
        Check(ak != bk && Resolves(host, ak, 0) && Resolves(host, bk, 1), "host-keeps-both");
        Check(peer.TryGetKey(1,out pKey) && ak == pKey && Resolves(peer,ak,1) && Resolves(peer,bk,0), "swapped-slots-both-keys");
        Check(!CompatApi.TryGetPickupKey(0,out pKey), "no-early-snapshot");
        Check(!CompatApi.RegisterPickup(ak, 0), "reserved-namespace");
        Check(CompatApi.RegisterPickup("demo:manual", 4) && CompatApi.RegisterPickup("demo:absent", 99), "explicit-registration");
        var fallback = new PickupObject { PickupObjectId = 5, component = new EncounterTrackable { EncounterGuid = "fallback" } };
        var db = new List<PickupObject> { Item(0,"ambig"), null, Item(2,"ambig"), Item(300,"invalid-slot"), Item(4,"overridden"), fallback, Item(6,""), Item(7,new string('x', 91)), Item(8,new string('x',90)), Item(9,"\ud800"), Item(10,"�") };
        var c = CompatPickupDiscovery.Build(db, CompatApi.Pickups);
        Check(!c.TryGetKey(0,out pKey) && !c.TryGetKey(2,out pKey), "duplicate-neither-bound");
        var regA = new CompatPickupCatalog(); var regB = new CompatPickupCatalog();
        regA.Register("one:manual", 0); regB.Register("two:manual", 2);
        var mixedA = CompatPickupDiscovery.Build(db, regA); var mixedB = CompatPickupDiscovery.Build(db, regB);
        Check(Resolves(mixedA,"one:manual",0) && !mixedA.TryGetKey(2,out pKey)
            && Resolves(mixedB,"two:manual",2) && !mixedB.TryGetKey(0,out pKey), "explicit-does-not-hide-duplicate-guid");
        Check(!c.TryGetKey(1,out pKey) && !c.TryGetKey(300,out pKey) && !c.TryGetKey(3,out pKey), "hole-and-wrong-slot");
        Check(Resolves(c,"demo:manual",4) && !c.TryGetKey(99,out pKey), "explicit-installed-only");
        Check(c.TryGetKey(5,out pKey) && Resolves(c,pKey,5), "component-fallback");
        Check(!c.TryGetKey(6,out pKey) && !c.TryGetKey(7,out pKey) && c.TryGetKey(8,out pKey) && pKey.Length == 128, "guid-bounds");
        Check(!c.TryGetKey(9,out pKey) && c.TryGetKey(10,out pKey), "no-utf8-replacement-alias");
        int id; Check(!c.TryResolveField(new byte[]{255,255,255},0,3,out id) && id == -1, "bad-wire-field");
        CompatApi.InstalledPickups = c;
        Check(CompatApi.TryGetPickupKey(4,out pKey) && pKey == "demo:manual", "published-snapshot");
        Check(CompatApi.RegisterPickup("demo:manual",4) && !CompatApi.RegisterPickup("new:late",11), "frozen-snapshot");
        Console.WriteLine("checks=" + checks + " failures=" + failures); return failures == 0 ? 0 : 1;
    }
}
