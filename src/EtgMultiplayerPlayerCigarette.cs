using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private const byte MsgPlayerCigaretteState = PlayerCigaretteWire.StateMessage;
        private const byte MsgPlayerCigaretteEvent = PlayerCigaretteWire.EventMessage;

        internal sealed class CigaretteSource
        {
            internal uint Instance;
            internal GameObject Root;
            internal ParticleSystem Smoke;
            internal ushort Previous;
            internal bool Sent, HadParticles;
            internal PlayerCigaretteWire.Frame LastSent;
        }

        private sealed class CigaretteView
        {
            internal readonly PlayerCigaretteWire.Assembly State = new PlayerCigaretteWire.Assembly();
            internal readonly PlayerCigaretteWire.Assembly Events = new PlayerCigaretteWire.Assembly();
            internal PlayerCigaretteVisual Visual;
            internal uint Binding, Applied;
        }

        private readonly List<CigaretteSource> cigaretteSources = new List<CigaretteSource>();
        private readonly Dictionary<ulong, CigaretteView> cigaretteViews = new Dictionary<ulong, CigaretteView>();
        private uint cigaretteInstance, cigaretteSequence;
        private float cigaretteNextSample;
        private ParticleSystem.Particle[] cigaretteParticleScratch;
        private static readonly PlayerCigaretteWire.Particle[] EmptyCigaretteParticles = new PlayerCigaretteWire.Particle[0];

        private void InstallPlayerCigaretteHooks(Harmony harmony)
        {
            harmony.Patch(AccessTools.Method(typeof(SpawnObjectPlayerItem), "DoSpawn"),
                postfix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "PlayerCigaretteSpawnPostfix"));
        }

        public static void PlayerCigaretteSpawnPostfix(SpawnObjectPlayerItem __instance, PlayerController user)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || user != GameManager.Instance.PrimaryPlayer
                || __instance.PickupObjectId != PlayerCigaretteWire.ItemId || !__instance.IsCigarettes) return;
            GameObject root = __instance.spawnedPlayerObject;
            if (root == null) return;
            CigaretteItem cigarette = root.GetComponent<CigaretteItem>();
            if (cigarette == null || cigarette.smokeSystem == null) return;
            ParticleSystem smoke = cigarette.smokeSystem.GetComponent<ParticleSystem>();
            if (smoke == null) return;
            var source = new CigaretteSource { Instance = ++plugin.cigaretteInstance, Root = root, Smoke = smoke };
            PlayerCigarettePoolReference reference = smoke.GetComponent<PlayerCigarettePoolReference>();
            if (reference == null) reference = smoke.gameObject.AddComponent<PlayerCigarettePoolReference>();
            reference.Source = source;
            plugin.cigaretteSources.Add(source);
            plugin.cigaretteNextSample = 0f;
        }

        private PlayerCigaretteWire.Frame CapturePlayerCigarette(CigaretteSource source)
        {
            var frame = new PlayerCigaretteWire.Frame { Slot = IsClient ? mySlot : (byte)0, Instance = source.Instance,
                Sequence = ++cigaretteSequence, SourceTick = unchecked((uint)Environment.TickCount) };
            if (source.Root != null)
            {
                tk2dSprite sprite = source.Root.GetComponent<tk2dSprite>();
                tk2dSpriteAnimator animator = source.Root.GetComponent<tk2dSpriteAnimator>();
                tk2dSpriteAnimationClip clip = animator.CurrentClip;
                frame.Flags = (ushort)(PlayerCigaretteWire.RootAlive
                    | (source.Root.activeInHierarchy && sprite.renderer.enabled ? PlayerCigaretteWire.RootVisible : 0)
                    | (animator.Playing ? PlayerCigaretteWire.Playing : 0)
                    | (sprite.FlipX ? PlayerCigaretteWire.FlipX : 0) | (sprite.FlipY ? PlayerCigaretteWire.FlipY : 0)
                    | (sprite.IsPerpendicular ? PlayerCigaretteWire.Perpendicular : 0));
                frame.Root = CaptureCigarettePose(source.Root.transform);
                frame.RootLayer = (byte)source.Root.layer;
                frame.RootSortingLayer = sprite.renderer.sortingLayerID; frame.RootSortingOrder = sprite.renderer.sortingOrder;
                frame.Sprite = (ushort)sprite.spriteId; frame.SpriteScale = sprite.scale;
                frame.Color = sprite.color; frame.Height = sprite.HeightOffGround;
                frame.Clip = clip == null ? ushort.MaxValue : (ushort)animator.GetClipIdByName(clip.name);
                frame.AnimationFrame = clip == null ? (ushort)0 : (ushort)animator.CurrentFrame;
                Material material = sprite.renderer != null ? sprite.renderer.sharedMaterial : null;
                Material[] materials = sprite.Collection != null && sprite.Collection.inst != null
                    ? sprite.Collection.inst.materialInsts : null;
                int materialIndex = materials != null && material != null ? Array.IndexOf(materials, material) : -1;
                if (materialIndex < 0 && materials != null && material != null)
                {
                    Texture targetTex = material.mainTexture;
                    for (int m = 0; m < materials.Length; m++)
                        if (materials[m] != null && materials[m].mainTexture == targetTex) { materialIndex = m; break; }
                }
                frame.Material = materialIndex < 0 ? (ushort)0 : (ushort)materialIndex;
                if (material != null)
                {
                    frame.RenderQueue = material.renderQueue;
                    frame.TextureScale = material.mainTextureScale; frame.TextureOffset = material.mainTextureOffset;
                    if (material.shader != null && material.shader.name == PlayerCigaretteWire.PitfallShader)
                    {
                        frame.Flags |= PlayerCigaretteWire.Pitfall;
                        frame.OverrideColor = material.GetColor("_OverrideColor");
                    }
                }
            }
            ParticleSystem smoke = source.Smoke;
            if (smoke != null)
            {
                ParticleSystemRenderer renderer = smoke.GetComponent<ParticleSystemRenderer>();
                frame.Flags |= (ushort)(PlayerCigaretteWire.SmokeAlive
                    | (smoke.gameObject.activeInHierarchy && renderer.enabled ? PlayerCigaretteWire.SmokeVisible : 0)
                    | (smoke.emission.enabled ? PlayerCigaretteWire.Emitting : 0));
                frame.Smoke = CaptureCigarettePose(smoke.transform);
                frame.SmokeLayer = (byte)smoke.gameObject.layer;
                frame.SmokeSortingLayer = renderer.sortingLayerID; frame.SmokeSortingOrder = renderer.sortingOrder;
                frame.SimulationSpace = (byte)smoke.main.simulationSpace;
                int maxParticles = Math.Max(1, smoke.main.maxParticles);
                if (cigaretteParticleScratch == null || cigaretteParticleScratch.Length < maxParticles)
                    cigaretteParticleScratch = new ParticleSystem.Particle[maxParticles];
                ParticleSystem.Particle[] particles = cigaretteParticleScratch;
                int count = smoke.GetParticles(particles);
                frame.Particles = count == 0 ? EmptyCigaretteParticles : new PlayerCigaretteWire.Particle[count];
                for (int index = 0; index < count; index++)
                {
                    ParticleSystem.Particle particle = particles[index];
                    frame.Particles[index] = new PlayerCigaretteWire.Particle { Position = particle.position,
                        Size = particle.GetCurrentSize(smoke), Rotation = particle.rotation,
                        StartLifetime = particle.startLifetime, RemainingLifetime = particle.remainingLifetime,
                        Color = particle.GetCurrentColor(smoke), Seed = particle.randomSeed };
                }
            }
            return frame;
        }

        private static PlayerCigaretteWire.Pose CaptureCigarettePose(Transform transform)
        { return new PlayerCigaretteWire.Pose { Position = transform.position, Euler = transform.eulerAngles, Scale = transform.lossyScale }; }

        private static bool SameCigaretteVector3(Vector3 a, Vector3 b)
        { return a.x == b.x && a.y == b.y && a.z == b.z; }

        private static bool SameCigaretteVector2(Vector2 a, Vector2 b)
        { return a.x == b.x && a.y == b.y; }

        private static bool SameCigarettePose(PlayerCigaretteWire.Pose a, PlayerCigaretteWire.Pose b)
        {
            return SameCigaretteVector3(a.Position, b.Position)
                && SameCigaretteVector3(a.Euler, b.Euler)
                && SameCigaretteVector3(a.Scale, b.Scale);
        }

        private static bool SameCigaretteColor32(Color32 a, Color32 b)
        { return a.r == b.r && a.g == b.g && a.b == b.b && a.a == b.a; }

        private static bool SameCigaretteColor(Color a, Color b)
        { return a.r == b.r && a.g == b.g && a.b == b.b && a.a == b.a; }

        private static bool CigaretteVisualChanged(PlayerCigaretteWire.Frame previous, PlayerCigaretteWire.Frame current)
        {
            if (previous == null) return true;
            return previous.Flags != current.Flags
                || previous.RootLayer != current.RootLayer
                || previous.SmokeLayer != current.SmokeLayer
                || previous.SimulationSpace != current.SimulationSpace
                || previous.Sprite != current.Sprite
                || previous.Clip != current.Clip
                || previous.AnimationFrame != current.AnimationFrame
                || previous.Material != current.Material
                || previous.RootSortingLayer != current.RootSortingLayer
                || previous.RootSortingOrder != current.RootSortingOrder
                || previous.SmokeSortingLayer != current.SmokeSortingLayer
                || previous.SmokeSortingOrder != current.SmokeSortingOrder
                || previous.RenderQueue != current.RenderQueue
                || previous.Height != current.Height
                || !SameCigarettePose(previous.Root, current.Root)
                || !SameCigarettePose(previous.Smoke, current.Smoke)
                || !SameCigaretteVector3(previous.SpriteScale, current.SpriteScale)
                || !SameCigaretteVector2(previous.TextureScale, current.TextureScale)
                || !SameCigaretteVector2(previous.TextureOffset, current.TextureOffset)
                || !SameCigaretteColor32(previous.Color, current.Color)
                || !SameCigaretteColor(previous.OverrideColor, current.OverrideColor);
        }

        private void TickPlayerCigarette()
        {
            if (!sessionStarted || GameManager.Instance.IsLoadingLevel) { ClearPlayerCigarette(); return; }
            if (!LocalVitalsReady() || Time.unscaledTime < cigaretteNextSample) return;
            cigaretteNextSample = Time.unscaledTime + ProjectileSnapshotInterval;
            for (int index = cigaretteSources.Count - 1; index >= 0; index--)
            {
                CigaretteSource source = cigaretteSources[index];
                PlayerCigaretteWire.Frame frame = CapturePlayerCigarette(source);
                ushort lifecycle = (ushort)(frame.Flags & PlayerCigaretteWire.Lifecycle);
                bool changed = !source.Sent || source.Previous != lifecycle;
                bool hasParticles = frame.Particles != null && frame.Particles.Length > 0;
                bool clearedParticles = source.HadParticles && !hasParticles;
                bool visualChanged = CigaretteVisualChanged(source.LastSent, frame);
                if (changed || hasParticles || clearedParticles || visualChanged)
                {
                    foreach (byte[] packet in PlayerCigaretteWire.Encode(frame, ProtocolRevision, changed))
                        if (IsClient) SendWorldPacket(packet, manualPeer); else BroadcastWorldPacket(packet);
                    frame.Particles = EmptyCigaretteParticles;
                    source.LastSent = frame;
                }
                source.Previous = lifecycle; source.Sent = true; source.HadParticles = hasParticles;
                if ((lifecycle & (PlayerCigaretteWire.RootAlive | PlayerCigaretteWire.SmokeAlive)) == 0) cigaretteSources.RemoveAt(index);
            }
        }

        private void HandlePlayerCigaretteUplink(byte[] packet, Peer connection)
        {
            if (packet[5] != connection.assignedSlot || currentEnvelopeBinding != connection.originBinding) return;
            ReceivePlayerCigarette(packet);
            byte[] wrapped = WrapPoseForOrigin(packet, (ushort)hostFloorCounter, connection.originBinding);
            foreach (Peer recipient in peers.Values)
                if (recipient != connection && recipient.assignedSlot > 0) SendTo(wrapped, recipient.handle);
        }

        private void ReceivePlayerCigarette(byte[] packet)
        {
            int slot = packet[5];
            Peer owner = PlayerShotPeer(slot);
            if (slot == (IsClient ? mySlot : 0) || owner == null || owner.originBinding != currentEnvelopeBinding) return;
            ulong key = ((ulong)slot << 32) | BitConverter.ToUInt32(packet, 8);
            CigaretteView view;
            if (!cigaretteViews.TryGetValue(key, out view) || view.Binding != currentEnvelopeBinding)
            {
                SpawnObjectPlayerItem item = PickupObjectDatabase.GetById(PlayerCigaretteWire.ItemId) as SpawnObjectPlayerItem;
                if (item == null || !item.IsCigarettes || item.objectToSpawn == null
                    || item.objectToSpawn.GetComponent<CigaretteItem>() == null) return;
                if (view != null) view.Visual.Clear();
                view = new CigaretteView { Visual = new PlayerCigaretteVisual(item.objectToSpawn), Binding = currentEnvelopeBinding };
                cigaretteViews[key] = view;
            }
            PlayerCigaretteWire.Frame frame = (packet[4] == PlayerCigaretteWire.EventMessage ? view.Events : view.State).Add(packet);
            if (frame != null && (view.Applied == 0 || unchecked((int)(frame.Sequence - view.Applied)) > 0))
            {
                view.Visual.Apply(frame);
                view.Applied = frame.Sequence;
            }
        }

        private void ClearPlayerCigaretteSlot(int slot)
        {
            var remove = new List<ulong>();
            foreach (var pair in cigaretteViews)
                if ((int)(pair.Key >> 32) == slot) { pair.Value.Visual.Clear(); remove.Add(pair.Key); }
            foreach (ulong key in remove) cigaretteViews.Remove(key);
        }

        private void ClearPlayerCigarette()
        {
            foreach (CigaretteView view in cigaretteViews.Values) view.Visual.Clear();
            cigaretteViews.Clear(); cigaretteSources.Clear();
            cigaretteNextSample = 0f;
        }
    }
}
