using System.Collections.Generic;
using UnityEngine;

namespace EtgMultiplayer
{
    internal sealed class PlayerShotAfterImage : MonoBehaviour
    {
        private sealed class Shadow
        {
            public tk2dSprite sprite;
            public Material material;
            public tk2dSpriteCollectionData collection;
            public int spriteId = -1;
            public bool primed;
            public float remaining;
        }

        internal const int MaxActiveShotTrails = 24;
        internal const int MaxShadowsPerTrail = 6;
        private static int activeShotTrails;

        private readonly List<Shadow> shadows = new List<Shadow>();
        internal tk2dBaseSprite source;
        internal bool emitting = true;
        private bool previouslyEmitting = true;
        private bool countedAsShotTrail;
        private AfterImageTrailController settings;
        private Shader imageShader;
        private Vector2 lastSpawnPosition;
        private float spawnTimer;

        internal static int ActiveShotTrailCount { get { return activeShotTrails; } }

        internal static PlayerShotAfterImage Create(tk2dBaseSprite template, tk2dSprite visual)
        {
            AfterImageTrailController configuration = template.GetComponent<AfterImageTrailController>();
            if (configuration == null || !configuration.enabled || !configuration.spawnShadows) return null;
            if (activeShotTrails >= MaxActiveShotTrails) return null;
            GameObject root = new GameObject("EtgmPlayerShotAfterImage");
            root.transform.parent = SpawnManager.Instance.VFX;
            PlayerShotAfterImage trail = root.AddComponent<PlayerShotAfterImage>();
            trail.countedAsShotTrail = true;
            activeShotTrails++;
            trail.source = visual;
            trail.settings = configuration;
            trail.imageShader = configuration.OptionalImageShader ?? configuration.OverrideImageShader
                ?? ShaderCache.Acquire("Brave/Internal/HighPriestAfterImage");
            trail.lastSpawnPosition = visual.transform.position;
            trail.spawnTimer = configuration.shadowTimeDelay;
            return trail;
        }

        internal static PlayerShotAfterImage CreateHollow(tk2dBaseSprite visual)
        {
            GameObject root = new GameObject("EtgmHollowAfterImage");
            PlayerShotAfterImage trail = root.AddComponent<PlayerShotAfterImage>();
            trail.source = visual;
            trail.settings = root.AddComponent<AfterImageTrailController>();
            trail.settings.enabled = false;
            trail.settings.spawnShadows = false;
            trail.settings.shadowTimeDelay = 0.05f;
            trail.settings.shadowLifetime = 0.3f;
            trail.settings.minTranslation = 0.05f;
            trail.settings.maxEmission = 0f;
            trail.settings.minEmission = 0f;
            trail.settings.targetHeight = -2f;
            trail.settings.dashColor = new Color(0f, 0.44140625f, 0.55859375f, 1f);
            trail.imageShader = ShaderCache.Acquire("Brave/Internal/DownwellAfterImage");
            trail.lastSpawnPosition = visual.transform.position;
            trail.spawnTimer = trail.settings.shadowTimeDelay;
            return trail;
        }

        internal void Stop()
        {
            source = null;
        }

        private void LateUpdate()
        {
            float delta = BraveTime.DeltaTime;
            Shadow available = null;
            int active = 0;
            foreach (Shadow shadow in shadows)
            {
                if (shadow.remaining > 0f)
                {
                    shadow.remaining -= delta;
                    if (shadow.remaining <= 0f) shadow.sprite.renderer.enabled = false;
                    else
                    {
                        float fraction = shadow.remaining / settings.shadowLifetime;
                        shadow.material.SetFloat("_EmissivePower", Mathf.Lerp(settings.maxEmission, settings.minEmission, fraction));
                        shadow.material.SetFloat("_Opacity", fraction);
                        active++;
                    }
                }
                if (shadow.remaining <= 0f && available == null) available = shadow;
            }
            if (emitting && !previouslyEmitting) spawnTimer = settings.shadowTimeDelay;
            previouslyEmitting = emitting;
            if (source == null || !emitting)
            {
                if (active == 0) UnityEngine.Object.Destroy(gameObject);
                return;
            }
            if (source.renderer == null || !source.renderer.enabled || !source.gameObject.activeInHierarchy)
            {
                lastSpawnPosition = source.transform.position;
                return;
            }
            Vector2 currentPos = source.transform.position;
            float sqrDist = (currentPos - lastSpawnPosition).sqrMagnitude;
            if (sqrDist > 16.0f)
            {
                lastSpawnPosition = currentPos;
                return;
            }
            if (spawnTimer > 0f) spawnTimer -= delta;
            float minTrans = settings.minTranslation;
            if (spawnTimer > 0f || sqrDist <= minTrans * minTrans) return;
            if (available == null)
            {
                if (countedAsShotTrail && shadows.Count >= MaxShadowsPerTrail)
                {
                    spawnTimer += settings.shadowTimeDelay;
                    lastSpawnPosition = source.transform.position;
                    return;
                }
                GameObject image = new GameObject("after image");
                image.transform.parent = transform;
                if (settings.UseTargetLayer) image.layer = LayerMask.NameToLayer(settings.TargetLayer);
                tk2dSprite sprite = tk2dSprite.AddComponent(image, source.Collection, source.spriteId);
                Material material = new Material(sprite.renderer.sharedMaterial);
                material.shader = imageShader;
                available = new Shadow { sprite = sprite, material = material, collection = source.Collection, spriteId = source.spriteId };
                shadows.Add(available);
            }
            available.remaining = settings.shadowLifetime;
            tk2dSprite shadowSprite = available.sprite;
            if (!available.primed || !ReferenceEquals(available.collection, source.Collection) || available.spriteId != source.spriteId)
            {
                shadowSprite.SetSprite(source.Collection, source.spriteId);
                available.collection = source.Collection;
                available.spriteId = source.spriteId;
            }
            shadowSprite.transform.position = source.transform.position;
            shadowSprite.transform.rotation = source.transform.rotation;
            shadowSprite.scale = source.scale;
            if (!available.primed)
            {
                shadowSprite.usesOverrideMaterial = true;
                shadowSprite.IsPerpendicular = true;
                shadowSprite.renderer.sharedMaterial = available.material;
                available.material.SetColor("_DashColor", settings.dashColor);
                shadowSprite.HeightOffGround = settings.targetHeight;
                available.primed = true;
            }
            shadowSprite.renderer.enabled = true;
            available.material.SetFloat("_EmissivePower", settings.minEmission);
            available.material.SetFloat("_Opacity", 1f);
            shadowSprite.UpdateZDepth();
            spawnTimer += settings.shadowTimeDelay;
            lastSpawnPosition = source.transform.position;
        }

        private void OnDestroy()
        {
            if (countedAsShotTrail)
            {
                countedAsShotTrail = false;
                if (activeShotTrails > 0) activeShotTrails--;
            }
            for (int i = 0; i < shadows.Count; i++) UnityEngine.Object.Destroy(shadows[i].material);
        }
    }
}
