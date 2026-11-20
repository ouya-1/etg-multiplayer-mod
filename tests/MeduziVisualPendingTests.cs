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
            plugin.ClearMeduziVisuals();
            Check(plugin.meduziPendingVisuals.Count == 0 && plugin.meduziVisualSequences.Count == 0, "clear resets pending and ordering");
            plugin.Bind(7);
            plugin.HandleMeduziVisual(Packet(7, 1, true));
            plugin.TickMeduziVisuals();
            plugin.CheckVisual(7, true, "new world low sequence");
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
            Console.WriteLine("Meduzi visual pending: " + checks + " checks, " + failures + " failures");
            return failures == 0 ? 0 : 1;
        }
    }
}
