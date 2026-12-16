using System;
using System.Collections.Generic;
using UnityEngine;

namespace EtgMultiplayer
{
    // Client-side renderer for the Dragun intro/effect lane. It only ever draws
    // sprites and particle systems that resolve to an authored resource; it does not
    // run native AI, damage, animation events, or rewards. A null/ambiguous resolution
    // is a hard failure (the frame is dropped) so an unrepresented resource cannot
    // silently show the wrong thing.
    public sealed class DragunIntroVisual : IDisposable
    {
        private sealed class SpriteView
        {
            public readonly ReplaySpriteMesh Mesh = new ReplaySpriteMesh();
            public tk2dSprite Sprite;
            public GameObject Staging;
            public tk2dSprite Source;
            public Material SourceMaterial;
            public Material OwnedMaterial;
        }

        private sealed class Effect
        {
            public GameObject Staging;
            public ParticleSystem System;
            public GameObject Resource;
            public bool Seated;
            public bool Seeded;
            public uint Seed;
            public float Age;
        }

        private readonly ushort enemy;
        private readonly DragunIntroResources resources;
        private readonly Dictionary<ushort, SpriteView> sprites = new Dictionary<ushort, SpriteView>();
        private readonly Dictionary<ushort, Effect> effects = new Dictionary<ushort, Effect>();
        private readonly Dictionary<ushort, AdditionalBraveLight> spotlights = new Dictionary<ushort, AdditionalBraveLight>();
        private uint sequence;
        private bool disposed;
        // Screen state saved the first time this view writes it (#92 G1) so dispose can put
        // the client's own values back even if the window ended mid-flash.
        private bool screenAmbientApplied;
        private Color screenSavedAmbient;
        // #318/room-customAmbient: the host sets `usesCustomAmbient`/`customAmbient` on ITS OWN
        // room prototype in `DragunCracktonMap.HandleAmbient`; a replica never runs that coroutine,
        // so the client's copy still holds the pre-fight values.  The sampler already carries the
        // flag (the ambient part's `Angle`), and the colour it carries is the authoritative
        // post-lerp target.  Writing both back into the client's own prototype lets the NATIVE
        // `PlayerController.HandleCurrentRoomExtraData` keep lerping from this end with no second
        // interpolation written by this mod.
        private bool roomAmbientApplied;
        private bool roomAmbientSavedUses;
        private Color roomAmbientSavedColor;
        private bool screenFadeApplied;
        private float screenSavedFade = 1f;
        private Color screenSavedFadeColor = Color.white;
        // Set by the transport: while the authoritative 0xAF death view owns Pixelator, this
        // lane must not write the fade at all (it only keeps its saved value for restore).
        public Func<bool> YieldToDeathView;

        // Apply 每次收到一帧就整份重解析（`PerPacket` 17、`MaxParts` 255），原来每帧新建
        // 两个长度 255 的数组和一个 HashSet。这里按帧长增长一次复用，语义不变：每次进入
        // Apply 都会先把用到的区间整段重置。
        private DragunIntroResources.Resource[] resolvedScratch = new DragunIntroResources.Resource[0];
        private bool[] visibleScratch = new bool[0];
        private readonly HashSet<ushort> seenScratch = new HashSet<ushort>();

        public DragunIntroVisual(ushort enemy, DragunIntroResources resources)
        {
            this.enemy = enemy;
            this.resources = resources;
        }

        public ushort Enemy { get { return enemy; } }

        public void Apply(DragunIntroWire.Frame frame)
        {
            Apply(frame, false);
        }

        internal void Apply(DragunIntroWire.Frame frame, bool assembled)
        {
            if (disposed) throw new ObjectDisposedException("DragunIntroVisual");
            if (frame == null) throw new ArgumentNullException("frame");
            if (frame.Enemy != enemy) throw new InvalidOperationException("Dragun frame enemy mismatch");
            if (!BossChildrenWire.IsNewer(frame.Sequence, sequence))
                throw new InvalidOperationException("Dragun frame is not newer");
            if (!assembled && DragunIntroWire.Encode(frame, WireProtocol.Revision) == null)
                throw new InvalidOperationException("Dragun frame not representable");

            // Resolve every authored part BEFORE touching any renderer. Screen records are
            // not authored resources: they are host-native state snapshots applied last so a
            // dropped sprite can never leave the client on a half-applied light.
            //
            // `resources == null` means this peer could not build the authored resource set at
            // all (`DragunIntroResources` refused the prefab). Sprite/particle parts have nothing
            // to draw then, but Ambient/Fade are plain host-state snapshots and still apply —
            // otherwise one unrepresented sprite throws away the whole near-death screen state.
            int parts = frame.Parts.Length;
            if (resolvedScratch.Length < parts)
            {
                resolvedScratch = new DragunIntroResources.Resource[parts];
                visibleScratch = new bool[parts];
            }
            else
            {
                Array.Clear(resolvedScratch, 0, parts);
                Array.Clear(visibleScratch, 0, parts);
            }
            DragunIntroResources.Resource[] resolved = resolvedScratch;
            bool[] visible = visibleScratch;
            for (int i = 0; i < parts; i++)
            {
                DragunIntroWire.Part part = frame.Parts[i];
                if (part.Kind == DragunIntroWire.KindAmbient || part.Kind == DragunIntroWire.KindFade) continue;
                if (resources == null) continue;
                resolved[i] = resources.Resolve(part);
                visible[i] = (part.Flags & 1) != 0;
            }

            HashSet<ushort> seen = seenScratch;
            seen.Clear();
            bool sawAmbient = false, sawFade = false;
            for (int i = 0; i < parts; i++)
            {
                DragunIntroWire.Part part = frame.Parts[i];
                seen.Add(part.Id);
                if (part.Kind == DragunIntroWire.KindAmbient)
                {
                    sawAmbient = true;
                    ApplyScreenAmbient(part);
                    continue;
                }
                if (part.Kind == DragunIntroWire.KindFade)
                {
                    sawFade = true;
                    ApplyScreenFade(part);
                    continue;
                }
                if (resolved[i] == null) continue;
                if (part.Kind == DragunIntroWire.KindSpotlight)
                {
                    AdditionalBraveLight light;
                    if (!spotlights.TryGetValue(part.Id, out light))
                    {
                        GameObject root = new GameObject("EtgmDragunSpotlight_" + enemy + "_" + part.Id);
                        light = root.AddComponent<AdditionalBraveLight>();
                        light.CustomLightMaterial = new Material(resolved[i].LightMaterial);
                        light.UsesCustomMaterial = true;
                        light.Initialize();
                        spotlights[part.Id] = light;
                    }
                    light.transform.position = new Vector3(part.X, part.Y, part.Z);
                    light.LightIntensity = part.Angle;
                    light.LightRadius = part.ScaleX;
                    light.LightColor = new Color32(part.R, part.G, part.B, part.A);
                    light.CustomLightMaterial.SetVector("_LightOrigin", new Vector4(part.ScaleY, part.SpriteScaleX, 0f, 0f));
                    light.gameObject.SetActive(visible[i]);
                }
                else if (part.Kind == DragunIntroWire.KindParticle)
                {
                    SpriteView old;
                    if (sprites.TryGetValue(part.Id, out old)) { DestroySprite(old); sprites.Remove(part.Id); }
                    ApplyParticle(part, resolved[i], visible[i]);
                }
                else
                {
                    Effect old;
                    if (effects.TryGetValue(part.Id, out old)) { DisposeEffect(old); effects.Remove(part.Id); }
                    ApplySprite(part, resolved[i], visible[i]);
                }
            }
            Prune(sprites, seen);
            Prune(effects, seen);
            Prune(spotlights, seen);
            // The near-death window ended on the host: put the client's own light back instead
            // of leaving it on the last sampled flash/ambient value.
            if (!sawAmbient) RestoreScreenAmbient();
            if (!sawFade) RestoreScreenFade();
            if (frame.Ended) RestoreRoomCustomAmbient();
            sequence = frame.Sequence;
        }

        private void ApplyScreenAmbient(DragunIntroWire.Part part)
        {
            if (!screenAmbientApplied)
            {
                screenSavedAmbient = RenderSettings.ambientLight;
                screenAmbientApplied = true;
            }
            RenderSettings.ambientLight = new Color(part.X, part.Y, part.Z);
            // `Angle` is not an angle on this record: the sampler writes 1 there when the host's
            // room prototype has `usesCustomAmbient`. Mirror it (see the field comment above).
            if (part.Angle > 0.5f) ApplyRoomCustomAmbient(new Color(part.X, part.Y, part.Z));
        }

        private void ApplyRoomCustomAmbient(Color target)
        {
            if (currentRoom == null || currentRoom.area == null || currentRoom.area.IsProceduralRoom
                || currentRoom.area.runtimePrototypeData == null) return;
            RuntimePrototypeRoomData data = currentRoom.area.runtimePrototypeData;
            if (!roomAmbientApplied)
            {
                roomAmbientApplied = true;
                roomAmbientSavedUses = data.usesCustomAmbient;
                roomAmbientSavedColor = data.customAmbient;
            }
            data.usesCustomAmbient = true;
            data.customAmbient = target;
            roomAmbientMirrors++;
        }

        // Set by the transport, which resolves the replica's room from the local player. The visual
        // owns no actor, and the native consumer reads this per-room structure, not a global.
        public Dungeonator.RoomHandler CurrentRoom
        {
            get { return currentRoom; }
            set { currentRoom = value; }
        }
        private Dungeonator.RoomHandler currentRoom;
        // #318/room-customAmbient 的只读取证出口：本端房间原型真的被镜像过几次。
        internal int RoomAmbientMirrors { get { return roomAmbientMirrors; } }
        private int roomAmbientMirrors;

        private void RestoreRoomCustomAmbient()
        {
            if (!roomAmbientApplied) return;
            roomAmbientApplied = false;
            if (currentRoom == null || currentRoom.area == null
                || currentRoom.area.runtimePrototypeData == null) return;
            currentRoom.area.runtimePrototypeData.usesCustomAmbient = roomAmbientSavedUses;
            currentRoom.area.runtimePrototypeData.customAmbient = roomAmbientSavedColor;
        }

        private void ApplyScreenFade(DragunIntroWire.Part part)
        {
            Pixelator pixelator = UsablePixelator();
            if (pixelator == null) return;
            if (YieldToDeathView != null && YieldToDeathView()) return;
            if (!screenFadeApplied)
            {
                screenSavedFade = pixelator.fade;
                screenSavedFadeColor = pixelator.FadeColor;
                screenFadeApplied = true;
            }
            pixelator.fade = part.X;
            pixelator.FadeColor = new Color(part.Y, part.Z, part.Angle, part.ScaleX);
        }

        // The fade material is what both the shader write and the FadeColor getter need; a low
        // shader-quality client legitimately has none, in which case the lane stays silent.
        private static Pixelator UsablePixelator()
        {
            if (!Pixelator.HasInstance) return null;
            Pixelator pixelator = Pixelator.Instance;
            return pixelator == null || pixelator.FadeMaterial == null ? null : pixelator;
        }

        private void RestoreScreenAmbient()
        {
            if (!screenAmbientApplied) return;
            screenAmbientApplied = false;
            RenderSettings.ambientLight = screenSavedAmbient;
        }

        private void RestoreScreenFade()
        {
            if (!screenFadeApplied) return;
            screenFadeApplied = false;
            Pixelator pixelator = UsablePixelator();
            if (pixelator == null) return;
            if (YieldToDeathView != null && YieldToDeathView()) return;
            pixelator.fade = screenSavedFade;
            pixelator.FadeColor = screenSavedFadeColor;
        }

        private void ApplySprite(DragunIntroWire.Part part, DragunIntroResources.Resource resource, bool shown)
        {
            SpriteView view;
            if (!sprites.TryGetValue(part.Id, out view) || view.Sprite == null
                || !object.ReferenceEquals(view.Source, resource.Source))
            {
                if (view != null) DestroySprite(view);
                GameObject staging = new GameObject("EtgmDragunIntroSprite_" + enemy + "_" + part.Id);
                staging.SetActive(false);
                try
                {
                    staging.layer = resource.Source.gameObject.layer;
                    tk2dSprite sprite = tk2dSprite.AddComponent(staging, resource.Collection, part.Sprite);
                    sprite.renderer.enabled = false;
                    sprite.SortingOrder = resource.Source.SortingOrder;
                    sprite.ignoresTiltworldDepth = resource.Source.ignoresTiltworldDepth;
                    staging.SetActive(true);
                    view = new SpriteView { Sprite = sprite, Staging = staging, Source = resource.Source };
                }
                catch { UnityEngine.Object.Destroy(staging); throw; }
                sprites[part.Id] = view;
            }
            tk2dSprite drawn = view.Sprite;
            drawn.OverrideMaterialMode = resource.Source.OverrideMaterialMode;
            Material sourceMaterial = drawn.usesOverrideMaterial ? resource.Source.renderer.sharedMaterial : null;
            if (!object.ReferenceEquals(view.SourceMaterial, sourceMaterial))
            {
                if (view.OwnedMaterial != null) UnityEngine.Object.Destroy(view.OwnedMaterial);
                view.SourceMaterial = sourceMaterial;
                view.OwnedMaterial = sourceMaterial == null ? null : new Material(sourceMaterial);
            }
            if (view.OwnedMaterial != null)
            {
                view.OwnedMaterial.shader = sourceMaterial.shader;
                view.OwnedMaterial.CopyPropertiesFromMaterial(sourceMaterial);
                drawn.renderer.sharedMaterial = view.OwnedMaterial;
            }
            drawn.SetSprite(resource.Collection, part.Sprite);
            if (!drawn.usesOverrideMaterial || drawn.renderer.sharedMaterial == null) drawn.ForceUpdateMaterial();
            else if (drawn.OverrideMaterialMode == tk2dBaseSprite.SpriteMaterialOverrideMode.OVERRIDE_MATERIAL_SIMPLE)
                drawn.renderer.sharedMaterial.mainTexture = drawn.CurrentSprite.materialInst.mainTexture;
            drawn.FlipX = (part.Flags & 2) != 0;
            drawn.FlipY = (part.Flags & 4) != 0;
            drawn.scale = new Vector3(part.SpriteScaleX, part.SpriteScaleY, 1f);
            drawn.HeightOffGround = part.Height;
            drawn.color = new Color32(part.R, part.G, part.B, part.A);
            Vector3 position = new Vector3(part.X, part.Y, part.Z);
            drawn.transform.position = position;
            drawn.transform.rotation = Quaternion.Euler(0f, 0f, part.Angle);
            drawn.transform.localScale = new Vector3(part.ScaleX, part.ScaleY, 1f);
            view.Mesh.Apply(drawn, (part.Flags & 8) != 0);
            drawn.renderer.enabled = shown;
            drawn.UpdateZDepthAttached(position.z + part.Height, position.y, drawn.IsPerpendicular);
        }

        private void ApplyParticle(DragunIntroWire.Part part, DragunIntroResources.Resource resource, bool shown)
        {
            Effect effect;
            if (!effects.TryGetValue(part.Id, out effect)
                || !object.ReferenceEquals(effect.Resource, resource.ParticlePrefab))
            {
                if (effect != null) DisposeEffect(effect);
                effect = InstantiateEffect(resource.ParticlePrefab, part.Id, resource.ParticleSortingOrder);
                effects[part.Id] = effect;
            }
            effect.Staging.transform.position = new Vector3(part.X, part.Y, part.Z);
            effect.Staging.transform.rotation = Quaternion.Euler(part.AngleX, part.AngleY, part.Angle);
            effect.Staging.transform.localScale = new Vector3(part.ScaleX, part.ScaleY, part.ScaleZ);
            SetEffectVisible(effect, shown);
            if (!shown) return;
            if (!effect.Seated || !effect.Seeded || effect.Seed != part.Seed || part.Age < effect.Age)
                Seat(effect, part.Seed, part.Age);
            else if (part.Age > effect.Age)
                effect.System.Simulate(part.Age - effect.Age, true, false);
            effect.Age = part.Age;
        }

        private Effect InstantiateEffect(GameObject prefab, ushort id, int sortingOrder)
        {
            GameObject staging = new GameObject("EtgmDragunIntroEffect_" + enemy + "_" + id);
            staging.SetActive(false);
            try
            {
            GameObject instance = UnityEngine.Object.Instantiate(prefab, staging.transform);
            instance.name = prefab.name;
            foreach (MonoBehaviour behaviour in instance.GetComponentsInChildren<MonoBehaviour>(true))
                UnityEngine.Object.DestroyImmediate(behaviour);
            ParticleSystem system = instance.GetComponent<ParticleSystem>();
            if (system == null) throw new InvalidOperationException("Dragun particle effect missing system");
            ParticleSystem.MainModule main = system.main;
            main.playOnAwake = false;
            system.useAutoRandomSeed = false;
            instance.transform.localPosition = Vector3.zero;
            instance.transform.localRotation = Quaternion.identity;
            instance.transform.localScale = new Vector3(1f, 1f, 1f);
            system.Stop(true);
            system.Clear(true);
            ParticleSystemRenderer renderer = system.GetComponent<ParticleSystemRenderer>();
            if (renderer == null) throw new InvalidOperationException("Dragun particle effect missing renderer");
            renderer.sortingOrder = sortingOrder;
            staging.SetActive(true);
            return new Effect { Staging = staging, System = system, Resource = prefab };
            }
            catch { UnityEngine.Object.Destroy(staging); throw; }
        }

        private static void Seat(Effect effect, uint seed, float age)
        {
            effect.System.useAutoRandomSeed = false;
            if (!effect.Seeded || effect.Seed != seed)
            {
                effect.System.randomSeed = seed;
                effect.Seed = seed;
                effect.Seeded = true;
            }
            effect.System.Simulate(age, true, true);
            effect.System.Pause(true);
            effect.Age = age;
            effect.Seated = true;
        }

        private static void SetEffectVisible(Effect effect, bool shown)
        {
            if (effect.Staging != null) effect.Staging.SetActive(shown);
        }

        private void Prune<T>(Dictionary<ushort, T> dict, HashSet<ushort> seen) where T : class
        {
            List<ushort> stale = null;
            foreach (KeyValuePair<ushort, T> entry in dict)
            {
                if (seen.Contains(entry.Key)) continue;
                if (stale == null) stale = new List<ushort>();
                stale.Add(entry.Key);
            }
            if (stale == null) return;
            foreach (ushort id in stale)
            {
                T value = dict[id];
                SpriteView spriteView = value as SpriteView;
                if (spriteView != null) DestroySprite(spriteView);
                Effect effect = value as Effect;
                if (effect != null) DisposeEffect(effect);
                AdditionalBraveLight light = value as AdditionalBraveLight;
                if (light != null) DestroySpotlight(light);
                dict.Remove(id);
            }
        }

        private static void DestroySprite(SpriteView view)
        {
            if (view.Staging != null) UnityEngine.Object.Destroy(view.Staging);
            if (view.OwnedMaterial != null) UnityEngine.Object.Destroy(view.OwnedMaterial);
            view.OwnedMaterial = null;
            view.SourceMaterial = null;
            view.Sprite = null;
            view.Staging = null;
        }

        private static void DisposeEffect(Effect effect)
        {
            if (effect.Staging != null) UnityEngine.Object.Destroy(effect.Staging);
            effect.System = null;
            effect.Resource = null;
            effect.Staging = null;
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            RestoreScreenAmbient();
            RestoreScreenFade();
            RestoreRoomCustomAmbient();
            foreach (SpriteView view in sprites.Values) DestroySprite(view);
            foreach (Effect effect in effects.Values) DisposeEffect(effect);
            foreach (AdditionalBraveLight light in spotlights.Values) DestroySpotlight(light);
            sprites.Clear();
            effects.Clear();
            spotlights.Clear();
        }
        private static void DestroySpotlight(AdditionalBraveLight light)
        {
            if (Pixelator.HasInstance) Pixelator.Instance.AdditionalBraveLights.Remove(light);
            UnityEngine.Object.Destroy(light.CustomLightMaterial);
            UnityEngine.Object.Destroy(light.gameObject);
        }
    }
}
