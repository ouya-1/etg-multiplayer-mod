using System;
using System.Collections.Generic;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        // Batch 2 (#10): remote beam & chain-lightning dispersal spark emitter.
        // Replays GlobalDispersalParticleManager sparks along tk2d Z-order quad centerlines
        // with quality-linked fair token bucket, fake-null self-healing, and circuit breaker.
        private sealed class RemoteDispersalParticleEmitter
        {
            private struct CachedSystemInfo
            {
                public ParticleSystem System;
                public float StartSpeed;
                public float StartSize;
                public float StartLifetime;
                public Color32 StartColor;
            }

            private readonly Dictionary<GameObject, CachedSystemInfo> systemCache =
                new Dictionary<GameObject, CachedSystemInfo>(16);
            private readonly List<CompatBeamMeshFrame> genericFrameScratch =
                new List<CompatBeamMeshFrame>(16);
            private int dispersalBeamCursor;
            private float goldenPhase;
            private int consecutiveErrors;
            private bool dispersalFailed;
            private const int MaxConsecutiveErrors = 5;
            private const float GoldenRatioConjugate = 0.61803399f;

            public void Clear()
            {
                systemCache.Clear();
                genericFrameScratch.Clear();
                dispersalBeamCursor = 0;
                goldenPhase = 0f;
                consecutiveErrors = 0;
                dispersalFailed = false;
            }

            private int ComputeFrameBudget()
            {
                if (dispersalFailed || !GameManager.HasInstance) return 0;
                GameOptions options = GameManager.Options;
                if (options == null) return 32;
                switch (options.ShaderQuality)
                {
                    case GameOptions.GenericHighMedLowOption.VERY_LOW:
                    case GameOptions.GenericHighMedLowOption.LOW:
                        return 0;
                    case GameOptions.GenericHighMedLowOption.MEDIUM:
                        return 32;
                    default:
                        return 64;
                }
            }

            private bool TryGetSafeDispersalSystem(GameObject prefab, out CachedSystemInfo info)
            {
                info = default(CachedSystemInfo);
                if (dispersalFailed || prefab == null) return false;
                try
                {
                    if (systemCache.TryGetValue(prefab, out info))
                    {
                        if (info.System != null) return true;
                        systemCache.Remove(prefab);
                    }
                    if (GlobalDispersalParticleManager.PrefabToSystemMap != null)
                    {
                        ParticleSystem existing;
                        if (GlobalDispersalParticleManager.PrefabToSystemMap.TryGetValue(prefab, out existing)
                            && existing == null)
                        {
                            GlobalDispersalParticleManager.PrefabToSystemMap.Remove(prefab);
                        }
                    }
                    ParticleSystem ps = GlobalDispersalParticleManager.GetSystemForPrefab(prefab);
                    if (ps == null) return false;
                    ParticleSystem.MainModule main = ps.main;
                    info.System = ps;
                    info.StartSpeed = main.startSpeed.constant;
                    info.StartSize = main.startSize.constant;
                    info.StartLifetime = main.startLifetime.constant;
                    Color c = main.startColor.color;
                    info.StartColor = new Color32(
                        (byte)Mathf.Clamp(Mathf.RoundToInt(c.r * 255f), 0, 255),
                        (byte)Mathf.Clamp(Mathf.RoundToInt(c.g * 255f), 0, 255),
                        (byte)Mathf.Clamp(Mathf.RoundToInt(c.b * 255f), 0, 255),
                        (byte)Mathf.Clamp(Mathf.RoundToInt(c.a * 255f), 0, 255));
                    systemCache[prefab] = info;
                    consecutiveErrors = 0;
                    return true;
                }
                catch (Exception)
                {
                    consecutiveErrors++;
                    if (consecutiveErrors >= MaxConsecutiveErrors) dispersalFailed = true;
                    return false;
                }
            }

            private static bool TryResolveDispersalConfig(Projectile prefab, out GameObject particlePrefab,
                out float density, out float minCoh, out float maxCoh, out bool onlyOnDestruction)
            {
                particlePrefab = null;
                density = 3f;
                minCoh = 0.2f;
                maxCoh = 1f;
                onlyOnDestruction = false;
                if (prefab == null) return false;
                BasicBeamController basic = prefab.GetComponent<BasicBeamController>();
                if (basic != null && basic.UsesDispersalParticles && basic.DispersalParticleSystemPrefab != null)
                {
                    particlePrefab = basic.DispersalParticleSystemPrefab;
                    density = basic.DispersalDensity;
                    minCoh = basic.DispersalMinCoherency;
                    maxCoh = basic.DispersalMaxCoherency;
                    return true;
                }
                ReverseBeamController rev = prefab.GetComponent<ReverseBeamController>();
                if (rev != null && rev.UsesDispersalParticles && rev.DispersalParticleSystemPrefab != null)
                {
                    particlePrefab = rev.DispersalParticleSystemPrefab;
                    density = rev.DispersalDensity;
                    minCoh = rev.DispersalMinCoherency;
                    maxCoh = rev.DispersalMaxCoherency;
                    onlyOnDestruction = rev.OnlyParticlesOnDestruction;
                    return true;
                }
                return false;
            }

            private void EmitAlongVector3Quads(CachedSystemInfo info, Vector3 origin, Vector3[] vertices,
                int vertexCount, float minCoh, float maxCoh, int maxParticles)
            {
                if (vertices == null || vertexCount < 4 || maxParticles <= 0) return;
                int quadCount = vertexCount / 4;
                if (quadCount <= 0) return;
                int emitted = 0;
                for (int i = 0; i < maxParticles; i++)
                {
                    goldenPhase += GoldenRatioConjugate;
                    if (goldenPhase >= 1f) goldenPhase -= 1f;
                    int q = (int)(goldenPhase * quadCount);
                    if (q >= quadCount) q = quadCount - 1;
                    int baseIdx = q * 4;
                    if (baseIdx + 3 >= vertexCount) continue;
                    // tk2d Z-order quad centerline: (v0+v2)*0.5 -> (v1+v3)*0.5
                    Vector3 segStart = (vertices[baseIdx] + vertices[baseIdx + 2]) * 0.5f + origin;
                    Vector3 segEnd = (vertices[baseIdx + 1] + vertices[baseIdx + 3]) * 0.5f + origin;
                    float t = (goldenPhase * quadCount) - q;
                    Vector3 pos = Vector3.Lerp(segStart, segEnd, t);
                    EmitSingleSpark(ref info, pos, minCoh, maxCoh);
                    emitted++;
                }
            }

            private void EmitAlongGenericQuads(CachedSystemInfo info, Vector3 origin, CompatBeamVertex[] vertices,
                int vertexCount, float minCoh, float maxCoh, int maxParticles)
            {
                if (vertices == null || vertexCount < 4 || maxParticles <= 0) return;
                int quadCount = vertexCount / 4;
                if (quadCount <= 0) return;
                for (int i = 0; i < maxParticles; i++)
                {
                    goldenPhase += GoldenRatioConjugate;
                    if (goldenPhase >= 1f) goldenPhase -= 1f;
                    int q = (int)(goldenPhase * quadCount);
                    if (q >= quadCount) q = quadCount - 1;
                    int baseIdx = q * 4;
                    if (baseIdx + 3 >= vertexCount) continue;
                    CompatBeamVertex v0 = vertices[baseIdx];
                    CompatBeamVertex v1 = vertices[baseIdx + 1];
                    CompatBeamVertex v2 = vertices[baseIdx + 2];
                    CompatBeamVertex v3 = vertices[baseIdx + 3];
                    Vector3 segStart = new Vector3(
                        (v0.X + v2.X) * 0.5f + origin.x,
                        (v0.Y + v2.Y) * 0.5f + origin.y,
                        (v0.Z + v2.Z) * 0.5f + origin.z);
                    Vector3 segEnd = new Vector3(
                        (v1.X + v3.X) * 0.5f + origin.x,
                        (v1.Y + v3.Y) * 0.5f + origin.y,
                        (v1.Z + v3.Z) * 0.5f + origin.z);
                    float t = (goldenPhase * quadCount) - q;
                    Vector3 pos = Vector3.Lerp(segStart, segEnd, t);
                    EmitSingleSpark(ref info, pos, minCoh, maxCoh);
                }
            }

            private static bool IsFiniteVec3(Vector3 v)
            {
                return !float.IsNaN(v.x) && !float.IsInfinity(v.x)
                    && !float.IsNaN(v.y) && !float.IsInfinity(v.y)
                    && !float.IsNaN(v.z) && !float.IsInfinity(v.z);
            }

            private void EmitSingleSpark(ref CachedSystemInfo info, Vector3 pos, float minCoh, float maxCoh)
            {
                if (info.System == null || !IsFiniteVec3(pos)) return;
                float angleRad = Mathf.PerlinNoise(pos.x * 0.33333334f, pos.y * 0.33333334f) * (Mathf.PI * 2f);
                float cos = Mathf.Cos(angleRad);
                float sin = Mathf.Sin(angleRad);
                Vector3 dir = new Vector3(cos, sin, 0f);
                float coh = UnityEngine.Random.Range(minCoh, maxCoh);
                Vector3 rand = UnityEngine.Random.insideUnitSphere;
                Vector3 vel = Vector3.Lerp(dir, rand, coh) * info.StartSpeed;
                if (!IsFiniteVec3(vel)) return;
                ParticleSystem.EmitParams emitParams = default(ParticleSystem.EmitParams);
                emitParams.position = pos;
                emitParams.velocity = vel;
                emitParams.startSize = info.StartSize;
                emitParams.startLifetime = info.StartLifetime;
                emitParams.startColor = info.StartColor;
                info.System.Emit(emitParams, 1);
            }

            public void Tick(EtgMultiplayerPlugin plugin,
                List<KeyValuePair<ulong, RemotePlayerMesh>> activeStandardMeshes,
                CompatBeamMeshReceiver genericReceiver)
            {
                if (plugin == null || dispersalFailed || !plugin.CanCreateEnemyDummies()) return;
                int budget = ComputeFrameBudget();
                if (budget <= 0) return;

                genericFrameScratch.Clear();
                if (genericReceiver != null) genericReceiver.CollectActiveFrames(genericFrameScratch);

                int stdCount = activeStandardMeshes != null ? activeStandardMeshes.Count : 0;
                int genCount = genericFrameScratch.Count;
                int totalActive = stdCount + genCount;
                if (totalActive <= 0) return;

                int perBeamCap = Mathf.Clamp(budget / totalActive, 2, 8);
                int start = dispersalBeamCursor % totalActive;
                int remaining = budget;
                int visited = 0;

                try
                {
                    for (; visited < totalActive && remaining > 0; visited++)
                    {
                        int idx = (start + visited) % totalActive;
                        int toEmit = remaining < perBeamCap ? remaining : perBeamCap;
                        if (idx < stdCount)
                        {
                            RemotePlayerMesh remote = activeStandardMeshes[idx].Value;
                            if (remote == null || remote.frame == null || remote.renderer == null || !remote.renderer.enabled)
                                continue;
                            PlayerMeshFrame frame = remote.frame;
                            if (frame.vertices == null || frame.vertexCount < 4) continue;
                            GameObject particlePrefab = null;
                            float density, minCoh, maxCoh;
                            bool onlyOnDestruction;
                            if (frame.part == 33)
                            {
                                // Chain lightning (part=33): use default electric dispersal prefab if cached
                                particlePrefab = plugin.ResolveDefaultElectricDispersalPrefab();
                                minCoh = 0.25f;
                                maxCoh = 0.85f;
                                onlyOnDestruction = false;
                            }
                            else
                            {
                                Projectile prefab = plugin.ResolveProjectilePrefab(frame.shot, null);
                                if (!TryResolveDispersalConfig(prefab, out particlePrefab, out density, out minCoh, out maxCoh, out onlyOnDestruction))
                                    continue;
                                if (onlyOnDestruction) continue;
                            }
                            if (particlePrefab == null) continue;
                            CachedSystemInfo info;
                            if (!TryGetSafeDispersalSystem(particlePrefab, out info)) continue;
                            EmitAlongVector3Quads(info, frame.shot.position, frame.vertices, frame.vertexCount, minCoh, maxCoh, toEmit);
                            remaining -= toEmit;
                        }
                        else
                        {
                            CompatBeamMeshFrame gFrame = genericFrameScratch[idx - stdCount];
                            if (gFrame == null || gFrame.Vertices == null || gFrame.VertexCount < 4) continue;
                            if ((gFrame.Header.Flags & CompatBeamMeshWire.FlagVisible) == 0) continue;
                            Projectile prefab = plugin.ResolveGenericBeamProjectileForDispersal(gFrame.Header.WireGunId, gFrame.Header.SpriteId);
                            GameObject particlePrefab;
                            float density, minCoh, maxCoh;
                            bool onlyOnDestruction;
                            if (!TryResolveDispersalConfig(prefab, out particlePrefab, out density, out minCoh, out maxCoh, out onlyOnDestruction))
                                continue;
                            if (onlyOnDestruction) continue;
                            CachedSystemInfo info;
                            if (!TryGetSafeDispersalSystem(particlePrefab, out info)) continue;
                            Vector3 origin = new Vector3(gFrame.Header.PosX, gFrame.Header.PosY, gFrame.Header.PosZ);
                            EmitAlongGenericQuads(info, origin, gFrame.Vertices, gFrame.VertexCount, minCoh, maxCoh, toEmit);
                            remaining -= toEmit;
                        }
                    }
                    dispersalBeamCursor = (start + (visited > 0 ? visited : 1)) % totalActive;
                }
                catch (Exception)
                {
                    consecutiveErrors++;
                    if (consecutiveErrors >= MaxConsecutiveErrors) dispersalFailed = true;
                }
            }

            public void TryEmitDestructionBurst(EtgMultiplayerPlugin plugin, Projectile prefab,
                Vector3 origin, Vector3[] vertices, int vertexCount, float ageSeconds)
            {
                if (plugin == null || dispersalFailed || ageSeconds < 0f || ageSeconds > 0.35f || !plugin.CanCreateEnemyDummies()) return;
                GameObject particlePrefab;
                float density, minCoh, maxCoh;
                bool onlyOnDestruction;
                if (!TryResolveDispersalConfig(prefab, out particlePrefab, out density, out minCoh, out maxCoh, out onlyOnDestruction))
                    return;
                if (!onlyOnDestruction || particlePrefab == null) return;
                int budget = ComputeFrameBudget();
                if (budget <= 0) return;
                CachedSystemInfo info;
                if (!TryGetSafeDispersalSystem(particlePrefab, out info)) return;
                int burstCount = Mathf.Clamp(vertexCount / 4, 2, Math.Min(12, budget));
                try
                {
                    EmitAlongVector3Quads(info, origin, vertices, vertexCount, minCoh, maxCoh, burstCount);
                }
                catch (Exception)
                {
                    consecutiveErrors++;
                    if (consecutiveErrors >= MaxConsecutiveErrors) dispersalFailed = true;
                }
            }

            public void TryEmitGenericDestructionBurst(EtgMultiplayerPlugin plugin, CompatBeamMeshFrame gFrame, float ageSeconds)
            {
                if (plugin == null || dispersalFailed || gFrame == null || ageSeconds < 0f || ageSeconds > 0.35f || !plugin.CanCreateEnemyDummies()) return;
                Projectile prefab = plugin.ResolveGenericBeamProjectileForDispersal(gFrame.Header.WireGunId, gFrame.Header.SpriteId);
                GameObject particlePrefab;
                float density, minCoh, maxCoh;
                bool onlyOnDestruction;
                if (!TryResolveDispersalConfig(prefab, out particlePrefab, out density, out minCoh, out maxCoh, out onlyOnDestruction))
                    return;
                if (!onlyOnDestruction || particlePrefab == null) return;
                int budget = ComputeFrameBudget();
                if (budget <= 0) return;
                CachedSystemInfo info;
                if (!TryGetSafeDispersalSystem(particlePrefab, out info)) return;
                int burstCount = Mathf.Clamp(gFrame.VertexCount / 4, 2, Math.Min(12, budget));
                try
                {
                    Vector3 origin = new Vector3(gFrame.Header.PosX, gFrame.Header.PosY, gFrame.Header.PosZ);
                    EmitAlongGenericQuads(info, origin, gFrame.Vertices, gFrame.VertexCount, minCoh, maxCoh, burstCount);
                }
                catch (Exception)
                {
                    consecutiveErrors++;
                    if (consecutiveErrors >= MaxConsecutiveErrors) dispersalFailed = true;
                }
            }
        }
    }
}
