using UnityEngine;

namespace EtgMultiplayer
{
    internal sealed class PlayerCigaretteVisual
    {
        private readonly GameObject prefab;
        private Material rootMaterial;
        internal tk2dSprite Root;
        internal ParticleSystem Smoke;

        internal PlayerCigaretteVisual(GameObject prefab) { this.prefab = prefab; }

        private bool ApplyRoot(PlayerCigaretteWire.Frame frame)
        {
            tk2dSprite template = prefab.GetComponent<tk2dSprite>();
            tk2dSpriteAnimator animator = prefab.GetComponent<tk2dSpriteAnimator>();
            tk2dSpriteCollectionData collection = template.Collection.inst;
            if ((frame.Flags & PlayerCigaretteWire.RootAlive) != 0)
            {
                if (frame.Clip != ushort.MaxValue)
                {
                    if (frame.Clip >= animator.Library.clips.Length) return false;
                    tk2dSpriteAnimationClip clip = animator.Library.clips[frame.Clip];
                    if (frame.AnimationFrame >= clip.frames.Length) return false;
                    collection = clip.frames[frame.AnimationFrame].spriteCollection.inst;
                }
                if (frame.Sprite >= collection.spriteDefinitions.Length || frame.Material >= collection.materialInsts.Length) return false;
                if (Root == null)
                {
                    Root = new GameObject("EtgmCigarette_" + frame.Slot + "_" + frame.Instance).AddComponent<tk2dSprite>();
                    Root.ignoresTiltworldDepth = true;
                }
                if (Root.Collection != collection || Root.spriteId != frame.Sprite) Root.SetSprite(collection, frame.Sprite);
                Root.scale = frame.SpriteScale;
                Root.HeightOffGround = frame.Height;
                Root.FlipX = (frame.Flags & PlayerCigaretteWire.FlipX) != 0;
                Root.FlipY = (frame.Flags & PlayerCigaretteWire.FlipY) != 0;
                Root.IsPerpendicular = (frame.Flags & PlayerCigaretteWire.Perpendicular) != 0;
                Root.color = frame.Color;
                Root.OverrideMaterialMode = tk2dBaseSprite.SpriteMaterialOverrideMode.OVERRIDE_MATERIAL_COMPLEX;
                Material basis = collection.materialInsts[frame.Material];
                if (rootMaterial == null) rootMaterial = new Material(basis);
                rootMaterial.CopyPropertiesFromMaterial(basis);
                rootMaterial.shader = (frame.Flags & PlayerCigaretteWire.Pitfall) != 0
                    ? ShaderCache.Acquire(PlayerCigaretteWire.PitfallShader) : basis.shader;
                rootMaterial.mainTexture = basis.mainTexture;
                rootMaterial.mainTextureScale = frame.TextureScale; rootMaterial.mainTextureOffset = frame.TextureOffset;
                rootMaterial.renderQueue = frame.RenderQueue;
                if ((frame.Flags & PlayerCigaretteWire.Pitfall) != 0) rootMaterial.SetColor("_OverrideColor", frame.OverrideColor);
                Root.renderer.sharedMaterial = rootMaterial;
                Root.renderer.sortingLayerID = frame.RootSortingLayer;
                Root.renderer.sortingOrder = frame.RootSortingOrder;
                Root.gameObject.layer = frame.RootLayer;
                ApplyPose(Root.transform, frame.Root);
                Root.ForceRotationRebuild();
                Root.renderer.enabled = (frame.Flags & PlayerCigaretteWire.RootVisible) != 0;
            }
            else if (Root != null)
            {
                Root.renderer.enabled = false;
                UnityEngine.Object.Destroy(Root.gameObject);
                Root = null;
                UnityEngine.Object.Destroy(rootMaterial);
                rootMaterial = null;
            }
            return true;
        }

        internal bool Apply(PlayerCigaretteWire.Frame frame)
        {
            bool rootApplied = ApplyRoot(frame);
            if ((frame.Flags & PlayerCigaretteWire.SmokeAlive) != 0)
            {
                if (Smoke == null)
                {
                    GameObject source = prefab.GetComponent<CigaretteItem>().smokeSystem;
                    ParticleSystem sourceSystem = source.GetComponent<ParticleSystem>();
                    ParticleSystemRenderer sourceRenderer = source.GetComponent<ParticleSystemRenderer>();
                    GameObject visual = new GameObject("EtgmCigSmokeTrail_" + frame.Slot + "_" + frame.Instance);
                    visual.SetActive(false);
                    Smoke = visual.AddComponent<ParticleSystem>();
                    var main = Smoke.main;
                    main.playOnAwake = false;
                    main.maxParticles = sourceSystem.main.maxParticles;
                    main.scalingMode = sourceSystem.main.scalingMode;
                    var emission = Smoke.emission; emission.enabled = false;
                    var shape = Smoke.shape; shape.enabled = false;
                    ParticleSystemRenderer renderer = visual.GetComponent<ParticleSystemRenderer>();
                    renderer.sharedMaterial = sourceRenderer.sharedMaterial;
                    renderer.renderMode = sourceRenderer.renderMode;
                    renderer.alignment = sourceRenderer.alignment;
                    renderer.sortMode = sourceRenderer.sortMode;
                    renderer.minParticleSize = sourceRenderer.minParticleSize;
                    renderer.maxParticleSize = sourceRenderer.maxParticleSize;
                    renderer.normalDirection = sourceRenderer.normalDirection;
                    renderer.sortingFudge = sourceRenderer.sortingFudge;
                    renderer.pivot = sourceRenderer.pivot;
                    Smoke.Stop(false);
                    Smoke.Clear(false);
                    visual.SetActive(true);
                    Smoke.Pause(false);
                }
                ApplyPose(Smoke.transform, frame.Smoke);
                var smokeMain = Smoke.main;
                smokeMain.simulationSpace = (ParticleSystemSimulationSpace)frame.SimulationSpace;
                ParticleSystem.Particle[] particles = new ParticleSystem.Particle[frame.Particles.Length];
                for (int index = 0; index < particles.Length; index++)
                {
                    PlayerCigaretteWire.Particle particle = frame.Particles[index];
                    particles[index] = new ParticleSystem.Particle { position = particle.Position, startSize = particle.Size,
                        rotation = particle.Rotation, startLifetime = particle.StartLifetime, remainingLifetime = particle.RemainingLifetime,
                        startColor = particle.Color, randomSeed = particle.Seed };
                }
                Smoke.SetParticles(particles, particles.Length);
                Smoke.Pause(false);
                Smoke.gameObject.layer = frame.SmokeLayer;
                ParticleSystemRenderer smokeRenderer = Smoke.GetComponent<ParticleSystemRenderer>();
                smokeRenderer.sortingLayerID = frame.SmokeSortingLayer;
                smokeRenderer.sortingOrder = frame.SmokeSortingOrder;
                smokeRenderer.enabled = (frame.Flags & PlayerCigaretteWire.SmokeVisible) != 0;
            }
            else if (Smoke != null)
            {
                Smoke.gameObject.SetActive(false);
                UnityEngine.Object.Destroy(Smoke.gameObject);
                Smoke = null;
            }
            return rootApplied;
        }

        private static void ApplyPose(Transform transform, PlayerCigaretteWire.Pose pose)
        {
            transform.position = pose.Position;
            transform.rotation = Quaternion.Euler(pose.Euler);
            transform.localScale = pose.Scale;
        }

        internal void Clear()
        {
            if (Root != null) { Root.gameObject.SetActive(false); UnityEngine.Object.Destroy(Root.gameObject); Root = null; }
            if (rootMaterial != null) { UnityEngine.Object.Destroy(rootMaterial); rootMaterial = null; }
            if (Smoke != null) { Smoke.gameObject.SetActive(false); UnityEngine.Object.Destroy(Smoke.gameObject); Smoke = null; }
        }
    }
}
