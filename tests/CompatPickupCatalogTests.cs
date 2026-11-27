using System;
using System.Text;
using EtgMultiplayer;

internal static class CompatPickupCatalogTests
{
    static int checks, failures;
    static void Check(bool pass, string name)
    {
        ++checks;
        if (!pass) { ++failures; Console.WriteLine("FAIL " + name); }
    }
    static void Reject(CompatPickupCatalog catalog, byte[] bytes, int offset, int length, string name)
    {
        int id;
        Check(!catalog.TryResolveField(bytes, offset, length, out id) && id == -1, name);
    }
    static int Main()
    {
        const string key = "test.mod:Blue_Gun-2";
        CompatPickupCatalog host = CompatApi.Pickups, peer = new CompatPickupCatalog();
        Check(CompatApi.RegisterPickup(key, 900) && CompatApi.RegisterPickup(key, 900), "register-idempotent");
        Check(peer.Register("other:gun", 900) && peer.Register(key, 901), "different-local-order");
        Check(!peer.Register(key, 902) && !peer.Register("other:alias", 901), "no-rebinding");
        string sendKey;
        Check(host.TryGetKey(900, out sendKey) && sendKey == key, "sender-local-key");
        if (sendKey == null) return 1;
        byte[] field = Encoding.ASCII.GetBytes("!" + sendKey + "!");
        int id;
        Check(peer.TryResolveField(field, 1, key.Length, out id) && id == 901, "peer-resolves-its-own-id");
        Check(host.TryResolveField(field, 1, key.Length, out id) && id == 900, "host-resolves-its-own-id");
        string after;
        Check(peer.TryGetKey(901, out after) && after == key && !peer.TryGetKey(902, out after), "conflict-no-partial-insert");
        foreach (string bad in new string[] { null, "", "a", "a:", ":b", "a:b:c", "a:b c", "a:b/c", "a:b\0", "x:é", "x:?" })
            Check(!peer.Register(bad, 808), "reject-invalid-registration");
        Check(!peer.Register("a:b", -1), "reject-negative-id");
        string longest = "a:" + new string('z', CompatPickupCatalog.MaxKeyBytes - 2);
        Check(peer.Register(longest, 0) && !peer.Register(longest + "z", 1), "registration-length-bound");
        Check(peer.TryResolveField(Encoding.ASCII.GetBytes(longest), 0, longest.Length, out id) && id == 0, "zero-valid-at-limit");
        Reject(peer, null, 0, 3, "null-field");
        Reject(peer, field, -1, 3, "negative-offset");
        Reject(peer, field, 1, -1, "negative-length");
        Reject(peer, field, 3, key.Length, "truncated");
        Reject(peer, field, int.MaxValue, 3, "offset-overflow");
        Reject(peer, field, 1, int.MaxValue, "length-overflow");
        Reject(peer, field, 0, 2, "too-short");
        Reject(peer, new byte[129], 0, 129, "too-long");
        Reject(peer, Encoding.ASCII.GetBytes("x:unknown"), 0, 9, "unknown-key");
        Reject(peer, Encoding.ASCII.GetBytes("Test.mod:Blue_Gun-2"), 0, key.Length, "ordinal-key");
        field[4] = 255;
        Reject(peer, field, 1, key.Length, "non-ascii-field");
        Check(!peer.TryGetKey(808, out after), "bad-field-never-registers");
        Console.WriteLine("checks=" + checks + " failures=" + failures);
        return failures == 0 ? 0 : 1;
    }
}
