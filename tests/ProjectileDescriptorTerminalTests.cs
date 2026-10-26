using System;
using System.Collections.Generic;
using EtgMultiplayer;

public static class ProjectileDescriptorTerminalTests
{
    private static int checks;
    private static void Require(bool value, string name)
    {
        checks++;
        if (!value) throw new InvalidOperationException("FAIL " + name);
    }

    public static int Main()
    {
        ProjectileResourceKey a = new ProjectileResourceKey("beholster-a", 32, 3, 0, 0);
        ProjectileResourceKey same = new ProjectileResourceKey("beholster-a", 32, 3, 0, 0);
        ProjectileResourceKey other = new ProjectileResourceKey("beholster-b", 32, 3, 0, 0);
        Require(a.Equals(same) && a.GetHashCode() == same.GetHashCode(), "same override resource identity");
        Require(!a.Equals(other), "same gun id on another owner cannot share override resource");
        Require(new ProjectileResourceKey("a", 32, 1, 0, 0).Equals(
            new ProjectileResourceKey("b", 32, 1, 0, 0)), "ordinary gun resource remains owner independent");
        List<ProjectileDescriptorWire2> entries = new List<ProjectileDescriptorWire2>();
        entries.Add(new ProjectileDescriptorWire2 { kind = 3, template = 32, module = 0, variant = 0,
            guid = "4b992de5b4274168a8878ef9bf7ea36b" });
        uint fingerprint = ProjectileDescriptorCatalog.Fingerprint(entries);
        byte[] packet = ProjectileDescriptorCatalog.BuildCatalogChunk(0x4554474du, 140, 2, 0, 1,
            1, fingerprint, entries, 0, 1);
        ushort floor; int part, parts, count; uint decodedFingerprint;
        List<ProjectileDescriptorWire2> decoded;
        ProjectileDescriptorCatalog.CatalogError error;
        Require(ProjectileDescriptorCatalog.ValidateCatalogChunk(packet, 140, out floor, out part,
            out parts, out count, out decodedFingerprint, out decoded, out error)
            && decoded.Count == 1 && decoded[0].kind == 3 && decoded[0].guid == entries[0].guid,
            "kind 3 descriptor round trip");
        packet[16] = 4;
        Require(!ProjectileDescriptorCatalog.ValidateCatalogChunk(packet, 140, out floor, out part,
            out parts, out count, out decodedFingerprint, out decoded, out error)
            && error == ProjectileDescriptorCatalog.CatalogError.EntryRange, "kind 4 rejected");
        Console.WriteLine("PROJECTILE_DESCRIPTOR_TERMINAL PASS checks=" + checks);
        return 0;
    }
}
