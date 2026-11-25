using System;
using System.Collections.Generic;
using UnityEngine;

// #646 源绑定模型，非 Unity / shader 像素验收。
// ApplyPresentation、ApplyRemoteMetalSkin、ReleasePresentation、ClearGhosts、
// PeerSlotForKey、RemoveRemotePlayer 与两份 shader 缓存字段均从产品源原样切出。
// Unity 对象、身体查找、枪/轮廓/围巾和网络身份清理是本套件之外的窄边界。
namespace UnityEngine
{
    public sealed class Shader
    {
        public string name;
        public Shader(string value) { name = value; }
    }
    public sealed class Material { public Shader shader; }
    public sealed class Renderer { public bool enabled; public Material material; }
    public class Object
    {
        public bool destroyed;
        public static void Destroy(Object value) { if (value != null) value.destroyed = true; }
    }
    public sealed class GameObject : Object { public tk2dBaseSprite body; }
    public struct Color
    {
        private float r, g, b, a;
        public Color(float r, float g, float b, float a) { this.r = r; this.g = g; this.b = b; this.a = a; }
        public static Color white { get { return new Color(1, 1, 1, 1); } }
        public static bool operator ==(Color x, Color y) { return x.r == y.r && x.g == y.g && x.b == y.b && x.a == y.a; }
        public static bool operator !=(Color x, Color y) { return !(x == y); }
        public override bool Equals(object value) { return value is Color && this == (Color)value; }
        public override int GetHashCode() { return r.GetHashCode(); }
    }
}
public sealed class tk2dBaseSprite { public Renderer renderer; public Color color; }
public static class ShaderCache { public static Shader Acquire(string name) { return new Shader(name); } }
namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private void RemoveDoctorParticipant(int slot) { }
        private sealed class Peer { public int assignedSlot; public bool remoteMetalSkin; }
        private sealed class RemotePresentation { }
        private readonly Dictionary<int, Peer> remotePlayers = new Dictionary<int, Peer>();
        private readonly Dictionary<int, uint> playerItemPoofSeen = new Dictionary<int, uint>();
        private readonly Dictionary<int, uint> kickableKickAudioSeen = new Dictionary<int, uint>();
        private readonly Dictionary<int, GameObject> ghosts = new Dictionary<int, GameObject>();
        private readonly Dictionary<int, byte> ghostIdentity = new Dictionary<int, byte>();
        private readonly Dictionary<int, object> ghostBodies = new Dictionary<int, object>();
        private readonly Dictionary<int, object> ghostCostumes = new Dictionary<int, object>();
        private readonly Dictionary<int, RemotePresentation> remotePresentations = new Dictionary<int, RemotePresentation>();
        private readonly Dictionary<int, double> lastFlashDamage = new Dictionary<int, double>();
        private readonly Dictionary<int, float> hideSince = new Dictionary<int, float>();
        private long metalSkinApplied, metalSkinRestored, metalSkinMissing;
        private long presentationDownedGreyFrames, presentationDownedGunHidden;
        private tk2dBaseSprite BodySpriteFor(int slot, GameObject ghost) { return ghost.body; }
        private void SetRemoteOutlineVisible(int slot, bool visible) { }
        private bool SetRemoteGunVisible(Peer peer, GameObject ghost, bool visible) { return false; }
        private void ReleaseRemoteOutline(int slot, string reason, bool force) { }
        private void ApplyScarfVisibility(int slot, bool visible) { }
        private void ReleaseScarfMesh(int slot) { }
        private void ReleasePlayerCosmicBody(int slot) { }
        private void ReleaseAllScarfMesh() { }
        private void DisposeAllRemoteGunVisuals(string reason) { }
        private void ReleaseMinimapMarkers() { }
        private void RetireRemoteIdentity(int slot, Peer peer) { }
        private void InvalidatePingSlot(int slot) { }
        private void RemoveRemoteTarget(int slot) { }
        private void RetirePlayerShotPeer(Peer peer) { }

        private static int checks, failures;
        private static void Check(bool value, string label)
        {
            checks++;
            Console.WriteLine((value ? "PASS " : "FAIL ") + label);
            if (!value) failures++;
        }
        private static GameObject Body(string shader)
        {
            return new GameObject { body = new tk2dBaseSprite {
                renderer = new Renderer { material = new Material { shader = new Shader(shader) } } } };
        }
        private void Apply(int slot, GameObject body, bool active)
        {
            Peer peer;
            if (!remotePlayers.TryGetValue(slot, out peer))
            {
                peer = new Peer { assignedSlot = slot };
                remotePlayers[slot] = peer;
            }
            peer.remoteMetalSkin = active;
            ghosts[slot] = body;
            ApplyPresentation(slot, body, peer, new RemotePresentation(), true, false, false, true);
        }
        private static Shader ShaderOf(GameObject body) { return body.body.renderer.material.shader; }
        public static int Main()
        {
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
            GameObject first = Body("original-first-body");
            Shader firstOriginal = ShaderOf(first);
            plugin.Apply(1, first, true);
            Check(ShaderOf(first).name == MetalSkinShaderName, "normal activation");
            long before = plugin.metalSkinApplied;
            plugin.Apply(1, first, true);
            Check(plugin.metalSkinApplied == before, "unchanged active state does not apply again");
            plugin.Apply(1, first, false);
            Check(ReferenceEquals(ShaderOf(first), firstOriginal), "normal release restores the original shader");
            plugin.Apply(1, first, true);
            Check(ShaderOf(first).name == MetalSkinShaderName, "activation before retirement");
            plugin.ReleasePresentation(1);
            Check(!plugin.metalSkinOriginalShader.ContainsKey(1), "retirement removes original shader cache");
            Check(!plugin.metalSkinLast.ContainsKey(1), "retirement removes last active cache");
            GameObject replacement = Body("original-replacement-body");
            Shader replacementOriginal = ShaderOf(replacement);
            plugin.Apply(1, replacement, true);
            Check(ShaderOf(replacement).name == MetalSkinShaderName, "same-slot replacement while source remains active");
            plugin.Apply(1, replacement, false);
            Check(ReferenceEquals(ShaderOf(replacement), replacementOriginal), "replacement restores its own shader");

            plugin.Apply(1, replacement, true);
            GameObject other = Body("other-body");
            plugin.Apply(2, other, true);
            plugin.RemoveRemotePlayer(1);
            Check(replacement.destroyed, "peer removal destroys the old body");
            Check(!plugin.metalSkinLast.ContainsKey(1) && !plugin.metalSkinOriginalShader.ContainsKey(1),
                "actual peer removal retires both shader caches");
            Check(plugin.metalSkinLast.ContainsKey(2) && plugin.metalSkinOriginalShader.ContainsKey(2),
                "peer removal preserves the other slot caches");
            GameObject rejoined = Body("rejoined-body");
            Shader rejoinedOriginal = ShaderOf(rejoined);
            plugin.Apply(1, rejoined, true);
            Check(ShaderOf(rejoined).name == MetalSkinShaderName, "same-slot rejoin accepts the still-active source");
            plugin.Apply(1, rejoined, false);
            Check(ReferenceEquals(ShaderOf(rejoined), rejoinedOriginal), "rejoined body restores its own shader");

            plugin.Apply(1, rejoined, true);
            // 实际会话停止路径先清 remotePlayers，再调 ClearGhosts；PeerSlotForKey 此时返回 -1。
            plugin.remotePlayers.Clear();
            plugin.ClearGhosts();
            Check(rejoined.destroyed && other.destroyed && plugin.ghosts.Count == 0, "session cleanup destroys all ghost bodies");
            Check(plugin.metalSkinLast.Count == 0, "session cleanup clears last-state cache after players disappear");
            Check(plugin.metalSkinOriginalShader.Count == 0, "session cleanup clears original shaders after players disappear");
            GameObject newSession = Body("new-session-body");
            Shader newSessionOriginal = ShaderOf(newSession);
            plugin.Apply(1, newSession, true);
            Check(ShaderOf(newSession).name == MetalSkinShaderName, "new session applies an already-active source");
            plugin.Apply(1, newSession, false);
            Check(ReferenceEquals(ShaderOf(newSession), newSessionOriginal), "new session never restores an old body shader");

            Console.WriteLine("METAL-SKIN-LIFECYCLE MODEL checks=" + checks + " failures=" + failures + " nativeUnityExecution=false");
            return failures == 0 ? 0 : 1;
        }
    }
}
