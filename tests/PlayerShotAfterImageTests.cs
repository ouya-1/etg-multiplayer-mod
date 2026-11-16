using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private class Peer { }
        private struct PeerHandle { }
        private class NetworkProjectile
        {
            public uint id, sourceMillis;
            public int owner;
            public Vector3 position;
            public Vector2 scale;
            public float lastPacket = 10f, angle;
            public ushort spriteId = 323;
            public byte flags = 9;
        }
        private struct ProjectileMotionHistory
        {
            public const float Delay = 0.1f;
            public int Count;
            public float NewestTime;
            public float RecentSpeed() { return 0; }
            public bool TrySample(float time, out float sampleX, out float sampleY, out float sampleZ)
            { sampleX = sampleY = sampleZ = 0; return false; }
        }
        private struct SourceSampleClock
        {
            public const byte ModeExtrap = 1, ModeHold = 2;
            public float DisplayTime;
            public void Advance(float time, float delta) { }
            public byte SampleTarget(ProjectileMotionHistory motion, out float sampleX, out float sampleY, out float sampleZ)
            { sampleX = sampleY = sampleZ = 0; return 0; }
            public void ClampCorrection(ref float positionX, ref float positionY, float previousX, float previousY, float speed, float delta) { }
        }
        private struct LinearShotModel
        { public void EvalForward(float forward, out float sampleX, out float sampleY, out float sampleZ) { sampleX = sampleY = sampleZ = 0; } }
        private struct Offset { public void Reset() { } }
        private static class SourceClock { public static bool Legacy = true; }
        private static class PlayerShotModel { public static bool Legacy = true; }
        private const float PlayerShotModelExtrapolationLimit = 0.35f;
        private static bool replicaJumpCap;
        private readonly Dictionary<ulong, PlayerShot> teammateShots = new Dictionary<ulong, PlayerShot>();
        private readonly Dictionary<int, PlayerShotOwnerLease> playerShotOwners = new Dictionary<int, PlayerShotOwnerLease>();
        private readonly Dictionary<Projectile, PlayerShot> localPlayerShots = new Dictionary<Projectile, PlayerShot>();
        private readonly List<PlayerShot> pendingPlayerShotReplays = new List<PlayerShot>();
        private readonly HashSet<ulong> endedTeammateShots = new HashSet<ulong>();
        private readonly Dictionary<uint, float> pendingPlayerShotEnds = new Dictionary<uint, float>();
        private readonly HashSet<uint> loggedEndedLatchIds = new HashSet<uint>();
        private readonly float[] lastCasingTime = new float[4];
        private readonly Vector2[] lastCasingPosition = new Vector2[4];
        private readonly Offset[] playerShotSourceOffset = new Offset[4];
        private object playerShotLifetime = new object();
        private PlayerShotOwnerLease localPlayerShotOwner;
        private long teammateShotsCreated, teammateShotsEnded, playerShotModelExtrapFrames, playerShotModelHoldFrames, shotDropLogSuppressed;
        private int shotEndArrivalLogs, teammateTrailZoneLogs, trailTicks;
        private float playerShotTimer;
        private Projectile prefab;
        private bool PlayerShotOwnerCurrent(PlayerShotOwnerLease lease)
        { PlayerShotOwnerLease current; return playerShotOwners.TryGetValue(lease.slot, out current) && ReferenceEquals(current, lease); }
        private bool PlayerShotRenderCurrent(ulong key, PlayerShot shot)
        { PlayerShot current; return teammateShots.TryGetValue(key, out current) && ReferenceEquals(current, shot) && PlayerShotOwnerCurrent(shot.ownerLease); }
        private Projectile ResolvePlayerShotPrefab(NetworkProjectile frame) { return prefab; }
        private static tk2dBaseSprite PlayerShotSprite(Projectile value) { return value.sprite; }
        private static tk2dSprite CreateRocketSprite(tk2dBaseSprite template, string name)
        { return tk2dSprite.AddComponent(new GameObject(name), template.Collection, template.spriteId); }
        private void NotePlayerShotVisualMissing(NetworkProjectile frame, string reason) { throw new Exception(reason); }
        private void TickTeammateTrailZone(PlayerShot shot, Vector3 displayed) { trailTicks++; }
        private void ChallengeFriendlyFireVisualEnded(ulong key) { }
        private void ClearPlayerShotProduction() { }
        private void ClearChallengeFriendlyFire() { }
        private void ClearPlayerMeshState() { }
        private void RetirePlayerMeshes(int slot) { }
        private void SourceClockCountMode(byte mode) { }
        private void SourceClockTraceRecord(byte channel, int slot, uint id, uint millis, float received, float displayed, byte mode, byte flags) { }
        private static int checks, failures;
        private static void Check(bool value, string name)
        { checks++; if (!value) failures++; Console.WriteLine((value ? "PASS " : "FAIL ") + name); }
        private static bool Near(float left, float right) { return Math.Abs(left - right) < 0.0001f; }

        private PlayerShot Add(bool afterImage, uint id, float initialX = 10f)
        {
            tk2dSprite template = tk2dSprite.AddComponent(new GameObject("Charge_Shot_Projectile_Big Sprite"), new tk2dSpriteCollectionData(), 323);
            if (afterImage)
            {
                AfterImageTrailController configuration = template.gameObject.AddComponent<AfterImageTrailController>();
                configuration.shadowTimeDelay = .05f; configuration.shadowLifetime = .2f;
                configuration.minTranslation = .05f; configuration.minEmission = 0; configuration.maxEmission = 200;
                configuration.targetHeight = -2; configuration.dashColor = new Color(.7401623f, 1, .6911765f, 1);
            }
            prefab = new Projectile { sprite = template };
            PlayerShotOwnerLease lease;
            if (!playerShotOwners.TryGetValue(1, out lease))
            { lease = new PlayerShotOwnerLease { slot = 1 }; playerShotOwners.Add(1, lease); }
            PlayerShot shot = new PlayerShot { ownerLease = lease, frame = new NetworkProjectile {
                id = id, owner = 1, scale = new Vector2(2, 3), position = new Vector3(initialX, 20, 0), angle = 45 }, height = 1 };
            teammateShots.Add(id, shot);
            Render(shot);
            return shot;
        }
        private void Render(PlayerShot shot) { TickTeammateShot(shot.frame.id, shot, 0, new List<Collider>()); }
        private static void Step(PlayerShotAfterImage trail, float delta)
        {
            BraveTime.DeltaTime = delta;
            if (trail != null) typeof(PlayerShotAfterImage).GetMethod("LateUpdate", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(trail, null);
        }
        private static List<tk2dSprite> Images(PlayerShotAfterImage trail)
        {
            List<tk2dSprite> result = new List<tk2dSprite>();
            if (ReferenceEquals(trail, null)) return result;
            foreach (GameObject candidate in GameObject.all)
                if (candidate != null && candidate.transform.parent == trail.transform)
                { tk2dSprite sprite = candidate.GetComponent<tk2dSprite>(); if (sprite != null) result.Add(sprite); }
            return result;
        }
        private void Advance(PlayerShot shot, float distance, float delta)
        { shot.frame.position.x += distance; Render(shot); Step(shot.afterImage, delta); }

        private static void AppearanceAndTiming()
        {
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
            PlayerShot shot = plugin.Add(true, 1);
            Check(shot.afterImage != null, "consumer created");
            if (shot.afterImage == null) return;
            PlayerShotAfterImage trail = shot.afterImage;
            plugin.Advance(shot, .01f, .05f);
            Check(Images(trail).Count == 0, "translation threshold respected");
            plugin.Advance(shot, 1, 0);
            List<tk2dSprite> images = Images(trail);
            Check(images.Count == 1, "native delay and movement produce one shadow");
            if (images.Count == 0) return;
            tk2dSprite image = images[0];
            Material material = image.renderer.sharedMaterial;
            Check(material != shot.visual.renderer.sharedMaterial && shot.visual.renderer.sharedMaterial.shader == null,
                "shadow material is independent of projectile body");
            Check(image.Collection == shot.visual.Collection && image.spriteId == 323 && image.transform.position.x == shot.visual.transform.position.x
                && image.transform.rotation.angle == 45 && image.scale.x == 2 && image.scale.y == 3 && image.IsPerpendicular
                && image.HeightOffGround == -2 && image.depthUpdates > 0, "rendered pose and native height");
            Check(material.shader.name == "Brave/Internal/HighPriestAfterImage" && Near(material.dashColor.r, .7401623f)
                && Near(material.dashColor.g, 1) && Near(material.dashColor.b, .6911765f) && Near(material.dashColor.a, 1)
                && Near(material.floats["_Opacity"], 1) && Near(material.floats["_EmissivePower"], 0), "native shader color and initial emission");
            Step(trail, .1f);
            Check(Near(material.floats["_Opacity"], .5f) && Near(material.floats["_EmissivePower"], 100), "native remaining lifetime fade");
            Step(trail, 0);
            Check(Near(material.floats["_Opacity"], .5f) && Images(trail).Count == 1, "BraveTime pause preserves shadows");
            Step(trail, .11f);
            Check(!image.renderer.enabled, "expired shadow hidden");
            shot.frame.spriteId = 324; shot.frame.angle = 90; shot.frame.scale = new Vector2(-4, 5);
            plugin.Advance(shot, 2, .05f);
            Check(Images(trail).Count == 1 && image.renderer.enabled && image.spriteId == 324 && image.scale.x == -4
                && image.transform.rotation.angle == 90 && Near(material.floats["_Opacity"], 1), "inactive shadow reused with current pose");
            plugin.DestroyTeammateShot(1);
            Step(trail, .21f); UnityEngine.Object.Flush();
            Check(trail == null && image == null && material == null, "retired objects and material released");
        }

        private static void Retirement(string mode)
        {
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
            PlayerShot shot = plugin.Add(true, 2);
            PlayerShotAfterImage trail = shot.afterImage;
            plugin.Advance(shot, 1, .05f);
            List<tk2dSprite> images = Images(trail);
            if (images.Count == 0) { Check(false, mode + " initial shadow"); return; }
            tk2dSprite image = images[0];
            Material material = image.renderer.sharedMaterial;
            tk2dSprite visual = shot.visual;
            Step(trail, .05f);
            if (mode == "end") plugin.DestroyTeammateShot(2);
            else if (mode == "owner") plugin.RetirePlayerShotOwner(1, shot.ownerLease);
            else if (mode == "clear") plugin.ClearPlayerShotState();
            else { shot.frame.lastPacket = 9; plugin.Render(shot); }
            visual.transform.position = new Vector3(100, 100, 0);
            Step(trail, .05f);
            Check(shot.visual == null && shot.afterImage == null && plugin.teammateShots.Count == 0 && Images(trail).Count == 1
                && Near(material.floats["_Opacity"], .5f), mode + " stops emission and keeps remaining fade");
            UnityEngine.Object.Flush();
            Check(image != null && image.renderer.enabled && material != null, mode + " shadow outlives body");
            Step(trail, .11f); UnityEngine.Object.Flush();
            Check(trail == null && image == null && material == null, mode + " releases remaining resources");
        }

        private static void OrdinaryAndConfiguration()
        {
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
            int ownedBefore = Material.owned.Count;
            PlayerShot plain = plugin.Add(false, 3);
            plugin.Advance(plain, 1, .1f);
            Check(plain.afterImage == null && Material.owned.Count == ownedBefore && plain.visual.spriteId == 323
                && plain.visual.transform.position.x == 11 && plugin.trailTicks == 2, "ordinary sprite and trail zone path unchanged");
            plugin.DestroyTeammateShot(3); UnityEngine.Object.Flush();
            PlayerShot shot = plugin.Add(true, 4);
            PlayerShotAfterImage original = shot.afterImage;
            if (original == null) return;
            original.Stop(); Step(original, 0); UnityEngine.Object.Flush();
            Check(original == null, "empty retired consumer released");
            AfterImageTrailController configuration = plugin.prefab.sprite.GetComponent<AfterImageTrailController>();
            configuration.enabled = false;
            Check(PlayerShotAfterImage.Create(plugin.prefab.sprite, shot.visual) == null, "disabled configuration ignored");
            configuration.enabled = true; configuration.spawnShadows = false;
            Check(PlayerShotAfterImage.Create(plugin.prefab.sprite, shot.visual) == null, "nonspawning configuration ignored");
            configuration.spawnShadows = true;
            configuration.OptionalImageShader = new Shader { name = "optional" };
            configuration.OverrideImageShader = new Shader { name = "override" };
            configuration.UseTargetLayer = true; configuration.TargetLayer = "VFX";
            shot.afterImage = PlayerShotAfterImage.Create(plugin.prefab.sprite, shot.visual);
            plugin.Advance(shot, 1, .05f);
            List<tk2dSprite> images = Images(shot.afterImage);
            Check(images.Count == 1 && images[0].renderer.sharedMaterial.shader == configuration.OptionalImageShader
                && images[0].gameObject.layer == 17, "optional shader and target layer respected");
            PlayerShotAfterImage trail = shot.afterImage;
            UnityEngine.Object.Destroy(trail.gameObject); UnityEngine.Object.Flush();
            Check(images.Count == 1 && images[0] == null && Material.owned[Material.owned.Count - 1] == null,
                "scene teardown releases shadow materials");
            plugin.DestroyTeammateShot(4); UnityEngine.Object.Flush();
        }

        private static void ReplacementIsolation()
        {
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
            PlayerShot oldShot = plugin.Add(true, 5);
            PlayerShotAfterImage oldTrail = oldShot.afterImage;
            plugin.Advance(oldShot, 1, .05f);
            plugin.RetirePlayerShotOwner(1, oldShot.ownerLease);
            PlayerShot newShot = plugin.Add(true, 5);
            plugin.Advance(newShot, 1, .05f);
            Step(oldTrail, .21f); UnityEngine.Object.Flush();
            Check(oldTrail == null && newShot.afterImage != null && Images(newShot.afterImage).Count == 1
                && newShot.visual != null, "old owner cleanup preserves replacement shot");
            PlayerShotAfterImage replacement = newShot.afterImage;
            plugin.ClearPlayerShotState();
            Step(replacement, .21f); UnityEngine.Object.Flush();
        }

        private static void SpawnThresholds()
        {
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
            PlayerShot shot = plugin.Add(true, 6, 0f);
            PlayerShotAfterImage trail = shot.afterImage;
            plugin.Advance(shot, .06f, .025f);
            Check(Images(trail).Count == 0, "sufficient movement waits until native 50ms delay");
            Step(trail, .025f);
            Check(Images(trail).Count == 1, "native 50ms delay permits 0.06 movement");
            plugin.DestroyTeammateShot(6);
            Step(trail, .21f); UnityEngine.Object.Flush();

            shot = plugin.Add(true, 7, 0f);
            trail = shot.afterImage;
            plugin.Advance(shot, .049f, .05f);
            Check(Images(trail).Count == 0, "movement below native 0.05 threshold does not spawn");
            shot.frame.position.x = .05f;
            plugin.Render(shot); Step(trail, 0);
            Check(Images(trail).Count == 0, "movement equal to native 0.05 threshold does not spawn");
            shot.frame.position.x = .06f;
            plugin.Render(shot); Step(trail, 0);
            Check(Images(trail).Count == 1, "movement 0.06 exceeds native 0.05 threshold");
            plugin.DestroyTeammateShot(7);
            Step(trail, .21f); UnityEngine.Object.Flush();
        }

        public static int Main(string[] arguments)
        {
            bool thresholdOnly = arguments.Length > 0 && arguments[0] == "--thresholds-only";
            if (!thresholdOnly)
            {
                AppearanceAndTiming();
                Retirement("end"); Retirement("owner"); Retirement("clear"); Retirement("timeout");
                OrdinaryAndConfiguration(); ReplacementIsolation();
            }
            SpawnThresholds();
            Console.WriteLine("PLAYER-SHOT-AFTERIMAGE checks=" + checks + " failures=" + failures);
            return failures == 0 ? 0 : 1;
        }
    }
}
