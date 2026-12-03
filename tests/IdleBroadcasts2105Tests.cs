using System;
using System.Collections.Generic;
using System.Reflection;
#if FORGEHAMMER || ROOMLIGHTING || CHALLENGE
using UnityEngine;
using Dungeonator;
#endif

namespace EtgMultiplayer
{
    public static class IdleBroadcasts2105Entry
    {
        public static void Main() { EtgMultiplayerPlugin.RunIdleBroadcasts2105(); }
    }

    public partial class EtgMultiplayerPlugin
    {
        private static void IdleAssert(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }

        private static void IdleCount(string lane, int actual, int baseline, int candidate = 0)
        {
#if CANDIDATE
            IdleAssert(actual == candidate, lane + " steady idle packets: " + actual);
#else
            IdleAssert(actual == baseline, lane + " baseline packets: " + actual);
#endif
            Console.WriteLine("{0} idle={1}", lane, actual);
        }

#if TORCH || KICKABLE
        private const byte ProtocolRevision = 255;
        private const uint Magic = WireProtocol.Magic;
        private bool IsClient, sessionStarted = true, hosting = true;
        private readonly List<byte[]> packets = new List<byte[]>();
        private void BroadcastWorldPacket(byte[] packet) { packets.Add(packet); }
#endif

#if TORCH
        private static int EnvironmentId(byte kind, TorchController torch) { return torch.Id; }

        public static void RunIdleBroadcasts2105()
        {
            var host = new EtgMultiplayerPlugin();
            var torch = new TorchController { Id = 17, canBeRelit = true };
            TorchStartPostfix(torch);
            for (int tick = 0; tick < 80; tick++) { Time.unscaledTime += 0.75f; host.TickTorches(); }
            IdleCount("torch/60s", host.packets.Count, 80, 5);
#if CANDIDATE
            byte[] baseline = host.packets[0], baselineRepair = host.packets[host.packets.Count-1];
            IdleAssert(TorchWire.Valid(baseline, ProtocolRevision) && TorchWire.Read(baseline).Lit
                && TorchWire.Read(baseline).Revision == TorchWire.Read(baselineRepair).Revision, "authored baseline is stable");
            host.packets.Clear();
            IdleAssert(!TorchCollisionCanChangeState(torch, CoreDamageTypes.None)
                && TorchCollisionCanChangeState(torch, CoreDamageTypes.Water)
                && TorchCollisionCanChangeState(torch, CoreDamageTypes.Fire), "eligibility independent of lagging lit state");
            torch.canBeRelit = false;
            IdleAssert(!TorchCollisionCanChangeState(torch, CoreDamageTypes.Fire), "cannot relight with fire");
            torch.anyProjectileBreaks = true;
            IdleAssert(TorchCollisionCanChangeState(torch, CoreDamageTypes.None), "any-projectile flag still admits collision");
            torch.SetLit(false);
            host.PublishTorch(torch, Vector2.zero);
            byte[] dropped = host.packets[0];
            Time.unscaledTime += 0.75f; host.TickTorches();
            byte[] repair = host.packets[1];
            IdleAssert(TorchWire.Valid(repair, ProtocolRevision) && TorchWire.Read(dropped).Revision == TorchWire.Read(repair).Revision,
                "retry retains authoritative revision");
            Time.unscaledTime += 0.75f; host.TickTorches();
            for (int tick = 0; tick < 13; tick++) { Time.unscaledTime += 0.75f; host.TickTorches(); }
            IdleAssert(host.packets.Count == 3, "two fast repairs followed by quiet window");
            Time.unscaledTime += 0.75f; host.TickTorches();
            byte[] late = host.packets[3];
            torch.SetLit(true);
            host.PublishTorch(torch, Vector2.zero);
            byte[] latest = host.packets[4];
            IdleAssert(TorchWire.Read(latest).Revision > TorchWire.Read(late).Revision, "second transition supersedes retained packet");
            GameManager.Instance.Dungeon = new Dungeon();
            host.torchStates.Clear();
            host.TickTorches();
            IdleAssert(torchBindings.Count == 0 && host.packets.Count == 5, "torch floor clears held state");
            var client = new EtgMultiplayerPlugin { IsClient = true };
            var replica = new TorchController { Id = 17, canBeRelit = true, disappearAfterDouse = true };
            TorchStartPostfix(replica);
            replica.BeamCollision(CoreDamageTypes.Water);
            IdleAssert(!replica.Lit && !replica.Cell.cellVisualData.lightObject.Active && !replica.flameAnimator.Renderer.enabled,
                "local Beam douses the light and flame before the first authority packet");
            client.HandleTorchState(TorchWire.Read(baselineRepair));
            IdleAssert(replica.Lit && replica.Cell.cellVisualData.lightObject.Active && replica.flameAnimator.Renderer.enabled
                && replica.renderers[0].enabled && replica.flameAnimator.Animation == replica.flameAnim,
                "late client restores the light and flame despite dropped first baseline");
            replica.BeamCollision(CoreDamageTypes.Water);
            client.HandleTorchState(TorchWire.Read(baselineRepair)); client.TickTorches();
            IdleAssert(replica.Lit && replica.Cell.cellVisualData.lightObject.Active && replica.flameAnimator.Renderer.enabled,
                "same revision still repairs later local Beam drift at maintenance");
            client.HandleTorchState(TorchWire.Read(repair));
            IdleAssert(!replica.Lit, "first torch packet lost, retry applied");
            client = new EtgMultiplayerPlugin { IsClient = true };
            replica.SetLit(true);
            client.HandleTorchState(TorchWire.Read(late));
            IdleAssert(!replica.Lit, "late torch receiver catches up");
            client.HandleTorchState(TorchWire.Read(latest)); client.HandleTorchState(TorchWire.Read(late));
            IdleAssert(replica.Lit, "stale douse cannot undo newer relight");
            torchBindings.Clear();
            var crowded = new EtgMultiplayerPlugin();
            for (int index = 1; index <= 25; index++) TorchStartPostfix(new TorchController { Id = index });
            Time.unscaledTime += 10f;
            var repaired = new HashSet<int>();
            for (int tick = 0; tick < 4; tick++)
            {
                int priorCount = crowded.packets.Count;
                crowded.TickTorches();
                IdleAssert(crowded.packets.Count - priorCount <= 8, "torch repair budget exceeded");
                for (int index = priorCount; index < crowded.packets.Count; index++)
                    IdleAssert(repaired.Add(TorchWire.Read(crowded.packets[index]).Id), "duplicate before full rotation");
                Time.unscaledTime += 0.75f;
            }
            IdleAssert(repaired.Count == 25, "large floor rotation starved authored torches");
            torchBindings.Clear();
            var woken = new EtgMultiplayerPlugin();
            var hidden = new TorchController { Id = 40 };
            torchBindings.Add(new TorchBinding { Torch = hidden, Dungeon = GameManager.Instance.Dungeon, Id = hidden.Id });
            woken.TickTorches();
            TorchStartPostfix(hidden);
            IdleAssert(woken.packets.Count == 0 && torchBindings.Count == 1, "pre-Start binding is quiet and not registered twice");
            Time.unscaledTime += 10f;
            woken.TickTorches();
            IdleAssert(woken.packets.Count == 1 && TorchWire.Read(woken.packets[0]).Lit, "pre-Start binding gets one lit baseline");
            Console.WriteLine("TORCH PASS beam-baseline drop1 late-join supersession floor-reset hidden-wake rotation=25 max/tick=8");
#endif
        }
#endif

#if KICKABLE
        private const byte EnvironmentMinor = 1;
        private static int ComputeEnvironmentId(byte kind, MinorBreakable minor) { return minor.Id; }
        private bool EnvironmentSceneReady() { return true; }
        private void ReplayKickable(KickableSnapshot snapshot, KickableBinding binding) { snapshot.applied = snapshot.value.Sequence; }
        private void EnvironmentLogThrottled(string key, string message) { throw new InvalidOperationException(message); }

        public static void RunIdleBroadcasts2105()
        {
            var host = new EtgMultiplayerPlugin();
            var item = new KickableObject();
            KickableStartPostfix(item);
            for (int tick = 0; tick < 80; tick++) host.TickKickables(0.75f);
            IdleCount("kickable/60s", host.packets.Count, 80);
#if CANDIDATE
            item.specRigidbody.Velocity = new Vector2 { x = 1 };
            for (int tick = 0; tick < 16; tick++)
            {
                item.transform.position.x++;
                host.TickKickables(0.0625f);
            }
            IdleAssert(host.packets.Count == 16, "rolling samples not throttled to idle cadence");
            item.specRigidbody.Velocity = Vector2.zero;
            host.TickKickables(0.0625f);
            int stopPacket = host.packets.Count - 1;
            host.TickKickables(0.25f);
            byte[] repair = host.packets[stopPacket+1];
            KickableEvent stop;
            IdleAssert(KickableWire.TryRead(repair, Magic, ProtocolRevision, false, out stop) && stop.Flags == 0 && stop.X == 16f,
                "stopped pose recovers after first packet lost");
            item.minor.IsBroken = true;
            item.sprite.spriteId = 9;
            host.CaptureKickableBreak(item.minor);
            IdleAssert(host.HasCapturedKickableBreak(item.minor.Id), "specialized terminal owns generic retry suppression");
            int brokenPacket = host.packets.Count - 1;
            kickableBindings.Clear();
            host.TickKickables(0.25f); host.TickKickables(0.25f);
            int sends = host.packets.Count;
            IdleAssert(sends == brokenPacket + 3, "orphan terminal has one resend lane");
            host.TickKickables(11.5f);
            IdleAssert(host.packets.Count == sends, "broken fast retries end");
            host.TickKickables(0.5f);
            byte[] late = host.packets[sends];
            var client = new EtgMultiplayerPlugin { IsClient = true };
            client.HandleKickableState(late);
            client.HandleKickableState(repair);
            IdleAssert((client.kickableSnapshots[item.minor.Id].value.Flags & KickableWire.Broken) != 0
                && client.kickableSnapshots[item.minor.Id].value.Sprite == 9, "late join terminal resists stale stop");
            host.ClearKickables(); GameManager.Instance.Dungeon = new Dungeon();
            host.TickKickables(20f);
            IdleAssert(!host.HasCapturedKickableBreak(item.minor.Id) && host.packets.Count == sends+1, "floor clears broken ownership and retries");
            Console.WriteLine("KICKABLE PASS rolling=16 stop-drop1 broken-round-robin supersession floor-reset");
#endif
        }
#endif

#if FORGEHAMMER
        public static void RunIdleBroadcasts2105()
        {
            var host = Instance = new EtgMultiplayerPlugin();
            var room = Room(15);
            var hammer = new ForgeHammerController(room);
            host.RegisterForgeHammer(hammer, room, true);
            for (int tick = 0; tick < 1200; tick++) { Time.unscaledTime += 0.05f; host.TickForgeHammers(); }
            IdleCount("forge/60s", host.Sent.Count, 1200);
#if CANDIDATE
            hammer.Activate();
            NativeForgeHammerState.SetValue(hammer, NativeForgeHammerStates.GetValue((int)ForgeHammerPhase.InitialDelay));
            ForgeHammerStatePostfix(hammer);
            for (int tick = 0; tick < 20; tick++) ForgeHammerMovementPrefix(hammer);
            IdleAssert(host.Sent.Count == 1, "fixed-step cannot bypass send clock");
            Time.unscaledTime += 0.0625f; ForgeHammerMovementPrefix(hammer); host.TickForgeHammers();
            IdleAssert(host.Sent.Count == 2, "movement and regular timer share cadence");
            hammer.Deactivate();
            NativeForgeHammerState.SetValue(hammer, NativeForgeHammerStates.GetValue((int)ForgeHammerPhase.Gone));
            ForgeHammerStatePostfix(hammer);
            ForgeHammerFrame terminal;
            IdleAssert(ForgeHammerWire.TryRead(host.Sent[2], ProtocolRevision, out terminal)
                && terminal.Phase == ForgeHammerPhase.Gone && (terminal.Flags & ForgeHammerWire.Active) == 0,
                "native close publishes terminal immediately");
            Time.unscaledTime += 11f; host.TickForgeHammers(); IdleAssert(host.Sent.Count == 3, "known stopped hammer is quiet");
            Time.unscaledTime += 1.25f; host.TickForgeHammers(); IdleAssert(host.Sent.Count == 4, "known terminal is available to late receiver");
            host.ClearForgeHammers(); Time.unscaledTime += 15f; host.TickForgeHammers();
            IdleAssert(host.Sent.Count == 4, "old-floor hammer no longer sent");
            Console.WriteLine("FORGE PASS fixed-limit=1/20 terminal late-join floor-reset");
#endif
        }
#endif

#if ROOMLIGHTING
        public static void RunIdleBroadcasts2105()
        {
            var room = Setup(); var host = Instance = new EtgMultiplayerPlugin();
            var dark = Wrap(room, false);
            while (dark.MoveNext()) { }
            host.TickRoomLighting();
            byte[] active = host.sent[0];
            var restore = Wrap(room, true);
            while (restore.MoveNext()) { }
            for (int tick = 0; tick < 480; tick++) { Time.unscaledTime += 0.125f; host.TickRoomLighting(); }
            int terminalPackets = host.sent.Count - 1;
#if CANDIDATE
            IdleAssert(terminalPackets == 3 && host.observedRoomLighting.Count == 0, "room observer retires after bounded terminal repair");
            var stream = new RoomLightingStream(room.area.basePosition.x, room.area.basePosition.y);
            byte[] output;
            IdleAssert(stream.Accept(active, ProtocolRevision, 0f) && stream.Accept(host.sent[2], ProtocolRevision, 0.25f)
                && stream.TryGet(0.25f, out output) && (output[5] & RoomLightingWire.Active) == 0,
                "second terminal releases stale active state when first lost");
            dark = Wrap(room, false); while (dark.MoveNext()) { }
            Time.unscaledTime += 0.125f; host.TickRoomLighting();
            IdleAssert(host.observedRoomLighting.Count == 1 && (host.sent[host.sent.Count-1][5] & RoomLightingWire.Active) != 0,
                "new active episode is retained");
            host.ClearRoomLightingObservation(); host.TickRoomLighting();
            IdleAssert(host.observedRoomLighting.Count == 0 && host.sent.Count == 5, "room lighting floor reset");
#else
            IdleAssert(terminalPackets == 480, "baseline terminal was not continuously broadcast");
#endif
            Console.WriteLine("lighting/60s terminal={0}", terminalPackets);
        }
#endif

#if CHALLENGE
        public static void RunIdleBroadcasts2105()
        {
            var room = Room(44);
            var player = new PlayerController { CurrentRoom = room };
            GameManager.Instance = new GameManager { PrimaryPlayer = player, AllPlayers = new[] { player } };
            ChallengeManager.ChallengeModeType = ChallengeModeType.None;
            var host = new EtgMultiplayerPlugin();
            var client = new EtgMultiplayerPlugin { IsClient = true };
            for (int tick = 0; tick < 240; tick++) { host.TickNetworkChallengeRooms(0.25f); client.TickNetworkChallengeRooms(0.25f); }
            IdleCount("challenge/60s host", host.snapshotCalls, 240);
            IdleCount("challenge/60s client", client.profileCalls, 240);
#if CANDIDATE
            ChallengeManager.ChallengeModeType = ChallengeModeType.ChallengeMode;
            host.TickNetworkChallengeRooms(0.25f); client.TickNetworkChallengeRooms(0.25f);
            IdleAssert(host.snapshotCalls == 1 && client.profileCalls == 1, "first mode and owner updates resume");
            ChallengeManager.ChallengeModeType = ChallengeModeType.None;
            host.TickNetworkChallengeRooms(0.25f); client.TickNetworkChallengeRooms(0.25f);
            IdleAssert(host.snapshotCalls == 2 && client.profileCalls == 1, "terminal mode remains available, unrelated owner profile stops");
            host.TickNetworkChallengeRooms(1.5f); IdleAssert(host.snapshotCalls == 2, "closed challenge no fast repeats");
            host.TickNetworkChallengeRooms(0.5f); IdleAssert(host.snapshotCalls == 3, "terminal mode late join converges");
            GameManager.Instance.Dungeon = new Dungeon();
            host.TickNetworkChallengeRooms(2f); IdleAssert(host.snapshotCalls == 3, "closed mode does not leak across floors");
            Console.WriteLine("CHALLENGE PASS mode-resume terminal mode floor-scope");
#endif
        }
#endif
    }

#if TORCH || KICKABLE
    internal static class WireProtocol { public const uint Magic = 0x4D475445; }
    public sealed class GameManager { public static GameManager Instance = new GameManager(); public Dungeon Dungeon = new Dungeon(); }
    public sealed class Dungeon { public object data = new object(); }
    public struct Vector2
    {
        public float x,y;
        public Vector2(float x,float y) { this.x=x; this.y=y; }
        public static Vector2 zero { get { return new Vector2(); } }
        public float sqrMagnitude { get { return x*x+y*y; } }
#if TORCH
        public static Vector2 operator *(Vector2 value, float scale) { return new Vector2(value.x * scale, value.y * scale); }
        public Vector2 normalized { get { return sqrMagnitude > 0f ? this * (1f / (float)Math.Sqrt(sqrMagnitude)) : zero; } }
        public Vector3 ToVector3ZUp() { return (Vector3)this; }
#endif
    }
    public struct Vector3
    {
        public float x,y,z;
#if TORCH
        public static explicit operator Vector3(Vector2 value) { return new Vector3 { x=value.x, y=value.y }; }
        public static Vector3 operator +(Vector3 first, Vector3 second) { return new Vector3 { x=first.x+second.x, y=first.y+second.y, z=first.z+second.z }; }
#endif
    }
    public sealed class Transform
    {
        public Vector3 position;
#if TORCH
        public static bool operator !(Transform value) { return value == null; }
#endif
    }
    public static class Time { public static float unscaledTime; }
#endif
#if TORCH
    [Flags] public enum CoreDamageTypes { None=0, Water=1, Fire=2 }
    public sealed class TorchController
    {
        private bool m_isLit = true;
        public int Id;
        public bool canBeRelit, anyProjectileBreaks, createsShardsOnDouse, disappearAfterDouse;
        public Transform transform = new Transform();
        public Transform douseOffset;
        public Renderer[] renderers = { new Renderer() };
        public TorchVisibility visibilityManager = new TorchVisibility();
        public TorchCell Cell = new TorchCell();
        public TorchVfx douseVfx = new TorchVfx();
        public TorchAnimator flameAnimator = new TorchAnimator();
        public TorchBody specRigidbody = new TorchBody();
        public TorchShards[] douseShards = new TorchShards[0];
        public object sprite;
        public string flameAnim = "lit", dousedAnim = "unlit";
        public bool Lit { get { return m_isLit; } }
        public void SetLit(bool value) { m_isLit = value; }
        public void BeamCollision(CoreDamageTypes damage)
        {
            if ((damage & CoreDamageTypes.Water) == 0) return;
            m_isLit = false;
            foreach (Renderer renderer in renderers) renderer.enabled = false;
            Cell.cellVisualData.lightObject.SetActive(false);
            flameAnimator.PlayAndDisableRenderer(dousedAnim);
        }
    }
    public sealed class Renderer { public bool enabled = true; }
    public sealed class TorchVisibility { public void RemoveIgnoredRenderer(Renderer value) { } public void AddIgnoredRenderer(Renderer value) { } }
    public sealed class TorchCell { public TorchCellVisual cellVisualData = new TorchCellVisual(); }
    public sealed class TorchCellVisual { public TorchLightObject lightObject = new TorchLightObject(); }
    public sealed class TorchLightObject { public bool Active = true; public void SetActive(bool active) { Active = active; } }
    public sealed class TorchVfx { public void DestroyAll() { } public void SpawnAtPosition(params object[] values) { } }
    public sealed class TorchBody { public Vector2 UnitCenter; }
    public sealed class TorchShards { public void SpawnShards(params object[] values) { } }
    public sealed class TorchAnimator
    {
        public readonly Renderer Renderer = new Renderer();
        public readonly TorchLightObject gameObject = new TorchLightObject();
        public string Animation;
        public T GetComponent<T>() where T : class { return Renderer as T; }
        public void Play(string animation) { Animation = animation; }
        public void PlayAndDisableRenderer(string animation) { Play(animation); Renderer.enabled = false; }
        public void PlayAndDestroyObject(string animation) { Play(animation); gameObject.SetActive(false); }
    }
    internal static class AccessTools { public static FieldInfo Field(Type type,string name) { return type.GetField(name, BindingFlags.NonPublic | BindingFlags.Instance); } }
#endif
#if KICKABLE
    public class Component { public Component linked; public T GetComponent<T>() where T:class { return linked as T; } }
    public sealed class MinorBreakable : Component { public int Id=19; public bool IsBroken, destroyOnBreak, makeParallelOnBreak, explodesOnBreak; public string breakAnimName; public int GetInstanceID() { return Id; } }
    public sealed class RigidBody { public Vector2 Velocity; }
    public sealed class Sprite { public int spriteId, offScreenCachedID; public bool hasOffScreenCachedUpdate; }
    public sealed class Timer { public bool activeSelf; }
    public sealed class KickableObject : Component
    {
        public readonly MinorBreakable minor = new MinorBreakable();
        public RigidBody specRigidbody = new RigidBody();
        public Transform transform = new Transform();
        public Sprite sprite = new Sprite();
        public Timer timerVFX;
        public KickableObject() { linked = minor; }
    }
#endif
}
#if TORCH
namespace UnityEngine { public static class Object { public static void Destroy(EtgMultiplayer.TorchLightObject item) { item.SetActive(false); } } }
#endif
