using System;
using System.Collections.Generic;
using EtgMultiplayer;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private const byte ProtocolRevision = WireProtocol.Revision;
        private readonly Dictionary<uint, NetworkProjectile> remoteProjectiles = new Dictionary<uint, NetworkProjectile>();
        private readonly HashSet<uint> removedProjectileIds = new HashSet<uint>();
        private readonly Dictionary<int, AIActor> clientTemplates = new Dictionary<int, AIActor>();
        public readonly List<byte[]> Sent = new List<byte[]>();
        public bool SendAllowed = true, SendThrows;
        private SendResult TrySendWorldPacketToPeer(byte[] packet, PeerHandle peer)
        {
            Attempts.Add(packet);
            if (adapter != null) return adapter(peer, packet);
            if (SendThrows) throw new InvalidOperationException("Test send failure");
            if (!SendAllowed) return SendResult.WouldBlock;
            Sent.Add(packet);
            return SendResult.Sent;
        }
        private string ResourceGuidFor(int owner)
        { AIActor actor; return clientTemplates.TryGetValue(owner, out actor) && actor != null ? actor.EnemyGuid : null; }
        private AIActor ResolveEnemyTemplate(int owner)
        { AIActor actor; return clientTemplates.TryGetValue(owner, out actor) ? actor : null; }
        public void ClientTemplate(int owner, AIActor actor) { clientTemplates[owner] = actor; }
        public void ClientAdd(uint id, int owner, Projectile projectile)
        { remoteProjectiles[id] = new NetworkProjectile { id = id, owner = owner, template = 1, projectile = projectile }; }
        public void ClientAlter(uint id, int condition)
        {
            NetworkProjectile state = remoteProjectiles[id];
            switch (condition)
            {
                case 0: remoteProjectiles.Remove(id); break;
                case 1: remoteProjectiles[id] = null; break;
                case 2: state.id++; break;
                case 3: state.kind++; break;
                case 4: state.module++; break;
                case 5: state.variant++; break;
                case 6: state.owner++; break;
                case 7: state.template++; break;
                case 8: state.projectile = null; break;
                case 9: state.projectile.gameObject.active = false; break;
                case 10: ClientAdd(id, state.owner, state.projectile); break;
                case 11: state.projectile = new GameObject("replacement").AddComponent<Projectile>(); break;
            }
        }
        public void ClientRemove(uint id)
        { removedProjectileIds.Add(id); RetireMineFlayerTrail(id); remoteProjectiles.Remove(id); }
        public void ClientTombstone(uint id) { removedProjectileIds.Add(id); }
        public void ClientReceive(byte[] packet, float now)
        { Time.unscaledTime = now; HandleMineFlayerTrail(packet); }
        public void ClientTick(float now) { Time.unscaledTime = now; TickMineFlayerTrailStreams(); }
        public void ClientClear()
        { ClearMineFlayerTrailStreams(); remoteProjectiles.Clear(); removedProjectileIds.Clear(); clientTemplates.Clear(); }
        public void Publish(uint id)
        { MineFlayerTrailCapture capture; if (mineFlayerTrailCaptures.TryGetValue(id, out capture)) PublishMineFlayerTrailCapture(capture); }
        public MineFlayerTrailVisual ClientView(uint id)
        { MineFlayerTrailStream stream; return mineFlayerTrailStreams.TryGetValue(id, out stream) ? stream.View : null; }
        public int Streams { get { return mineFlayerTrailStreams.Count; } }
        public int StreamErrors { get { return mineFlayerTrailStreamErrors; } }
        public MineFlayerTrailReplay Replay { get { return mineFlayerTrailReplay; } }
    }
}

public static partial class MineFlayerTrailTests
{
    private static EtgMultiplayerPlugin Client(Fixture fixture, uint id = 70000)
    {
        var client = new EtgMultiplayerPlugin { IsClient = true, hosting = false };
        client.ClientTemplate(0, fixture.actor);
        client.ClientAdd(id, 0, fixture.live);
        return client;
    }
    private static byte[][] StreamPackets(uint sequence = 1, uint id = 70000, int count = 4)
    {
        var frame = TrailFrame(count, id, sequence);
        frame.Template = 1;
        return TrailPackets(frame);
    }
    private static void ReceiveAll(EtgMultiplayerPlugin client, byte[][] packets, float now)
    { foreach (byte[] packet in packets) client.ClientReceive(packet, now); }
    private static bool Drawn(EtgMultiplayerPlugin client, uint id = 70000)
    {
        var view = client.ClientView(id);
        return view != null && Field<MeshRenderer>(view, "renderer") != null
            && Field<MeshRenderer>(view, "renderer").enabled;
    }
    private static void TransportTests()
    {
        for (int conflict = 0; conflict < 4; conflict++)
        {
            var fixture = new Fixture();
            var peer = Client(fixture);
            ReceiveAll(peer, StreamPackets(), 10); peer.ClientTick(10);
            var priorView = peer.ClientView(70000);
            int priorWrites = priorView == null ? -1 : Field<Mesh>(priorView, "mesh").writes;
            var packets = StreamPackets(2, 70000, 32);
            peer.ClientReceive(packets[0], 10.05f);
            byte[] bad = Changed(packets[0], conflict == 0 ? 24 : 32, 123);
            if (conflict == 2) bad = StreamPackets(2, 70000, 0)[0];
            if (conflict == 3)
            {
                var end = TrailFrame(0, 70000, 2);
                end.Template = 1; end.Ended = true; end.Mesh = null;
                bad = TrailPackets(end)[0];
            }
            peer.ClientReceive(bad, 10.1f);
            ReceiveAll(peer, packets, 10.11f); ReceiveAll(peer, packets, 10.12f);
            peer.ClientTick(10.12f);
            Check(Drawn(peer) && ReferenceEquals(priorView, peer.ClientView(70000))
                && priorView != null && Field<Mesh>(priorView, "mesh").writes == priorWrites
                && Field<Mesh>(priorView, "mesh").vertices.Count == 4 && peer.Replay.PendingCount == 0,
                "transport conflict cannot upload or reopen " + conflict);
            peer.ClientTick(10.36f);
            ReceiveAll(peer, packets, 10.37f); peer.ClientTick(10.37f);
            Check(!Drawn(peer) && peer.Replay.RetainedBytes == 0 && peer.Streams == 1,
                "transport conflict cannot extend display " + conflict);
            ReceiveAll(peer, StreamPackets(3, 70000, 32), 10.4f); peer.ClientTick(10.4f);
            Check(Drawn(peer) && Field<Mesh>(peer.ClientView(70000), "mesh").vertices.Count == 32
                && peer.StreamErrors == 0, "transport conflict newer resumes " + conflict);
            peer.ClientClear();
        }
        var f = new Fixture(); f.Start(64);
        var host = Host(f, uint.MaxValue, 0); host.Queue(); EndFrame(host, 1);
        host.HostFrame(1, false);
        var client = Client(f, uint.MaxValue);
        ReceiveAll(client, host.Sent.ToArray(), 1);
        client.ClientTick(1);
        var view = client.ClientView(uint.MaxValue);
        Check(host.Sent.Count == 3 && Drawn(client, uint.MaxValue)
            && view != null && Field<Mesh>(view, "mesh").vertices.Count == 64,
            "transport actual capture send receive view uint maximum");
        int writes = view == null ? -1 : Field<Mesh>(view, "mesh").writes;
        client.ClientTick(1.1f);
        ReceiveAll(client, host.Sent.ToArray(), 1.2f); client.ClientTick(1.2f);
        Check(view != null && Field<Mesh>(view, "mesh").writes == writes, "transport duplicate no mesh upload");
        host.Remove(uint.MaxValue, true);
        host.HostFrame(1.21f, false);
        int sent = host.Sent.Count;
        host.Remove(uint.MaxValue, true);
        ReceiveAll(client, host.Sent.ToArray(), 1.21f);
        bool endedImmediately = client.Streams == 0;
        client.ClientTick(1.21f);
        Check(sent == 4 && host.Sent.Count == sent && endedImmediately && client.ClientView(uint.MaxValue) == null,
            "transport capture removal end once");
        ReceiveAll(client, StreamPackets(100, uint.MaxValue), 1.22f); client.ClientTick(1.22f);
        Check(!Drawn(client, uint.MaxValue), "transport ended cannot resurrect");
        host.Clear(); client.ClientClear();

        for (int condition = 0; condition < 4; condition++)
        {
            f = new Fixture(); f.Start(4); host = Host(f, 1, 0); host.Queue(); EndFrame(host, 1);
            host.HostFrame(1, false);
            host.Sent.Clear();
            if (condition < 3) Session(host, condition);
            else host.hostFloorCounter++;
            host.Publish(1);
            Check(host.Sent.Count == 0 && host.Pending == 0, "transport publisher authority " + condition);
            host.Clear();
        }
        f = new Fixture(); f.Start(4); host = Host(f, 1, 0); host.Queue(); EndFrame(host, 1);
        host.HostFrame(1, false);
        host.Sent.Clear(); host.hostFloorCounter++; host.Clear();
        Check(host.Sent.Count == 0, "transport world clear never relabels old end");
        f = new Fixture(); f.Start(4); host = Host(f, 1, 0); host.Queue(); EndFrame(host, 1);
        host.HostFrame(1, false);
        host.Sent.Clear(); host.Clear();
        Check(host.Sent.Count == 0 && host.Pending == 0, "transport current scope clear silent");
        f = new Fixture(); f.Start(64); host = Host(f, 1, 0); host.Queue(); EndFrame(host, 1);
        host.Sent.Clear(); host.SendAllowed = false; host.Publish(1);
        host.HostFrame(1, false);
        Check(host.Sent.Count == 0, "transport rejected world send stops frame");
        host.SendThrows = true;
        for (int i = 0; i < 12; i++)
        { float at = 1.06f + i * .06f; EndFrame(host, at); host.HostFrame(at, false); }
        Check(host.HostErrors == 12 && host.logged == 8, "transport send exceptions bounded");
        host.Clear();

        for (int condition = 0; condition < 3; condition++)
        {
            f = new Fixture(); client = Client(f);
            if (condition == 0) client.IsClient = false;
            if (condition == 1) client.sessionStarted = false;
            if (condition == 2) client.ready = false;
            ReceiveAll(client, StreamPackets(), 1);
            Check(client.Streams == 0 && client.Replay.Count == 0, "transport receiver admission " + condition);
        }
        f = new Fixture(); client = Client(f);
        client.ClientReceive(new byte[5], 1);
        ReceiveAll(client, StreamPackets(), float.NaN);
        Check(client.Streams == 0, "transport malformed and invalid clock no view");
        client.ClientTemplate(0, null);
        ReceiveAll(client, StreamPackets(), 1); client.ClientTick(1);
        Check(!Drawn(client) && client.StreamErrors == 0, "transport waits missing owner resource");
        client.ClientTemplate(0, f.actor); client.ClientTick(1.1f);
        Check(Drawn(client), "transport delayed owner resource binds");
        client.ClientClear();
        client = Client(f);
        client.ClientAlter(70000, 0);
        ReceiveAll(client, StreamPackets(), 1); client.ClientTick(1);
        Check(client.Streams == 1 && !Drawn(client), "transport early visual waits descriptor");
        client.ClientAdd(70000, 0, f.live); client.ClientTick(1.1f);
        Check(Drawn(client), "transport pending complete binds later descriptor");
        byte[][] partial = StreamPackets(2, 70000, 64);
        client.ClientReceive(partial[0], 1.12f); client.ClientTick(1.12f);
        Check(Drawn(client) && Field<Mesh>(client.ClientView(70000), "mesh").vertices.Count == 4,
            "transport incomplete newer frame retains complete view");
        client.ClientReceive(partial[2], 1.13f); client.ClientReceive(partial[1], 1.14f);
        client.ClientTick(1.14f);
        Check(Drawn(client) && Field<Mesh>(client.ClientView(70000), "mesh").vertices.Count == 64,
            "transport reverse remaining chunks publishes complete only");
        client.ClientTick(1.50f);
        Check(client.ClientView(70000) == null && client.Streams == 1,
            "transport stale hides retains bound identity");
        ReceiveAll(client, StreamPackets(2), 1.51f); client.ClientTick(1.51f);
        Check(!Drawn(client), "transport duplicate does not revive stale view");
        ReceiveAll(client, StreamPackets(3), 1.52f); client.ClientTick(1.52f);
        Check(Drawn(client), "transport newer complete resumes stale view");
        client.ready = false; client.ClientTick(1.53f);
        Check(!Drawn(client) && client.Replay.Count == 1, "transport unready hides preserves ordering");
        client.ready = true; client.ClientTick(1.54f);
        Check(Drawn(client), "transport readiness restores current complete view");
        client.ClientRemove(70000);
        ReceiveAll(client, StreamPackets(4), 1.55f); client.ClientTick(1.55f);
        Check(client.Streams == 0 && !Drawn(client), "transport explicit projectile retirement");
        client.ClientClear();

        for (int condition = 0; condition < 12; condition++)
        {
            f = new Fixture(); client = Client(f);
            ReceiveAll(client, StreamPackets(), 1); client.ClientTick(1);
            client.ClientAlter(70000, condition); client.ClientTick(1.1f);
            ReceiveAll(client, StreamPackets(2), 1.2f); client.ClientTick(1.2f);
            Check(client.ClientView(70000) == null && client.Streams == 0,
                "transport bound projectile identity " + condition);
            client.ClientClear();
        }
        f = new Fixture(); client = Client(f);
        ReceiveAll(client, StreamPackets(), 1); client.ClientTick(1); client.ClientTick(1.36f);
        client.ClientAlter(70000, 10);
        ReceiveAll(client, StreamPackets(2), 1.4f); client.ClientTick(1.4f);
        Check(!Drawn(client) && client.Streams == 0, "transport stale cannot rebind replaced identity");
        client.ClientClear();

        for (int condition = 0; condition < 4; condition++)
        {
            f = new Fixture(); client = Client(f);
            if (condition == 0) f.actor.EnemyGuid = "wrong";
            if (condition == 1) f.actor.bulletBank.Bullets[1].Name = "default";
            if (condition == 2) f.actor.bulletBank.Bullets.Clear();
            if (condition == 3) f.actor.bulletBank.Bullets[1].BulletObject = null;
            ReceiveAll(client, StreamPackets(), 1); client.ClientTick(1);
            Check(!Drawn(client) && client.StreamErrors == 1, "transport exact resource admission " + condition);
            client.ClientClear();
        }
        f = new Fixture(); client = Client(f);
        client.Enroll(0, f.actor); client.LoseOwner(0);
        f.actor.healthHaver.IsDead = true;
        ReceiveAll(client, StreamPackets(), 1); client.ClientTick(1);
        Check(Drawn(client), "transport surviving projectile independent of live owner");
        view = client.ClientView(70000);
        var root = view == null ? null : Field<GameObject>(view, "root");
        client.ClientClear();
        Check(client.Streams == 0 && client.Replay.Count == 0 && (!ReferenceEquals(root, null) && root.destroyed)
            && Field<MineFlayerTrailResources>(client, "mineFlayerTrailClientResource") == null,
            "transport world clears view resource ordering");
        client.ClientTemplate(0, f.actor); client.ClientAdd(70000, 0, f.live);
        ReceiveAll(client, StreamPackets(), 2); client.ClientTick(2);
        Check(Drawn(client), "transport new world admits reused id");
        client.sessionStarted = false; client.ClientTick(2.1f);
        Check(client.Streams == 0 && client.Replay.Count == 0, "transport session exit clears");

        f = new Fixture(); client = Client(f);
        client.ClientTombstone(70000); ReceiveAll(client, StreamPackets(), 1);
        bool rejectedAtIngress = client.Streams == 0 && client.Replay.Count == 0;
        client.ClientTick(1);
        Check(rejectedAtIngress && !Drawn(client) && client.Streams == 0, "transport early tombstone rejects before replay");
        client.ClientClear();
        f = new Fixture(); client = Client(f); client.ClientAlter(70000, 0);
        ReceiveAll(client, StreamPackets(), 1); client.ClientTick(1.36f);
        Check(client.Streams == 0, "transport unknown expired visual drops slot");
        client.ClientClear();

        f = new Fixture(); client = Client(f);
        for (uint id = 1; id <= 5000; id++) client.ClientRemove(id);
        ReceiveAll(client, StreamPackets(), 1); client.ClientTick(1);
        Check(Drawn(client) && client.Replay.Count == 1, "transport unrelated projectile removals preserve capacity");
        client.ClientClear();
        f = new Fixture(); client = Client(f);
        for (uint id = 1; id <= 270; id++) ReceiveAll(client, StreamPackets(1, id), 1);
        Check(client.Streams == 256 && client.StreamErrors == 14 && client.logged == 8,
            "transport view bound and error limit");
        client.ClientClear();
        f = new Fixture(); client = Client(f);
        Mesh.FailUpload = true;
        ReceiveAll(client, StreamPackets(), 1); client.ClientTick(1);
        Mesh.FailUpload = false;
        Check(client.Streams == 0 && client.StreamErrors == 1
            && UnityEngine.Object.All.TrueForAll(o => o.name != "EtgmMineFlayerTrail" || o.destroyed),
            "transport failed upload releases owned view");
        client.ClientClear();
    }
}
