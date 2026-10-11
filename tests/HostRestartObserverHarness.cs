using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;

public sealed class HostRestartObserverHarness
{
    public string role;
    private int hostFloorCounter, myFloor;
    private T Field<T>(string name)
    {
        return (T)(object)(name == "hostFloorCounter" ? hostFloorCounter : name == "myFloor" ? myFloor : -1);
    }
    private sealed class Checkpoint
    {
        public Guid id = Guid.NewGuid(), host = Host;
        public uint epoch = 7, layout = 13;
        public bool ended;
        public Floor floor = new Floor();
        public IDictionary players = new Dictionary<int, Player> {
            { 0, new Player { identity = Host, slot = 0 } },
            { 1, new Player { identity = Client, slot = 1 } }
        };
    }
    private sealed class Floor { public int generation = 2; public uint epoch = 7; }
    private sealed class Player { public Guid identity; public byte slot; }
    private static readonly Guid Host = new Guid("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
    private static readonly Guid Client = new Guid("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");
    private static T Member<T>(object owner, string field)
    {
        return (T)owner.GetType().GetField(field, BindingFlags.Instance | BindingFlags.Public).GetValue(owner);
    }

    // The test inserts the exact Roslyn method from the native probe here.
    /* CHECKPOINT_OBSERVER */

    private static void Case(List<string> result, string name, Action<Checkpoint> change, bool expected)
    {
        Checkpoint checkpoint = new Checkpoint();
        if (change != null) change(checkpoint);
        bool passed;
        try { passed = HostRestartCheckpointMatches(checkpoint, 7, 13, Host, Client, 1) == expected; }
        catch { passed = false; }
        result.Add((passed ? "PASS " : "FAIL ") + name);
    }

    public static string[] Run()
    {
        List<string> result = new List<string>();
        Case(result, "real-layout-field-and-int-roster-keys", null, true);
        Case(result, "ended-checkpoint", c => c.ended = true, false);
        Case(result, "empty-checkpoint-id", c => c.id = Guid.Empty, false);
        Case(result, "wrong-checkpoint-host", c => c.host = Client, false);
        Case(result, "stale-checkpoint-epoch", c => c.epoch = 8, false);
        Case(result, "wrong-checkpoint-layout", c => c.layout = 14, false);
        Case(result, "absent-floor", c => c.floor = null, false);
        Case(result, "wrong-floor-generation", c => c.floor.generation = 1, false);
        Case(result, "wrong-floor-epoch", c => c.floor.epoch = 8, false);
        Case(result, "absent-roster", c => c.players = null, false);
        Case(result, "missing-host", c => c.players.Remove(0), false);
        Case(result, "missing-client", c => c.players.Remove(1), false);
        Case(result, "null-host", c => c.players[0] = null, false);
        Case(result, "null-client", c => c.players[1] = null, false);
        Case(result, "wrong-host-player", c => ((Player)c.players[0]).identity = Client, false);
        Case(result, "wrong-client-player", c => ((Player)c.players[1]).identity = Host, false);
        Case(result, "wrong-host-slot", c => ((Player)c.players[0]).slot = 1, false);
        Case(result, "wrong-client-slot", c => ((Player)c.players[1]).slot = 2, false);
        Case(result, "byte-keys-are-not-the-real-roster", c => c.players = new Hashtable {
            { (byte)0, new Player { identity = Host, slot = 0 } },
            { (byte)1, new Player { identity = Client, slot = 1 } }
        }, false);
        result.Add((!HostRestartCheckpointMatches(null, 7, 13, Host, Client, 1) ? "PASS " : "FAIL ") + "no-checkpoint");
        HostRestartObserverHarness owner = new HostRestartObserverHarness { role = "A", hostFloorCounter = 2, myFloor = 0 };
        result.Add((owner.HostRestartFloor() == 2 ? "PASS " : "FAIL ") + "host-floor-uses-host-counter");
        owner.role = "B"; owner.hostFloorCounter = 0; owner.myFloor = 2;
        result.Add((owner.HostRestartFloor() == 2 ? "PASS " : "FAIL ") + "client-floor-uses-client-counter");
        owner.role = "A";
        result.Add((owner.HostRestartFloor() == 0 ? "PASS " : "FAIL ") + "host-cannot-use-client-floor");
        owner.role = "B"; owner.hostFloorCounter = 2; owner.myFloor = 0;
        result.Add((owner.HostRestartFloor() == 0 ? "PASS " : "FAIL ") + "client-cannot-use-host-floor");
        return result.ToArray();
    }
}
