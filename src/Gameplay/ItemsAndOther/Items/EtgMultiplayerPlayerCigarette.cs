using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using CigWire = EtgMultiplayer.PlayerCigaretteWire;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private const byte MsgPlayerCigaretteState = PlayerCigaretteWire.StateMessage;
        private const byte MsgPlayerCigaretteEvent = PlayerCigaretteWire.EventMessage;

        private const ushort CigaretteAlive = CigWire.RootAlive | CigWire.SmokeAlive;
        private const float CigaretteRefresh = 0.5f, CigaretteLease = 1.25f;
        private const int CigaretteReceiptsPerSlot = 64;

        internal sealed class CigaretteSource
        {
            internal uint Instance;
            internal GameObject Root;
            internal ParticleSystem Smoke;
            internal PlayerCigarettePoolReference Reference;
            internal int Count, Repeats;
            internal float RefreshAt;
            internal bool Sent, HadParticles;
            internal ParticleSystem.Particle[] Samples;
            internal CigWire.Particle[] Particles = new CigWire.Particle[0];
            internal CigWire.Frame Current = new CigWire.Frame(), LastSent = new CigWire.Frame();
        }

        // The world boundary has already validated fragment geometry. Keep separate
        // cursors: a partial newer state must not discard an in-flight event.
        private sealed class CigaretteAssembly
        {
            internal uint Sequence, SourceTick;
            internal byte[] Body;
            internal int Length;
            private ulong received;

            internal bool Add(byte[] packet, uint sequence)
            {
                uint tick = BitConverter.ToUInt32(packet, 16);
                int length = BitConverter.ToInt32(packet, 20);
                if (sequence != Sequence)
                {
                    if (Sequence != 0 && unchecked((int)(sequence - Sequence)) < 0) return false;
                    Sequence = sequence;
                    received = 0;
                }
                if (received == 0)
                {
                    SourceTick = tick;
                    Length = length;
                    if (Body == null || Body.Length < length)
                        Body = new byte[Math.Min(CigWire.MaxBodySize, Math.Max(length, Body == null ? 0 : Body.Length * 2))];
                }
                else if (SourceTick != tick || Length != length) return false;
                int chunk = BitConverter.ToUInt16(packet, 24);
                ulong bit = 1UL << chunk;
                if ((received & bit) != 0) return false;
                Buffer.BlockCopy(packet, CigWire.HeaderSize, Body, chunk * CigWire.ChunkBytes, packet.Length - CigWire.HeaderSize);
                received |= bit;
                if (received != (1UL << BitConverter.ToUInt16(packet, 26)) - 1) return false;
                received = 0;
                return true;
            }
        }

        private sealed class CigaretteView
        {
            internal readonly CigaretteAssembly State = new CigaretteAssembly(), Events = new CigaretteAssembly();
            internal readonly CigWire.Frame Frame = new CigWire.Frame();
            internal readonly PlayerCigaretteVisual Root, Trail;
            internal uint Binding, Applied;
            internal float Expires;
            internal ParticleSystem.Particle[] Particles = new ParticleSystem.Particle[0];
            internal int Count;

            internal CigaretteView(GameObject prefab)
            {
                Root = new PlayerCigaretteVisual(prefab);
                Trail = new PlayerCigaretteVisual(prefab);
            }

            private static bool Finite(byte[] data, int start, int end)
            {
                for (int i = start; i < end; i += 4)
                {
                    float value = BitConverter.ToSingle(data, i);
                    if (float.IsNaN(value) || float.IsInfinity(value)) return false;
                }
                return true;
            }

            private static Vector3 Vector(byte[] b, int i)
            { return new Vector3(BitConverter.ToSingle(b, i), BitConverter.ToSingle(b, i + 4), BitConverter.ToSingle(b, i + 8)); }

            private static CigWire.Pose Pose(byte[] b, int i)
            { return new CigWire.Pose { Position = Vector(b, i), Euler = Vector(b, i + 12), Scale = Vector(b, i + 24) }; }

            private static Color32 Tint(byte[] b, int i)
            { return new Color32(b[i], b[i + 1], b[i + 2], b[i + 3]); }

            // Same checks as PlayerCigaretteWire.ReadBody, using the valid prefix
            // rather than capacity. Decode straight into Unity's SetParticles input.
            internal bool Decode(CigaretteAssembly assembly)
            {
                byte[] b = assembly.Body;
                ushort flags = BitConverter.ToUInt16(b, 0);
                int count = BitConverter.ToUInt16(b, 120);
                if (assembly.Length != CigWire.BodySize + count * CigWire.ParticleSize || (flags & ~1023) != 0
                    || b[2] > 31 || b[3] > 31 || b[122] > 1 || b[123] != 0
                    || ((flags & CigWire.SmokeAlive) == 0 && (count != 0 || (flags & (CigWire.SmokeVisible | CigWire.Emitting)) != 0))
                    || ((flags & CigWire.RootAlive) == 0 && (flags & (CigWire.RootVisible | CigWire.Playing)) != 0)
                    || !Finite(b, 20, 72) || !Finite(b, 76, 112) || !Finite(b, 128, CigWire.BodySize)) return false;
                if (Particles.Length < count)
                    Particles = new ParticleSystem.Particle[Math.Min(CigWire.MaxParticles, Math.Max(count, Particles.Length * 2))];
                for (int i = 0; i < count; i++)
                {
                    int p = CigWire.BodySize + i * CigWire.ParticleSize;
                    if (!Finite(b, p, p + 28)) return false;
                    float size = BitConverter.ToSingle(b, p + 12), life = BitConverter.ToSingle(b, p + 20);
                    float remaining = BitConverter.ToSingle(b, p + 24);
                    if (size < 0f || life <= 0f || remaining < 0f || remaining > life) return false;
                    Particles[i] = new ParticleSystem.Particle { position = Vector(b, p), startSize = size,
                        rotation = BitConverter.ToSingle(b, p + 16), startLifetime = life, remainingLifetime = remaining,
                        startColor = Tint(b, p + 28), randomSeed = BitConverter.ToUInt32(b, p + 32) };
                }
                Count = count;
                Frame.Sequence = assembly.Sequence; Frame.SourceTick = assembly.SourceTick;
                Frame.Flags = flags; Frame.RootLayer = b[2]; Frame.SmokeLayer = b[3];
                Frame.Sprite = BitConverter.ToUInt16(b, 4); Frame.Clip = BitConverter.ToUInt16(b, 6);
                Frame.AnimationFrame = BitConverter.ToUInt16(b, 8); Frame.Material = BitConverter.ToUInt16(b, 10);
                Frame.RootSortingLayer = BitConverter.ToInt32(b, 12); Frame.RootSortingOrder = BitConverter.ToInt32(b, 16);
                Frame.Root = Pose(b, 20); Frame.SpriteScale = Vector(b, 56); Frame.Height = BitConverter.ToSingle(b, 68);
                Frame.Color = Tint(b, 72); Frame.Smoke = Pose(b, 76);
                Frame.SmokeSortingLayer = BitConverter.ToInt32(b, 112); Frame.SmokeSortingOrder = BitConverter.ToInt32(b, 116);
                Frame.SimulationSpace = b[122]; Frame.RenderQueue = BitConverter.ToInt32(b, 124);
                Frame.OverrideColor = new Color(BitConverter.ToSingle(b, 128), BitConverter.ToSingle(b, 132),
                    BitConverter.ToSingle(b, 136), BitConverter.ToSingle(b, 140));
                Frame.TextureScale = new Vector2(BitConverter.ToSingle(b, 144), BitConverter.ToSingle(b, 148));
                Frame.TextureOffset = new Vector2(BitConverter.ToSingle(b, 152), BitConverter.ToSingle(b, 156));
                return true;
            }

            internal void Apply()
            {
                // Let the original visual own sprite/material logic and cold trail
                // creation. Its normal smoke path allocates a new array every call.
                ushort flags = Frame.Flags;
                Frame.Flags = (ushort)(flags & ~(CigWire.SmokeAlive | CigWire.SmokeVisible | CigWire.Emitting));
                Root.Apply(Frame);
                Frame.Flags = flags;
                if ((flags & CigWire.SmokeAlive) == 0) { Trail.Clear(); return; }
                if (Trail.Smoke == null)
                {
                    Frame.Flags = CigWire.SmokeAlive;
                    Trail.Apply(Frame);
                    Frame.Flags = flags;
                }
                ParticleSystem smoke = Trail.Smoke;
                smoke.transform.position = Frame.Smoke.Position;
                smoke.transform.rotation = Quaternion.Euler(Frame.Smoke.Euler);
                smoke.transform.localScale = Frame.Smoke.Scale;
                var main = smoke.main;
                main.simulationSpace = (ParticleSystemSimulationSpace)Frame.SimulationSpace;
                smoke.SetParticles(Particles, Count);
                smoke.Pause(false);
                smoke.gameObject.layer = Frame.SmokeLayer;
                ParticleSystemRenderer renderer = smoke.GetComponent<ParticleSystemRenderer>();
                renderer.sortingLayerID = Frame.SmokeSortingLayer;
                renderer.sortingOrder = Frame.SmokeSortingOrder;
                renderer.enabled = (flags & CigWire.SmokeVisible) != 0;
            }

            internal void Clear() { Root.Clear(); Trail.Clear(); }
        }

        private struct CigaretteReceipt
        {
            internal uint Instance, Binding, Sequence;
            internal bool Ended;
        }

        private readonly List<CigaretteSource> cigaretteSources = new List<CigaretteSource>();
        private readonly Dictionary<ulong, CigaretteView> cigaretteViews = new Dictionary<ulong, CigaretteView>();
        private sealed class PlayerCigaretteTailState
        {
            public readonly List<ulong> cigaretteRemovals = new List<ulong>();
            public readonly int[] cigaretteReceiptNext = new int[MaxPeers + 1];
            public readonly byte[][] cigarettePackets = new byte[CigWire.ChunkBytes / 4 + 1][];
            public readonly byte[] cigaretteSplit = new byte[CigWire.ParticleSize];
            public uint cigaretteInstance, cigaretteSequence;
            public float cigaretteNextSample;
            public bool cigaretteSampling;
        }

        private readonly PlayerCigaretteTailState playerCigaretteTailState = new PlayerCigaretteTailState();
        private readonly CigaretteReceipt[] cigaretteReceipts = new CigaretteReceipt[(MaxPeers + 1) * CigaretteReceiptsPerSlot];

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
            if (++plugin.playerCigaretteTailState.cigaretteInstance == 0) ++plugin.playerCigaretteTailState.cigaretteInstance;
            var source = new CigaretteSource { Instance = plugin.playerCigaretteTailState.cigaretteInstance, Root = root, Smoke = smoke };
            PlayerCigarettePoolReference reference = smoke.GetComponent<PlayerCigarettePoolReference>();
            if (reference == null) reference = smoke.gameObject.AddComponent<PlayerCigarettePoolReference>();
            reference.Source = source;
            source.Reference = reference;
            plugin.cigaretteSources.Add(source);
            plugin.playerCigaretteTailState.cigaretteNextSample = 0f;
        }

        private PlayerCigaretteWire.Frame CapturePlayerCigarette(CigaretteSource source)
        {
            CigWire.Frame frame = source.Current;
            if (++playerCigaretteTailState.cigaretteSequence == 0) ++playerCigaretteTailState.cigaretteSequence;
            frame.Slot = IsClient ? mySlot : (byte)0; frame.Instance = source.Instance;
            frame.Sequence = playerCigaretteTailState.cigaretteSequence; frame.SourceTick = unchecked((uint)Environment.TickCount);
            frame.Flags = 0;
            frame.RenderQueue = 0; frame.OverrideColor = default(Color);
            frame.TextureScale = frame.TextureOffset = default(Vector2);
            if (source.Root == null)
            {
                frame.Root = default(CigWire.Pose); frame.RootLayer = 0;
                frame.RootSortingLayer = frame.RootSortingOrder = 0;
                frame.Sprite = frame.AnimationFrame = frame.Material = 0; frame.Clip = ushort.MaxValue;
                frame.SpriteScale = default(Vector3); frame.Color = default(Color32); frame.Height = 0;
            }
            else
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
            source.Count = 0;
            if (smoke == null)
            {
                frame.Smoke = default(CigWire.Pose); frame.SmokeLayer = frame.SimulationSpace = 0;
                frame.SmokeSortingLayer = frame.SmokeSortingOrder = 0;
            }
            else
            {
                ParticleSystemRenderer renderer = smoke.GetComponent<ParticleSystemRenderer>();
                frame.Flags |= (ushort)(PlayerCigaretteWire.SmokeAlive
                    | (smoke.gameObject.activeInHierarchy && renderer.enabled ? PlayerCigaretteWire.SmokeVisible : 0)
                    | (smoke.emission.enabled ? PlayerCigaretteWire.Emitting : 0));
                frame.Smoke = CaptureCigarettePose(smoke.transform);
                frame.SmokeLayer = (byte)smoke.gameObject.layer;
                frame.SmokeSortingLayer = renderer.sortingLayerID; frame.SmokeSortingOrder = renderer.sortingOrder;
                frame.SimulationSpace = (byte)smoke.main.simulationSpace;
                int capacity = Math.Min(CigWire.MaxParticles, Math.Max(1, smoke.main.maxParticles));
                if (source.Samples == null || source.Samples.Length < capacity)
                    source.Samples = new ParticleSystem.Particle[capacity];
                int count = source.Count = smoke.GetParticles(source.Samples);
                if (source.Particles.Length < count)
                    source.Particles = new CigWire.Particle[Math.Min(CigWire.MaxParticles, Math.Max(count, source.Particles.Length * 2))];
                for (int index = 0; index < count; index++)
                {
                    ParticleSystem.Particle particle = source.Samples[index];
                    source.Particles[index] = new PlayerCigaretteWire.Particle { Position = particle.position,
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

        private static void PutCigaretteVector(byte[] b, int i, Vector3 v)
        {
            ProjectileWire.WriteSingle(b, i, v.x);
            ProjectileWire.WriteSingle(b, i + 4, v.y);
            ProjectileWire.WriteSingle(b, i + 8, v.z);
        }

        private static void PutCigarettePose(byte[] b, int i, CigWire.Pose pose)
        {
            PutCigaretteVector(b, i, pose.Position);
            PutCigaretteVector(b, i + 12, pose.Euler);
            PutCigaretteVector(b, i + 24, pose.Scale);
        }

        private static void PutCigaretteColor(byte[] b, int i, Color32 color)
        { b[i] = color.r; b[i + 1] = color.g; b[i + 2] = color.b; b[i + 3] = color.a; }

        private static void WriteCigarettePrefix(byte[] b, CigWire.Frame f, int count)
        {
            const int h = CigWire.HeaderSize;
            ProjectileWire.WriteUInt16(b, h, f.Flags);
            b[h + 2] = f.RootLayer; b[h + 3] = f.SmokeLayer;
            ProjectileWire.WriteUInt16(b, h + 4, f.Sprite);
            ProjectileWire.WriteUInt16(b, h + 6, f.Clip);
            ProjectileWire.WriteUInt16(b, h + 8, f.AnimationFrame);
            ProjectileWire.WriteUInt16(b, h + 10, f.Material);
            ProjectileWire.WriteUInt32(b, h + 12, unchecked((uint)f.RootSortingLayer));
            ProjectileWire.WriteUInt32(b, h + 16, unchecked((uint)f.RootSortingOrder));
            PutCigarettePose(b, h + 20, f.Root);
            PutCigaretteVector(b, h + 56, f.SpriteScale);
            ProjectileWire.WriteSingle(b, h + 68, f.Height);
            PutCigaretteColor(b, h + 72, f.Color);
            PutCigarettePose(b, h + 76, f.Smoke);
            ProjectileWire.WriteUInt32(b, h + 112, unchecked((uint)f.SmokeSortingLayer));
            ProjectileWire.WriteUInt32(b, h + 116, unchecked((uint)f.SmokeSortingOrder));
            ProjectileWire.WriteUInt16(b, h + 120, (ushort)count);
            b[h + 122] = f.SimulationSpace; b[h + 123] = 0;
            ProjectileWire.WriteUInt32(b, h + 124, unchecked((uint)f.RenderQueue));
            ProjectileWire.WriteSingle(b, h + 128, f.OverrideColor.r);
            ProjectileWire.WriteSingle(b, h + 132, f.OverrideColor.g);
            ProjectileWire.WriteSingle(b, h + 136, f.OverrideColor.b);
            ProjectileWire.WriteSingle(b, h + 140, f.OverrideColor.a);
            ProjectileWire.WriteSingle(b, h + 144, f.TextureScale.x);
            ProjectileWire.WriteSingle(b, h + 148, f.TextureScale.y);
            ProjectileWire.WriteSingle(b, h + 152, f.TextureOffset.x);
            ProjectileWire.WriteSingle(b, h + 156, f.TextureOffset.y);
        }

        private static void WriteCigaretteParticle(byte[] b, int i, CigWire.Particle p)
        {
            PutCigaretteVector(b, i, p.Position);
            ProjectileWire.WriteSingle(b, i + 12, p.Size);
            ProjectileWire.WriteSingle(b, i + 16, p.Rotation);
            ProjectileWire.WriteSingle(b, i + 20, p.StartLifetime);
            ProjectileWire.WriteSingle(b, i + 24, p.RemainingLifetime);
            PutCigaretteColor(b, i + 28, p.Color);
            ProjectileWire.WriteUInt32(b, i + 32, p.Seed);
        }

        private void SendCigarette(CigaretteSource source, bool lifecycle)
        {
            CigWire.Frame frame = source.Current;
            int length = CigWire.BodySize + source.Count * CigWire.ParticleSize;
            int chunks = (length + CigWire.ChunkBytes - 1) / CigWire.ChunkBytes;
            int particle = 0, carry = 0;
            for (int chunk = 0; chunk < chunks; chunk++)
            {
                // Both body and chunk sizes are multiples of four. World send
                // consumes or copies the exact packet before the next write.
                int bytes = Math.Min(CigWire.ChunkBytes, length - chunk * CigWire.ChunkBytes);
                byte[] packet = playerCigaretteTailState.cigarettePackets[bytes / 4];
                if (packet == null) packet = playerCigaretteTailState.cigarettePackets[bytes / 4] = new byte[CigWire.HeaderSize + bytes];
                ProjectileWire.WriteUInt32(packet, 0, WireProtocol.Magic);
                packet[4] = lifecycle ? MsgPlayerCigaretteEvent : MsgPlayerCigaretteState;
                packet[5] = frame.Slot; packet[6] = ProtocolRevision; packet[7] = 0;
                ProjectileWire.WriteUInt32(packet, 8, frame.Instance);
                ProjectileWire.WriteUInt32(packet, 12, frame.Sequence);
                ProjectileWire.WriteUInt32(packet, 16, frame.SourceTick);
                ProjectileWire.WriteUInt32(packet, 20, (uint)length);
                ProjectileWire.WriteUInt16(packet, 24, (ushort)chunk);
                ProjectileWire.WriteUInt16(packet, 26, (ushort)chunks);
                int pos = CigWire.HeaderSize;
                if (chunk == 0)
                {
                    WriteCigarettePrefix(packet, frame, source.Count);
                    pos += CigWire.BodySize;
                }
                if (carry != 0)
                {
                    Buffer.BlockCopy(playerCigaretteTailState.cigaretteSplit, CigWire.ParticleSize - carry, packet, pos, carry);
                    pos += carry;
                    carry = 0;
                }
                while (pos + CigWire.ParticleSize <= packet.Length)
                {
                    WriteCigaretteParticle(packet, pos, source.Particles[particle++]);
                    pos += CigWire.ParticleSize;
                }
                if (pos < packet.Length)
                {
                    // Only the one particle straddling a fragment needs staging.
                    WriteCigaretteParticle(playerCigaretteTailState.cigaretteSplit, 0, source.Particles[particle++]);
                    Buffer.BlockCopy(playerCigaretteTailState.cigaretteSplit, 0, packet, pos, packet.Length - pos);
                    carry = CigWire.ParticleSize - (packet.Length - pos);
                }
                if (IsClient) SendWorldPacket(packet, manualPeer); else BroadcastWorldPacket(packet);
            }
        }

        private void TickPlayerCigarette()
        {
            if (!sessionStarted || GameManager.Instance.IsLoadingLevel) { ClearPlayerCigarette(); return; }
            float now = Time.unscaledTime;
            foreach (var pair in cigaretteViews)
                if (now >= pair.Value.Expires) playerCigaretteTailState.cigaretteRemovals.Add(pair.Key);
            foreach (ulong key in playerCigaretteTailState.cigaretteRemovals) RetireCigarette(key, cigaretteViews[key], false);
            playerCigaretteTailState.cigaretteRemovals.Clear();

            if (playerCigaretteTailState.cigaretteSampling || now < playerCigaretteTailState.cigaretteNextSample || !LocalVitalsReady()) return;
            playerCigaretteTailState.cigaretteNextSample = now + ProjectileSnapshotInterval;
            playerCigaretteTailState.cigaretteSampling = true;
            try
            {
                for (int index = cigaretteSources.Count - 1; index >= 0; index--)
                {
                    CigaretteSource source = cigaretteSources[index];
                    CigWire.Frame frame = CapturePlayerCigarette(source);
                    bool changed = !source.Sent || ((source.LastSent.Flags ^ frame.Flags) & CigWire.Lifecycle) != 0;
                    bool ended = (frame.Flags & CigaretteAlive) == 0;
                    bool active = source.Count != 0;
                    if (active) source.Repeats = 0;
                    else if (source.HadParticles || (ended && changed)) source.Repeats = 3;
                    if (changed || active || source.Repeats > 0 || now >= source.RefreshAt || CigaretteVisualChanged(source.LastSent, frame))
                    {
                        SendCigarette(source, changed || ended);
                        if (source.Repeats > 0) source.Repeats--;
                        source.RefreshAt = now + CigaretteRefresh;
                        source.Current = source.LastSent;
                        source.LastSent = frame;
                        source.Sent = true;
                    }
                    source.HadParticles = active;
                    if (ended && source.Repeats == 0)
                    {
                        ReleaseCigaretteSource(source);
                        cigaretteSources.RemoveAt(index);
                    }
                }
            }
            finally { playerCigaretteTailState.cigaretteSampling = false; }
        }

        private void HandlePlayerCigaretteUplink(byte[] packet, Peer connection)
        {
            if (packet[5] != connection.assignedSlot || currentEnvelopeBinding != connection.originBinding) return;
            ReceivePlayerCigarette(packet);
            RelayWrappedPoseForOrigin(packet, (ushort)hostFloorCounter, connection);
        }

        private void ReceivePlayerCigarette(byte[] packet)
        {
            int slot = packet[5];
            Peer owner = PlayerShotPeer(slot);
            if (slot == (IsClient ? mySlot : 0) || owner == null || owner.originBinding != currentEnvelopeBinding) return;
            uint instance = BitConverter.ToUInt32(packet, 8), sequence = BitConverter.ToUInt32(packet, 12);
            ulong key = ((ulong)slot << 32) | instance;
            CigaretteView view;
            if (!cigaretteViews.TryGetValue(key, out view) || view.Binding != currentEnvelopeBinding)
            {
                if (view != null) { view.Clear(); cigaretteViews.Remove(key); }
                int first = slot * CigaretteReceiptsPerSlot;
                int prior = -1;
                for (int i = first; i < first + CigaretteReceiptsPerSlot; i++)
                {
                    CigaretteReceipt receipt = cigaretteReceipts[i];
                    if (receipt.Instance != instance || receipt.Binding != currentEnvelopeBinding) continue;
                    if (receipt.Ended || unchecked((int)(sequence - receipt.Sequence)) <= 0) return;
                    prior = i;
                    break;
                }
                SpawnObjectPlayerItem item = PickupObjectDatabase.GetById(CigWire.ItemId) as SpawnObjectPlayerItem;
                if (item == null || !item.IsCigarettes || item.objectToSpawn == null
                    || item.objectToSpawn.GetComponent<CigaretteItem>() == null) return;
                view = new CigaretteView(item.objectToSpawn) { Binding = currentEnvelopeBinding, Expires = Time.unscaledTime + CigaretteLease };
                view.Frame.Slot = (byte)slot;
                view.Frame.Instance = instance;
                if (prior >= 0)
                {
                    view.Applied = cigaretteReceipts[prior].Sequence;
                    cigaretteReceipts[prior] = default(CigaretteReceipt);
                }
                cigaretteViews[key] = view;
            }
            if (view.Applied != 0 && unchecked((int)(sequence - view.Applied)) <= 0) return;
            CigaretteAssembly assembly = packet[4] == MsgPlayerCigaretteEvent ? view.Events : view.State;
            if (!assembly.Add(packet, sequence) || !view.Decode(assembly)) return;
            view.Applied = sequence;
            if ((view.Frame.Flags & CigaretteAlive) == 0) { RetireCigarette(key, view, true); return; }
            view.Apply();
            view.Expires = Time.unscaledTime + CigaretteLease;
        }

        private void RetireCigarette(ulong key, CigaretteView view, bool ended)
        {
            cigaretteViews.Remove(key);
            if (view.Applied != 0)
            {
                // A true end is final for this instance. A timed-out view may
                // recover on a newer snapshot, never on a duplicate.
                int slot = view.Frame.Slot, next = playerCigaretteTailState.cigaretteReceiptNext[slot];
                cigaretteReceipts[slot * CigaretteReceiptsPerSlot + next] = new CigaretteReceipt {
                    Instance = view.Frame.Instance, Binding = view.Binding, Sequence = view.Applied, Ended = ended };
                playerCigaretteTailState.cigaretteReceiptNext[slot] = (next + 1) % CigaretteReceiptsPerSlot;
            }
            view.Clear();
        }

        private void ClearPlayerCigaretteSlot(int slot)
        {
            if (slot < 0 || slot > MaxPeers) return;
            foreach (var pair in cigaretteViews)
                if ((int)(pair.Key >> 32) == slot) playerCigaretteTailState.cigaretteRemovals.Add(pair.Key);
            foreach (ulong key in playerCigaretteTailState.cigaretteRemovals) { cigaretteViews[key].Clear(); cigaretteViews.Remove(key); }
            playerCigaretteTailState.cigaretteRemovals.Clear();
            Array.Clear(cigaretteReceipts, slot * CigaretteReceiptsPerSlot, CigaretteReceiptsPerSlot);
            playerCigaretteTailState.cigaretteReceiptNext[slot] = 0;
        }

        private static void ReleaseCigaretteSource(CigaretteSource source)
        {
            if (source.Reference != null && source.Reference.Source == source) source.Reference.Source = null;
        }

        private void ClearPlayerCigarette()
        {
            foreach (var pair in cigaretteViews) pair.Value.Clear();
            foreach (CigaretteSource source in cigaretteSources) ReleaseCigaretteSource(source);
            cigaretteViews.Clear(); cigaretteSources.Clear();
            Array.Clear(cigaretteReceipts, 0, cigaretteReceipts.Length);
            Array.Clear(playerCigaretteTailState.cigaretteReceiptNext, 0, playerCigaretteTailState.cigaretteReceiptNext.Length);
            playerCigaretteTailState.cigaretteNextSample = 0f;
        }
    }
}
