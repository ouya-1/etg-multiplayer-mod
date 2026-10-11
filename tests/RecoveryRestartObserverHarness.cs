using System;
using System.Collections;
using System.Collections.Generic;
using System.Net;
using System.Reflection;
using EtgMultiplayer;

public static partial class RecoveryRestartObserverHarness
{
    private sealed class Peer
    {
        public Guid participantId, processIdentity;
        public int assignedSlot = 1, loadedFloor = 1;
        public bool contentVerified = true, recoveryRequired, hostResumeRequired;
        public float lastRx;
        public PeerHandle handle;
    }

    private static T Member<T>(object target, string name)
    {
        return (T)target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.Public).GetValue(target);
    }

    private sealed class Fixture
    {
        public readonly Guid participant = new Guid("00000000000000000000000000000002");
        public readonly Guid process = new Guid("22222222222222222222222222222222");
        public readonly Guid oldProcess = new Guid("11111111111111111111111111111111");
        public readonly PeerHandle handle = new PeerHandle {
            id = 3, endpoint = new IPEndPoint(IPAddress.Loopback, 18181)
        };
        public readonly Hashtable connections = new Hashtable(), retained = new Hashtable(), display = new Hashtable();
        public readonly Peer connection, presentation;

        public Fixture()
        {
            connection = new Peer { participantId = participant, processIdentity = process, handle = handle };
            presentation = new Peer { assignedSlot = 1, loadedFloor = 0, contentVerified = false, handle = handle };
            retained[participant] = connection;
            connections[handle] = connection;
            display[1] = presentation;
        }

        public object Observe()
        {
            return RecoveryRestartConnection(connections, retained, participant, process, 1, 1,
                "127.0.0.1:18181", 8f);
        }

        public bool Expired()
        {
            return RecoveryRestartConnectionExpired(connections, retained, connection, participant, process, 1, handle, 8f);
        }
    }

    private static void Case(List<string> results, string name, Func<bool> body)
    {
        bool passed;
        try { passed = body(); }
        catch (Exception error) { results.Add("FAIL " + name + " " + error.GetType().Name + ": " + error.Message); return; }
        results.Add((passed ? "PASS " : "FAIL ") + name);
    }

    public static string[] Run()
    {
        var results = new List<string>();
        Case(results, "physical-ready-with-separate-unready-display", delegate {
            var f = new Fixture(); return ReferenceEquals(f.Observe(), f.connection);
        });
        Case(results, "physical-ready-without-display", delegate {
            var f = new Fixture(); f.display.Clear(); return ReferenceEquals(f.Observe(), f.connection);
        });
        Case(results, "display-ready-does-not-make-physical-ready", delegate {
            var f = new Fixture(); f.connection.loadedFloor = 0; f.presentation.loadedFloor = 1;
            return f.Observe() == null;
        });
        Case(results, "display-dictionary-is-not-connection-dictionary", delegate {
            var f = new Fixture();
            return RecoveryRestartConnection(f.display, f.retained, f.participant, f.process, 1, 1,
                "127.0.0.1:18181", 8f) == null;
        });
        var invalid = new Dictionary<string, Action<Fixture>> {
            { "old-process", f => f.connection.processIdentity = f.oldProcess },
            { "wrong-process", f => f.connection.processIdentity = Guid.NewGuid() },
            { "empty-process", f => f.connection.processIdentity = Guid.Empty },
            { "wrong-participant", f => f.connection.participantId = Guid.NewGuid() },
            { "empty-participant", f => f.connection.participantId = Guid.Empty },
            { "wrong-slot", f => f.connection.assignedSlot = 2 },
            { "zero-slot", f => f.connection.assignedSlot = 0 },
            { "wrong-floor", f => f.connection.loadedFloor = 2 },
            { "unloaded-floor", f => f.connection.loadedFloor = 0 },
            { "recovering", f => f.connection.recoveryRequired = true },
            { "host-resuming", f => f.connection.hostResumeRequired = true },
            { "unverified-content", f => f.connection.contentVerified = false },
            { "expired", f => f.connection.lastRx = 8f },
            { "stale", f => f.connection.lastRx = 9f },
            { "nan-age", f => f.connection.lastRx = float.NaN },
            { "infinite-age", f => f.connection.lastRx = float.PositiveInfinity },
            { "negative-age", f => f.connection.lastRx = -1f },
            { "missing-participant", f => f.retained.Clear() },
            { "null-participant", f => f.retained[f.participant] = null },
            { "missing-connection", f => f.connections.Clear() },
            { "null-connection", f => f.connections[f.handle] = null },
            { "replaced-physical-object", f => f.connections[f.handle] = new Peer {
                participantId = f.participant, processIdentity = f.process, handle = f.handle } },
            { "replaced-retained-object", f => f.retained[f.participant] = new Peer {
                participantId = f.participant, processIdentity = f.process, handle = f.handle } },
            { "wrong-handle", f => f.connection.handle = new PeerHandle { id = 4, endpoint = f.handle.endpoint } },
            { "invalid-handle", f => f.connection.handle = new PeerHandle() },
            { "old-endpoint", f => f.connection.handle = new PeerHandle {
                id = f.handle.id, endpoint = new IPEndPoint(IPAddress.Loopback, 18178) } },
            { "wrong-endpoint-address", f => f.connection.handle = new PeerHandle {
                id = f.handle.id, endpoint = new IPEndPoint(IPAddress.Parse("192.0.2.1"), 18181) } }
        };
        foreach (var pair in invalid)
        {
            Action<Fixture> change = pair.Value;
            Case(results, pair.Key, delegate { var f = new Fixture(); change(f); return f.Observe() == null; });
        }
        Case(results, "replacement-between-observations-is-not-cached", delegate {
            var f = new Fixture(); object first = f.Observe(); f.connections[f.handle] = new Peer();
            return ReferenceEquals(first, f.connection) && f.Observe() == null;
        });
        Case(results, "retained-object-rebound-to-new-process", delegate {
            var f = new Fixture(); f.connection.processIdentity = f.oldProcess;
            bool oldRejected = f.Observe() == null; f.connection.processIdentity = f.process;
            return oldRejected && ReferenceEquals(f.Observe(), f.connection);
        });
        Case(results, "freshness-just-before-timeout", delegate {
            var f = new Fixture(); f.connection.lastRx = 7.999f; return ReferenceEquals(f.Observe(), f.connection);
        });
        Case(results, "admission-does-not-claim-floor-ready", delegate {
            var f = new Fixture(); f.connection.loadedFloor = 0;
            return ReferenceEquals(RecoveryRestartConnection(f.connections, f.retained, f.participant,
                f.process, 1, 0, "127.0.0.1:18181", 8f), f.connection) && f.Observe() == null;
        });
        Case(results, "display-removal-alone-is-not-offline", delegate {
            var f = new Fixture(); f.display.Clear(); f.connection.lastRx = 8f; return !f.Expired();
        });
        Case(results, "only-expired-removed-retained-connection-is-offline", delegate {
            var f = new Fixture(); f.connections.Clear(); f.connection.lastRx = 8f; return f.Expired();
        });
        Case(results, "removed-not-expired-is-not-offline", delegate {
            var f = new Fixture(); f.connections.Clear(); return !f.Expired();
        });
        Case(results, "participant-loss-is-not-retained-offline", delegate {
            var f = new Fixture(); f.connections.Clear(); f.retained.Clear(); f.connection.lastRx = 8f;
            return !f.Expired();
        });
        Case(results, "participant-replacement-is-not-retained-offline", delegate {
            var f = new Fixture(); f.connections.Clear(); f.connection.lastRx = 8f;
            f.retained[f.participant] = new Peer(); return !f.Expired();
        });
        Case(results, "process-rebound-is-not-old-process-offline", delegate {
            var f = new Fixture(); f.connections.Clear(); f.connection.lastRx = 8f;
            f.connection.processIdentity = Guid.NewGuid(); return !f.Expired();
        });
        Case(results, "same-participant-on-another-handle-is-not-offline", delegate {
            var f = new Fixture(); f.connections.Clear(); f.connection.lastRx = 8f;
            f.connections[new PeerHandle { id = 4 }] = new Peer { participantId = f.participant, assignedSlot = 2 };
            return !f.Expired();
        });
        Case(results, "same-slot-on-another-handle-is-not-offline", delegate {
            var f = new Fixture(); f.connections.Clear(); f.connection.lastRx = 8f;
            f.connections[new PeerHandle { id = 4 }] = new Peer { participantId = Guid.NewGuid(), assignedSlot = 1 };
            return !f.Expired();
        });
        Case(results, "other-participant-on-other-slot-does-not-block-expiry", delegate {
            var f = new Fixture(); f.connections.Clear(); f.connection.lastRx = 8f;
            f.connections[new PeerHandle { id = 4 }] = new Peer { participantId = Guid.NewGuid(), assignedSlot = 2 };
            return f.Expired();
        });
        return results.ToArray();
    }
}
