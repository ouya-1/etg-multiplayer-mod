using System;
using System.Collections.Generic;
using UnityEngine;

namespace UnityEngine
{
    public class GameObject
    {
        public bool activeInHierarchy = true;
        public object component;
        public void SetActive(bool active) { activeInHierarchy = active; }
        public T GetComponent<T>() where T : class { return component as T; }
    }
    public class Shader { }
    public class Material { public Shader shader = new Shader(); }
    public class Renderer { public bool enabled = true; public Material material = new Material(); }
    public struct Color { public float a; }
    public static class Time { public static float unscaledTime; }
    public struct Vector2
    {
        public float x, y;
        public static Vector2 zero { get { return new Vector2(); } }
        public static Vector2 operator -(Vector2 left, Vector2 right) { return new Vector2 { x = left.x - right.x, y = left.y - right.y }; }
        public static float Distance(Vector2 left, Vector2 right)
        {
            Vector2 delta = left - right;
            return (float)Math.Sqrt(delta.x * delta.x + delta.y * delta.y);
        }
    }
    public static class Mathf
    {
        public const float Rad2Deg = (float)(180 / Math.PI);
        public static float Atan2(float y, float x) { return (float)Math.Atan2(y, x); }
        public static float Abs(float value) { return Math.Abs(value); }
        public static float Clamp01(float value) { return Math.Max(0f, Math.Min(1f, value)); }
    }
}
public sealed class MeduziDeathController { }
public sealed class GameManager
{
    public static readonly GameManager Instance = new GameManager();
    public static bool HasInstance { get { return true; } }
    public bool IsLoadingLevel, IsPaused;
    public PlayerController PrimaryPlayer;
}
public sealed class PlayerController
{
    public HealthHaver healthHaver;
    public tk2dSpriteAnimator spriteAnimator;
    public SpeculativeRigidbody specRigidbody;
    public float FacingDirection, CurrentStoneGunTimer;
}
public sealed class HealthHaver { public bool IsDead, IsVulnerable; }
public sealed class tk2dSpriteAnimator { public bool QueryInvulnerabilityFrame() { return false; } }
public enum ColliderType { HitBox }
public sealed class SpeculativeRigidbody { public Vector2 GetUnitCenter(ColliderType type) { return Vector2.zero; } }
public static class BraveTime { public const float DeltaTime = 0.125f; }
public static class BraveMathCollege
{
    public static float LinearToSmoothStepInterpolate(float from, float to, float fraction)
    { return from + (to - from) * fraction * fraction * (3f - 2f * fraction); }
}
public class tk2dBaseSprite
{
    public GameObject gameObject = new GameObject();
    public Renderer renderer = new Renderer();
    public Color color;
    public bool usesOverrideMaterial, outlines;
}
public class tk2dSprite : tk2dBaseSprite { }
public class AIShooter
{
    public object Inventory = new object(), EquippedGun;
    public bool enabled, gunVisible;
    public void Initialize() { Inventory = new object(); }
    public void ToggleGunAndHandRenderers(bool visible, string reason) { gunVisible = visible; }
}
public class AIActor
{
    public object aiAnimator = new object(), spriteAnimator = new object();
    public string EnemyGuid = "c367f00240a64d5d9f3c26484dc35833";
    public tk2dSprite sprite = new tk2dSprite();
    public GameObject ShadowObject = new GameObject { component = new tk2dSprite() };
    public AIShooter aiShooter = new AIShooter();
    public int GetInstanceID() { return GetHashCode(); }
}
public static class SpriteOutlineManager
{
    public static void ToggleOutlineRenderers(tk2dBaseSprite sprite, bool visible) { sprite.outlines = visible; }
}
public static class ShaderCache
{
    private static readonly Shader blend = new Shader();
    public static Shader Acquire(string name) { return blend; }
}
namespace EtgMultiplayer
{
    public static class WireProtocol { public const uint Magic = 0x4d475445; }
    public partial class EtgMultiplayerPlugin
    {
        private const byte ProtocolRevision = 255;
        private bool IsClient = true, sessionStarted = true;
        private sealed class ReconnectWaitState { public int Slot; }
        private readonly ReconnectWaitState reconnectWait = new ReconnectWaitState();
        private static bool IsNetworkGhost(PlayerController player) { return false; }
        private sealed class BossChildView { public string path; public tk2dSprite sprite; }
        private sealed class BossChildren
        {
            public AIActor actor;
            public Dictionary<uint, BossChildView> parts = new Dictionary<uint, BossChildView>();
        }
        private readonly Dictionary<int, BossChildren> bossChildren = new Dictionary<int, BossChildren>();
        private readonly Dictionary<int, AIActor> actors = new Dictionary<int, AIActor>();
        private readonly HashSet<int> tombstones = new HashSet<int>();
        private bool TryGetBossChildrenActor(int id, out AIActor actor)
        {
            actor = null;
            return !tombstones.Contains(id) && actors.TryGetValue(id, out actor);
        }
        private bool IsEnemyTombstoned(int id) { return tombstones.Contains(id); }
        private void TraceMeduziVisualBody(int id, AIActor actor) { }
        private void LogBoth(string message) { }
        private void TickMeduziAnimations() { }
        private void HandleMeduziEvent(byte[] packet) { }
        private void ClearMeduziProjectileVisuals() { }
        private void ClearMeduziAnimations() { }
        private void ApplyMeduziBodyCommand(int id, AIActor actor, int kind, int flags, float value, uint key) { }

        private static int checks, failures;
        private static void Check(bool condition, string name)
        {
            checks++;
            if (!condition) { failures++; Console.WriteLine("FAIL " + name); }
        }
        private static byte[] Packet(int id, uint sequence, bool submerged)
        {
            byte[] packet = new byte[MeduziPresentationWire.StateSize];
            Array.Copy(BitConverter.GetBytes(WireProtocol.Magic), packet, 4);
            packet[4] = MeduziPresentationWire.StateMessage;
            packet[7] = ProtocolRevision;
            Array.Copy(BitConverter.GetBytes(sequence), 0, packet, 8, 4);
            Array.Copy(BitConverter.GetBytes((ushort)id), 0, packet, 12, 2);
            packet[14] = submerged ? (byte)(MedShadow | MedCrawl | MedCrawlSprite) : (byte)(MedGunHand | MedOutline | MedShadow);
            packet[15] = submerged ? (byte)2 : (byte)0;
            Array.Copy(BitConverter.GetBytes(submerged ? 0f : 1f), 0, packet, 16, 4);
            Array.Copy(BitConverter.GetBytes(submerged ? 7 : -1), 0, packet, 20, 4);
            return packet;
        }
        private AIActor Bind(int id)
        {
            AIActor actor = new AIActor();
            actors[id] = actor;
            BossChildren children = new BossChildren { actor = actor };
            children.parts[1] = new BossChildView { path = "$etgm-meduzi/crawl/", sprite = new tk2dSprite() };
            bossChildren[id] = children;
            return actor;
        }
        private void CheckVisual(int id, bool submerged, string name)
        {
            AIActor actor = actors[id];
            Check(actor.aiShooter.gunVisible == !submerged, name + " gun");
            Check(actor.sprite.outlines == !submerged, name + " outline");
            Check(bossChildren[id].parts[1].sprite.gameObject.activeInHierarchy == submerged, name + " crawl");
            Check(actor.ShadowObject.GetComponent<tk2dSprite>().color.a == (submerged ? 0f : 1f), name + " shadow");
        }
        private static void LiveSupersedesPending(bool oldSubmerged, uint oldSequence, uint newSequence)
        {
            Time.unscaledTime = 10f;
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
            string name = "live replaces pending " + oldSubmerged + " " + oldSequence;
            plugin.HandleMeduziVisual(Packet(7, oldSequence, oldSubmerged));
            Check(plugin.meduziPendingVisuals.Count == 1, name + " initially queued");
            plugin.Bind(7);
            plugin.HandleMeduziVisual(Packet(7, newSequence, !oldSubmerged));
            Check(plugin.meduziPendingVisuals.Count == 0, name + " consumed at apply");
            plugin.TickMeduziVisuals();
            plugin.CheckVisual(7, !oldSubmerged, name);
            plugin.HandleMeduziVisual(Packet(7, oldSequence, oldSubmerged));
            plugin.HandleMeduziVisual(Packet(7, newSequence, oldSubmerged));
            plugin.TickMeduziVisuals();
            plugin.CheckVisual(7, !oldSubmerged, name + " stale and duplicate rejected");
        }
        private static void DeferredLatestWins()
        {
            Time.unscaledTime = 10f;
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
            plugin.HandleMeduziVisual(Packet(7, 10, true));
            Time.unscaledTime = 11f;
            plugin.HandleMeduziVisual(Packet(7, 11, false));
            plugin.HandleMeduziVisual(Packet(7, 9, true));
            plugin.TickMeduziVisuals();
            Check(plugin.meduziPendingVisuals.Count == 1, "unbound newest retained");
            Check(BitConverter.ToUInt32(plugin.meduziPendingVisuals[7].packet, 8) == 11, "stale does not replace pending");
            Check(plugin.meduziPendingVisuals[7].receivedAt == 11f, "new pending arrival retained");
            plugin.Bind(7);
            plugin.TickMeduziVisuals();
            Check(plugin.meduziPendingVisuals.Count == 0, "delayed application consumes pending");
            plugin.CheckVisual(7, false, "latest deferred applied");
        }
        private static void DifferentEntities()
        {
            Time.unscaledTime = 10f;
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
            plugin.HandleMeduziVisual(Packet(7, 10, true));
            plugin.HandleMeduziVisual(Packet(8, 20, true));
            plugin.Bind(7);
            plugin.HandleMeduziVisual(Packet(7, 11, false));
            Check(plugin.meduziPendingVisuals.ContainsKey(8), "other actor pending retained");
            plugin.Bind(8);
            plugin.TickMeduziVisuals();
            plugin.CheckVisual(7, false, "first actor new state");
            plugin.CheckVisual(8, true, "second actor pending state");
        }
        private static void InvalidStateDoesNotConsume()
        {
            for (int variant = 0; variant < 9; variant++)
            {
                Time.unscaledTime = 10f;
                EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
                plugin.HandleMeduziVisual(Packet(7, 10, true));
                plugin.Bind(7);
                byte[] invalid = Packet(7, 11, false);
                switch (variant)
                {
                    case 0: invalid[5] = 1; break;
                    case 1: invalid[7] = 254; break;
                    case 2: invalid[14] = 128; break;
                    case 3: invalid[15] = 4; break;
                    case 4: Array.Copy(BitConverter.GetBytes(float.NaN), 0, invalid, 16, 4); break;
                    case 5: invalid[28] = 1; break;
                    case 6: Array.Resize(ref invalid, 31); break;
                    case 7: Array.Copy(BitConverter.GetBytes(0u), 0, invalid, 8, 4); break;
                    case 8: invalid[14] |= MedCrawlSprite; break;
                }
                Check(!MeduziPresentationWire.ValidState(invalid, ProtocolRevision), "invalid packet " + variant);
                plugin.HandleMeduziVisual(invalid);
                Check(plugin.meduziPendingVisuals.Count == 1, "invalid leaves pending " + variant);
                Check(plugin.meduziVisualSequences[7] == 10, "invalid leaves watermark " + variant);
                plugin.TickMeduziVisuals();
                plugin.CheckVisual(7, true, "pending survives invalid " + variant);
            }
        }
        private static void PendingExpiryAndReset()
        {
            Time.unscaledTime = 10f;
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
            plugin.HandleMeduziVisual(Packet(7, 10, true));
            Time.unscaledTime = 15f;
            plugin.TickMeduziVisuals();
            Check(plugin.meduziPendingVisuals.Count == 1, "existing ttl inclusive");
            Time.unscaledTime = 15.1f;
            plugin.TickMeduziVisuals();
            Check(plugin.meduziPendingVisuals.Count == 0, "existing ttl expiry");
            plugin.HandleMeduziVisual(Packet(7, 11, false));
            plugin.clientMeduziStoneWaves.Add(new ClientMeduziStoneWave { duration = 1f, remaining = 1f });
            plugin.meduziCorpseOwners.Add(new MeduziDeathController(), 7);
            plugin.meduziCorpseOutbound.Enqueue(7);
            plugin.meduziCorpseTerminals.Add(7);
            plugin.ClearMeduziVisuals();
            Check(plugin.meduziPendingVisuals.Count == 0 && plugin.meduziVisualSequences.Count == 0, "clear resets pending and ordering");
            Check(plugin.clientMeduziStoneWaves.Count == 0 && plugin.meduziCorpseOwners.Count == 0
                && plugin.meduziCorpseOutbound.Count == 0 && plugin.meduziCorpseTerminals.Count == 0,
                "clear resets real stone waves and corpse state");
            plugin.Bind(7);
            plugin.HandleMeduziVisual(Packet(7, 1, true));
            plugin.TickMeduziVisuals();
            plugin.CheckVisual(7, true, "new world low sequence");
        }
        private static void BodyPendingPreservesBodyEnd()
        {
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
            plugin.HandleMeduziBodyAnimation(7, MeduziPresentationWire.BodyEnd, 0, 0f, 100u);
            for (uint key = 1u; key <= 31u; key++)
                plugin.HandleMeduziBodyAnimation(7, MeduziPresentationWire.BodyFinished, 0, 0f, key);
            List<MeduziBodyCommand> pending = plugin.meduziPendingBody[7];
            Check(pending.Count == MeduziPendingBodyMax, "body pending filled to max");
            plugin.HandleMeduziBodyAnimation(7, MeduziPresentationWire.BodyFinished, 0, 0f, 32u);
            Check(pending.Count == MeduziPendingBodyMax, "body pending bounded after overflow");
            Check(pending[0].kind == MeduziPresentationWire.BodyEnd && pending[0].key == 100u,
                "oldest BodyEnd retained when queue overflows");
            Check(pending[1].kind == MeduziPresentationWire.BodyFinished && pending[1].key == 2u,
                "oldest non-BodyEnd dropped on overflow");
            Check(pending[pending.Count - 1].kind == MeduziPresentationWire.BodyFinished
                && pending[pending.Count - 1].key == 32u,
                "new command appended after eviction");
            bool droppedPresent = false;
            bool bodyEndPresent = false;
            for (int i = 0; i < pending.Count; i++)
            {
                if (pending[i].kind == MeduziPresentationWire.BodyFinished && pending[i].key == 1u) droppedPresent = true;
                if (pending[i].kind == MeduziPresentationWire.BodyEnd && pending[i].key == 100u) bodyEndPresent = true;
            }
            Check(!droppedPresent && bodyEndPresent, "evicted slot is non-BodyEnd and BodyEnd remains");

            plugin.HandleMeduziBodyAnimation(8, MeduziPresentationWire.BodyFacing, 1, 90f, 0u);
            plugin.HandleMeduziBodyAnimation(8, MeduziPresentationWire.BodyEnd, 0, 0f, 200u);
            for (uint key = 10u; key < 40u; key++)
                plugin.HandleMeduziBodyAnimation(8, MeduziPresentationWire.BodyCancelled, 0, 0f, key);
            List<MeduziBodyCommand> mid = plugin.meduziPendingBody[8];
            plugin.HandleMeduziBodyAnimation(8, MeduziPresentationWire.BodyFinished, 0, 0f, 40u);
            plugin.HandleMeduziBodyAnimation(8, MeduziPresentationWire.BodyFinished, 0, 0f, 41u);
            Check(mid.Count == MeduziPendingBodyMax, "mid BodyEnd queue bounded");
            Check(mid[0].kind == MeduziPresentationWire.BodyEnd && mid[0].key == 200u,
                "BodyEnd survives after preceding non-BodyEnd evicted");
            Check(mid[1].kind == MeduziPresentationWire.BodyCancelled && mid[1].key == 11u,
                "subsequent overflow skips BodyEnd and drops next non-BodyEnd");
            Check(mid[mid.Count - 1].kind == MeduziPresentationWire.BodyFinished && mid[mid.Count - 1].key == 41u,
                "latest command appended in mid BodyEnd case");
        }
        private static void BodyPendingAllBodyEndDropsOldest()
        {
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
            for (uint key = 1u; key <= 32u; key++)
                plugin.HandleMeduziBodyAnimation(9, MeduziPresentationWire.BodyEnd, 0, 0f, key);
            List<MeduziBodyCommand> pending = plugin.meduziPendingBody[9];
            Check(pending.Count == MeduziPendingBodyMax, "all BodyEnd queue filled to max");
            plugin.HandleMeduziBodyAnimation(9, MeduziPresentationWire.BodyEnd, 0, 0f, 33u);
            Check(pending.Count == MeduziPendingBodyMax, "all BodyEnd queue bounded after BodyEnd push");
            Check(pending[0].kind == MeduziPresentationWire.BodyEnd && pending[0].key == 2u,
                "all BodyEnd drops oldest BodyEnd");
            Check(pending[pending.Count - 1].kind == MeduziPresentationWire.BodyEnd && pending[pending.Count - 1].key == 33u,
                "all BodyEnd appends newest BodyEnd");
            plugin.HandleMeduziBodyAnimation(9, MeduziPresentationWire.BodyFinished, 0, 0f, 34u);
            Check(pending.Count == MeduziPendingBodyMax, "all BodyEnd queue bounded after non-BodyEnd push");
            Check(pending[0].kind == MeduziPresentationWire.BodyEnd && pending[0].key == 3u,
                "all BodyEnd falls back to oldest when pushing non-BodyEnd");
            Check(pending[pending.Count - 1].kind == MeduziPresentationWire.BodyFinished && pending[pending.Count - 1].key == 34u,
                "non-BodyEnd appended after all-BodyEnd fallback eviction");
        }
        public static int Main()
        {
            LiveSupersedesPending(true, 10, 11);
            LiveSupersedesPending(false, 10, 11);
            LiveSupersedesPending(true, uint.MaxValue, 1);
            DeferredLatestWins();
            DifferentEntities();
            InvalidStateDoesNotConsume();
            PendingExpiryAndReset();
            BodyPendingPreservesBodyEnd();
            BodyPendingAllBodyEndDropsOldest();
            Console.WriteLine("Meduzi visual pending: " + checks + " checks, " + failures + " failures");
            return failures == 0 ? 0 : 1;
        }
    }
}
