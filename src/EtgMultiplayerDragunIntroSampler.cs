using System;
using System.Collections.Generic;
using UnityEngine;

namespace EtgMultiplayer
{
    // Host-side sampler for the Dragun intro/effect lane. It walks only declared,
    // concrete objects (the authored subtree and the authored particle roots already
    // admitted by DragunIntroResources) and never reasons about gameplay state.
    //
    // The intro hand poof is a VFX clone parented under IntroDummy/IntroPoofLeft or
    // IntroPoofRight at runtime. Its authored identity is the (collection, spriteId)
    // pair, which is declared by the pool admitted from AIAnimator.OtherVFX, so a
    // sampled clone resolves with no per-object identity. Containers without a
    // tk2d sprite are skipped; a single-frame poof simply stops emitting once the
    // clone despawns (the visual view keeps the last visible state only while a
    // record is present, so absence is the despawn signal).
    public sealed class DragunIntroSampler
    {
        private readonly List<object> identities = new List<object>();

        private readonly List<GameObject> declaredParticles;
        private sealed class IntroSamples
        {
            public readonly List<DragunIntroWire.Part> Items = new List<DragunIntroWire.Part>();
            private readonly Dictionary<int, DragunIntroWire.Part[]> arrays = new Dictionary<int, DragunIntroWire.Part[]>();
            // Advance only after validation: a failed encode must not recycle the live frame.
            private int slot;
            public void Commit() { slot ^= 1; }

            public DragunIntroWire.Part[] Snapshot()
            {
                int count = Items.Count;
                int key = count * 2 + slot;
                DragunIntroWire.Part[] buffer;
                if (!arrays.TryGetValue(key, out buffer))
                {
                    buffer = new DragunIntroWire.Part[count];
                    if (count <= DragunIntroWire.MaxParts) arrays.Add(key, buffer);
                }
                Items.CopyTo(buffer);
                return buffer;
            }
        }

        private IntroSamples introSamples = new IntroSamples();
        private readonly IntroSamples screenSamples = new IntroSamples();
        private uint sequence;

        public DragunIntroSampler(IEnumerable<GameObject> declaredParticles)
        {
            this.declaredParticles = declaredParticles == null
                ? new List<GameObject>() : new List<GameObject>(declaredParticles);
        }

        // The capture driver supplies live pool instances and explicit eye roots,
        // never the entire actor subtree already owned by B6.
        public DragunIntroWire.Frame Sample(ushort enemy, IEnumerable<GameObject> roots, bool completed)
        {
            return Sample(enemy, roots, completed, null);
        }

        // `screen` carries the host-native near-death screen snapshot (0..2 records). It is
        // only ever produced by SampleScreen inside the near-death window, so a caller that
        // does not drive a Dragun conversion keeps passing null and the lane is byte-identical
        // to the version without screen records.
        public DragunIntroWire.Frame Sample(ushort enemy, IEnumerable<GameObject> roots, bool completed,
            DragunIntroWire.Part[] screen)
        {
            byte[][] packets;
            return Sample(enemy, roots, completed, screen, out packets);
        }

        internal DragunIntroWire.Frame Sample(ushort enemy, IEnumerable<GameObject> roots, bool completed,
            DragunIntroWire.Part[] screen, out byte[][] packets)
        {
            var parts = introSamples.Items;
            parts.Clear();
            var represented = new HashSet<Renderer>();
            var sampled = new HashSet<tk2dBaseSprite>();
            var sampledParticles = new HashSet<Renderer>();
            bool alive = false;
            if (roots != null)
            {
                foreach (GameObject root in roots)
                {
                    if (root == null) continue;
                    AdditionalBraveLight light = root.GetComponent<AdditionalBraveLight>();
                    if (light != null && root.activeInHierarchy)
                    {
                        Vector3 position = light.transform.position;
                        Vector4 origin = light.CustomLightMaterial.GetVector("_LightOrigin");
                        Color32 color = light.LightColor;
                        parts.Add(new DragunIntroWire.Part {
                            Kind = DragunIntroWire.KindSpotlight, Id = (ushort)StableId(light), Flags = 1,
                            Collection = BossChildrenWire.Key(light.CustomLightMaterial.name),
                            X = position.x, Y = position.y, Z = position.z, Angle = light.LightIntensity,
                            ScaleX = light.LightRadius, ScaleY = origin.x, SpriteScaleX = origin.y,
                            R = color.r, G = color.g, B = color.b, A = color.a
                        });
                        alive = true;
                    }
                    foreach (tk2dBaseSprite sprite in root.GetComponentsInChildren<tk2dBaseSprite>(true))
                    {
                        tk2dSprite plain = sprite as tk2dSprite;
                        if (!sampled.Add(sprite)) continue;
                        if (plain == null || plain.Collection == null || plain.renderer == null)
                            throw new InvalidOperationException("Dragun effect sprite type is not represented");
                        Renderer renderer = plain.renderer;
                        represented.Add(renderer);
                        bool active = plain.enabled && renderer.enabled && plain.gameObject.activeInHierarchy;
                        if (active && !alive) alive = true;
                        uint id = StableId(plain);
                        if (id == 0) throw new InvalidOperationException("Dragun sprite exceeds part capacity");
                        DragunIntroWire.Part part = new DragunIntroWire.Part();
                        part.Kind = DragunIntroWire.KindSprite;
                        part.Id = (ushort)id;
                        part.Flags = (byte)((active ? 1 : 0) | (plain.FlipX ? 2 : 0) | (plain.FlipY ? 4 : 0)
                            | (plain.IsPerpendicular ? 8 : 0) | (plain.usesOverrideMaterial ? 16 : 0));
                        part.Sprite = (ushort)plain.spriteId;
                        part.Collection = BossChildrenWire.Key(plain.Collection.name);
                        Vector3 position = plain.transform.position;
                        Vector3 scale = plain.transform.lossyScale;
                        part.X = position.x;
                        part.Y = position.y;
                        part.Z = position.z;
                        part.Angle = plain.transform.eulerAngles.z;
                        part.ScaleX = scale.x;
                        part.ScaleY = scale.y;
                        part.SpriteScaleX = plain.scale.x;
                        part.SpriteScaleY = plain.scale.y;
                        part.Height = plain.HeightOffGround;
                        // #318/room-customAmbient: carry the authored layer so the client can pick
                        // the exact effect out of a collection that holds several of them.
                        int layer = plain.gameObject.layer;
                        part.Layer = layer >= 0 && layer < DragunIntroWire.NoLayer
                            ? (byte)layer : DragunIntroWire.NoLayer;
                        Color32 color = plain.color;
                        part.R = color.r;
                        part.G = color.g;
                        part.B = color.b;
                        part.A = color.a;
                        parts.Add(part);
                    }
                    Renderer[] renderers = root.GetComponentsInChildren<Renderer>(true);
                    foreach (Renderer renderer in renderers)
                    {
                        if (renderer == null || !renderer.enabled || !renderer.gameObject.activeInHierarchy) continue;
                        if (represented.Contains(renderer)) continue;
                        if (renderer is ParticleSystemRenderer)
                        {
                            if (sampledParticles.Add(renderer)) { SampleParticle(parts, renderer); alive = true; }
                            continue;
                        }
                        throw new InvalidOperationException("Dragun non-sprite renderer is not represented: " + renderer.name);
                    }
                }
            }

            if (!completed && screen != null)
            {
                for (int i = 0; i < screen.Length; i++)
                {
                    if (screen[i] == null) continue;
                    parts.Add(screen[i]);
                    alive = true;
                }
            }

            DragunIntroWire.Frame frame = new DragunIntroWire.Frame();
            frame.Enemy = enemy;
            if (++sequence == 0) ++sequence;
            frame.Sequence = sequence;
            // Drop inactive parts before taking the exact-length terminal snapshot.
            frame.Ended = completed && !alive;
            if (frame.Ended) parts.Clear();
            frame.Parts = introSamples.Snapshot();
            // Re-encode once so an unencodable capture (missing identity/bounds) is
            // rejected at the source instead of on the wire.
            packets = DragunIntroWire.Encode(frame, WireProtocol.Revision);
            if (packets == null)
                throw new InvalidOperationException("Dragun frame not representable");
            introSamples.Commit();
            return frame;
        }

        // The only particle roots carried are the exact authored objects admitted by
        // DragunIntroResources. An undeclared native particle renderer fails loudly so
        // an unrepresented effect cannot silently diverge; the poof itself is a sprite
        // and is handled by the sprite walk above.
        private void SampleParticle(List<DragunIntroWire.Part> parts, Renderer renderer)
        {
            GameObject effect = null;
            foreach (GameObject candidate in declaredParticles)
                if (object.ReferenceEquals(candidate, renderer.gameObject)) { effect = candidate; break; }
            if (effect == null)
                throw new InvalidOperationException("Dragun native particle renderer is not represented: " + renderer.name);
            ParticleSystem system = effect.GetComponent<ParticleSystem>();
            if (system == null)
                throw new InvalidOperationException("Dragun particle effect missing system: " + effect.name);
            uint id = StableId(effect);
            if (id == 0) throw new InvalidOperationException("Dragun particle exceeds part capacity");
            float age = system.time;
            if (float.IsNaN(age) || float.IsInfinity(age) || age < 0f)
                throw new InvalidOperationException("Dragun particle age unavailable");
            DragunIntroWire.Part part = new DragunIntroWire.Part();
            part.Kind = DragunIntroWire.KindParticle;
            part.Id = (ushort)id;
            part.Flags = (byte)((renderer.enabled && effect.activeInHierarchy) ? 1 : 0);
            part.Collection = BossChildrenWire.Key(DragunIntroWire.ParticleKeyPrefix + effect.name);
            Vector3 position = effect.transform.position;
            Vector3 scale = effect.transform.lossyScale;
            part.X = position.x;
            part.Y = position.y;
            part.Z = position.z;
            part.Angle = effect.transform.eulerAngles.z;
            part.AngleX = effect.transform.eulerAngles.x;
            part.AngleY = effect.transform.eulerAngles.y;
            part.ScaleX = scale.x;
            part.ScaleY = scale.y;
            part.ScaleZ = scale.z;
            part.SpriteScaleX = 0f;
            part.SpriteScaleY = 0f;
            part.Height = 0f;
            int layer = effect.layer;
            part.Layer = layer >= 0 && layer < DragunIntroWire.NoLayer
                ? (byte)layer : DragunIntroWire.NoLayer;
            part.Age = age;
            part.Seed = system.randomSeed;
            parts.Add(part);
        }

        // Stable per-frame ids: ids 1/2 are reserved for the fixed screen records, so a
        // sprite/particle identity starts at 3. Ids are otherwise the index into the
        // identity list (appended on first sight); both kinds share the list so they never
        // collide.
        private uint StableId(object owner)
        {
            for (int i = 0; i < identities.Count; i++)
                if (object.ReferenceEquals(identities[i], owner)) return (uint)(i + 3);
            if (identities.Count + 2 >= DragunIntroWire.MaxParts) return 0;
            identities.Add(owner);
            return (uint)(identities.Count + 2);
        }

        // Host: snapshot the native screen state that only the Dragun near-death conversion
        // writes (decompiled/DraGunController.cs:421,439 white flashes;
        // decompiled/DragunCracktonMap.cs:42-58 ambient lift). Outside the window this returns
        // null so the lane never competes with the 0xAF death view or unrelated screen fades.
        public DragunIntroWire.Part[] SampleScreen(AIActor actor)
        {
            if (actor == null) return null;
            DraGunController controller = actor.GetComponent<DraGunController>();
            if (controller == null || (!controller.IsNearDeath && !controller.IsTransitioning)) return null;
            var parts = screenSamples.Items;
            parts.Clear();
            Color ambient = RenderSettings.ambientLight;
            DragunIntroWire.Part screenAmbient = new DragunIntroWire.Part();
            screenAmbient.Kind = DragunIntroWire.KindAmbient;
            screenAmbient.Id = DragunIntroWire.ScreenAmbientId;
            screenAmbient.Flags = 1;
            screenAmbient.Collection = 1u;
            screenAmbient.X = ambient.r;
            screenAmbient.Y = ambient.g;
            screenAmbient.Z = ambient.b;
            screenAmbient.Angle = 0f;
            try
            {
                Dungeonator.RoomHandler room = actor.ParentRoom;
                if (room != null && room.area != null && room.area.runtimePrototypeData != null
                    && room.area.runtimePrototypeData.usesCustomAmbient) screenAmbient.Angle = 1f;
            }
            catch (Exception) { }
            parts.Add(screenAmbient);
            Pixelator pixelator = Pixelator.HasInstance ? Pixelator.Instance : null;
            // FadeColor reads the fade material; a low shader-quality client has none, and the
            // getter is unguarded, so the material is the liveness test for this record.
            if (pixelator != null && pixelator.FadeMaterial != null)
            {
                DragunIntroWire.Part screenFade = new DragunIntroWire.Part();
                screenFade.Kind = DragunIntroWire.KindFade;
                screenFade.Id = DragunIntroWire.ScreenFadeId;
                screenFade.Flags = 1;
                screenFade.Collection = 1u;
                screenFade.X = pixelator.fade;
                Color fade = pixelator.FadeColor;
                screenFade.Y = fade.r;
                screenFade.Z = fade.g;
                screenFade.Angle = fade.b;
                screenFade.ScaleX = fade.a;
                parts.Add(screenFade);
            }
            var result = screenSamples.Snapshot();
            screenSamples.Commit();
            return result;
        }
    }
}
