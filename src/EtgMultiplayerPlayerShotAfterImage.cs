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
            public float remaining;
        }

        private readonly List<Shadow> shadows = new List<Shadow>();
        private tk2dSprite source;
        private AfterImageTrailController settings;
        private Shader imageShader;
        private Vector2 lastSpawnPosition;
        private float spawnTimer;

        internal static PlayerShotAfterImage Create(tk2dBaseSprite template, tk2dSprite visual)
        {
            AfterImageTrailController configuration = template.GetComponent<AfterImageTrailController>();
            if (configuration == null || !configuration.enabled || !configuration.spawnShadows) return null;
            GameObject root = new GameObject("EtgmPlayerShotAfterImage");
            root.transform.parent = SpawnManager.Instance.VFX;
            PlayerShotAfterImage trail = root.AddComponent<PlayerShotAfterImage>();
            trail.source = visual;
            trail.settings = configuration;
            trail.imageShader = configuration.OptionalImageShader ?? configuration.OverrideImageShader
                ?? ShaderCache.Acquire("Brave/Internal/HighPriestAfterImage");
            trail.lastSpawnPosition = visual.transform.position;
            trail.spawnTimer = configuration.shadowTimeDelay;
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
            if (source == null)
            {
                if (active == 0) UnityEngine.Object.Destroy(gameObject);
                return;
            }
            if (spawnTimer > 0f) spawnTimer -= delta;
            if (spawnTimer > 0f || Vector2.Distance(lastSpawnPosition, source.transform.position) <= settings.minTranslation) return;
            if (available == null)
            {
                GameObject image = new GameObject("after image");
                image.transform.parent = transform;
                if (settings.UseTargetLayer) image.layer = LayerMask.NameToLayer(settings.TargetLayer);
                tk2dSprite sprite = tk2dSprite.AddComponent(image, source.Collection, source.spriteId);
                Material material = new Material(sprite.renderer.sharedMaterial);
                material.shader = imageShader;
                available = new Shadow { sprite = sprite, material = material };
                shadows.Add(available);
            }
            available.remaining = settings.shadowLifetime;
            tk2dSprite shadowSprite = available.sprite;
            shadowSprite.SetSprite(source.Collection, source.spriteId);
            shadowSprite.transform.position = source.transform.position;
            shadowSprite.transform.rotation = source.transform.rotation;
            shadowSprite.scale = source.scale;
            shadowSprite.usesOverrideMaterial = true;
            shadowSprite.IsPerpendicular = true;
            shadowSprite.renderer.sharedMaterial = available.material;
            shadowSprite.renderer.enabled = true;
            available.material.SetFloat("_EmissivePower", settings.minEmission);
            available.material.SetFloat("_Opacity", 1f);
            available.material.SetColor("_DashColor", settings.dashColor);
            shadowSprite.HeightOffGround = settings.targetHeight;
            shadowSprite.UpdateZDepth();
            spawnTimer += settings.shadowTimeDelay;
            lastSpawnPosition = source.transform.position;
        }

        private void OnDestroy()
        {
            foreach (Shadow shadow in shadows) UnityEngine.Object.Destroy(shadow.material);
        }
    }
}
