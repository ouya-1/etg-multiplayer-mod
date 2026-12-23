using System;
using System.Collections.Generic;
using UnityEngine;

namespace EtgMultiplayer
{
    public static class PastSceneCapture
    {
        // w36：`_EmissivePower` / `_EmissiveColorPower` 之前不在这份名单里，客机新建材质保持
        // shader 默认值 0。巨型激光用的 `Brave/LitTk2dCustomFalloffTiltedCutoutEmissive`
        // 输出几乎全靠 emissive 项，主机读到 17.0 时客机是 0.0，于是同一份几何/贴图在客机上
        // 只剩一块不发光的基础色（用户截图 2026-11-08 直接看到的就是这个）。
        public static readonly string[] FloatProperties = { "_PositionX", "_PositionY", "_SkyBoost", "_CurvePower",
            "_DitherCohesionFactor", "_StepValue", "_Displacement", "_Gain", "_Brightness", "_DistortProgress",
            "_Saturation", "_LetterboxFrac", "_VignettePower", "_Tubiness", "_FreezeFramePower",
            "_EmissivePower", "_EmissiveColorPower" };
        public static readonly string[] VectorProperties = { "_Color", "_OverrideColor", "_LocalTime", "_WaveCenter",
            "_SaturationColor", "_MainTex_ST", "_FadeColor" };
        public static readonly string[] TextureProperties = { "_EeveeTex", "_NoiseTex", "_AddlTex" };

        public static PastSceneWire.MaterialState ReadMaterial(Material material)
        {
            return ReadMaterial(material, null);
        }

        // #619：tk2d 图集纹理不能用 `material.mainTexture.name` 当身份。
        // 2026-11-08 直读全部 asset bundle：
        //   - **303 张 Texture2D 叫 `atlas0`**，其中 126 张的容器路径都以 `.../atlas0.png`
        //     结尾，只差目录（光束那张是
        //     `assets/sprites/enemies/boss_final_pilot_collection data/atlas0.png`）。
        //   - 304 个 `tk2dSpriteCollectionData` 的 `spriteCollectionName` **全部唯一**，
        //     且 `allowMultipleAtlases` 全为 false、每个 collection 只有一张 `textures`。
        // 所以「名字 → 纹理」是多对一，客机会捞到 303 张里的任意一张：UV 相同、像素无关，
        // 巨型激光于是画成重复菱形，而主机是连续渐变（用户截图 2026-11-08 第四组）。
        // 改用 collection 名——它唯一，且客机启动时 `shared_auto_002` 等 6 个 bundle
        // 就在 `ResourceManager.BundlePrereqs` 里无条件加载，找得到同一个 collection。
        public static PastSceneWire.MaterialState ReadMaterial(Material material, Renderer owner)
        {
            if (material == null) return new PastSceneWire.MaterialState();
            List<PastSceneWire.Property> properties = new List<PastSceneWire.Property>();
            foreach (string name in FloatProperties)
                if (material.HasProperty(name)) properties.Add(new PastSceneWire.Property { Name = name, Type = 0,
                    Values = new[] { material.GetFloat(name) } });
            foreach (string name in VectorProperties)
                if (material.HasProperty(name))
                {
                    Vector4 value = material.GetVector(name);
                    properties.Add(new PastSceneWire.Property { Name = name, Type = 1,
                        Values = new[] { value.x, value.y, value.z, value.w } });
                }
            foreach (string name in TextureProperties)
                if (material.HasProperty(name))
                {
                    Texture value = material.GetTexture(name);
                    properties.Add(new PastSceneWire.Property { Name = name, Type = 2, Texture = value != null ? value.name : "" });
                }
            string mainTextureName = material.mainTexture != null ? material.mainTexture.name : "";
            tk2dBaseSprite sprite = owner != null ? owner.GetComponent<tk2dBaseSprite>() : null;
            tk2dSpriteCollectionData collection = sprite != null ? sprite.Collection : null;
            string collectionName = collection != null ? collection.spriteCollectionName : "";
            bool collectionIsTransient = collection != null && collection.Transient;
            tk2dSpriteFromTexture spriteFromTexture = null;
            if (owner != null && (collection == null || collectionIsTransient
                || (!string.IsNullOrEmpty(collectionName)
                    && collectionName.StartsWith(SpriteFromTexturePrefix, StringComparison.Ordinal))))
                spriteFromTexture = owner.GetComponent<tk2dSpriteFromTexture>();
            string sftTextureName = spriteFromTexture != null && spriteFromTexture.texture != null
                ? spriteFromTexture.texture.name : "";
            string texture = ResolveMaterialTextureKey(
                mainTextureName,
                collectionName,
                collectionIsTransient,
                spriteFromTexture != null,
                sftTextureName);
            return new PastSceneWire.MaterialState { Shader = material.shader != null ? material.shader.name : "",
                Texture = texture,
                Keywords = material.shaderKeywords, Properties = properties.ToArray() };
        }

        // #20261210-r2 #08: preserve static tk2d spriteCollectionName (avoiding "atlas0" collisions),
        // but for dynamic tk2dSpriteFromTexture / Transient collections emit the underlying Texture name
        // instead of the transient "SpriteFromTexture <name>" collection name.
        public const string SpriteFromTexturePrefix = "SpriteFromTexture ";

        public static string ResolveMaterialTextureKey(string mainTextureName, string collectionName,
            bool collectionIsTransient, bool hasSpriteFromTexture, string spriteFromTextureName)
        {
            bool hasSftPrefix = !string.IsNullOrEmpty(collectionName)
                && collectionName.StartsWith(SpriteFromTexturePrefix, StringComparison.Ordinal);
            bool isSpriteFromTexture = hasSpriteFromTexture || hasSftPrefix;
            if (isSpriteFromTexture)
            {
                if (!string.IsNullOrEmpty(spriteFromTextureName)) return spriteFromTextureName;
                if (!string.IsNullOrEmpty(mainTextureName)) return mainTextureName;
                if (hasSftPrefix && collectionName.Length > SpriteFromTexturePrefix.Length)
                    return collectionName.Substring(SpriteFromTexturePrefix.Length);
                return "";
            }
            if (collectionIsTransient)
            {
                // Preserve collectionName for transient third-party Mod atlases whose mainTexture is
                // empty or generic ("atlas0", "atlas1", ...) to avoid multi-atlas name collisions.
                bool genericAtlas = string.IsNullOrEmpty(mainTextureName)
                    || mainTextureName.StartsWith("atlas", StringComparison.OrdinalIgnoreCase);
                if (!genericAtlas) return mainTextureName;
            }
            if (!string.IsNullOrEmpty(collectionName)) return collectionName;
            return mainTextureName ?? "";
        }

        public static PastSceneWire.Frame ReadRenderer(Renderer renderer, uint id, string source)
        {
            Vector3 position = renderer.transform.position;
            Vector3 rotation = renderer.transform.eulerAngles;
            Vector3 scale = renderer.transform.lossyScale;
            PastSceneWire.Frame frame = new PastSceneWire.Frame { Kind = PastSceneWire.Mesh, Id = id, Source = source,
                Visible = renderer.enabled && renderer.gameObject.activeInHierarchy, Layer = renderer.gameObject.layer,
                SortingLayer = renderer.sortingLayerID, SortingOrder = renderer.sortingOrder,
                Values = new[] { position.x, position.y, position.z, rotation.x, rotation.y, rotation.z, scale.x, scale.y, scale.z } };
            ParticleSystem system = renderer.GetComponent<ParticleSystem>();
            if (system != null)
            {
                frame.Kind = PastSceneWire.Particles;
                ParticleSystem.Particle[] particles = new ParticleSystem.Particle[system.particleCount];
                int count = system.GetParticles(particles);
                frame.Vertices = new float[count * 10];
                frame.Colors = new byte[count * 4];
                for (int index = 0; index < count; index++)
                {
                    ParticleSystem.Particle particle = particles[index];
                    Vector3 point = particle.position;
                    ParticleSystem.MainModule main = system.main;
                    if (main.simulationSpace == ParticleSystemSimulationSpace.Local) point = system.transform.TransformPoint(point);
                    else if (main.simulationSpace == ParticleSystemSimulationSpace.Custom && main.customSimulationSpace != null)
                        point = main.customSimulationSpace.TransformPoint(point);
                    int offset = index * 10;
                    frame.Vertices[offset] = point.x; frame.Vertices[offset + 1] = point.y; frame.Vertices[offset + 2] = point.z;
                    frame.Vertices[offset + 3] = particle.GetCurrentSize(system);
                    frame.Vertices[offset + 4] = particle.rotation;
                    frame.Vertices[offset + 5] = particle.startLifetime;
                    frame.Vertices[offset + 6] = particle.remainingLifetime;
                    frame.Vertices[offset + 7] = particle.randomSeed & 65535;
                    frame.Vertices[offset + 8] = particle.randomSeed >> 16;
                    frame.Vertices[offset + 9] = (int)main.scalingMode;
                    Color32 color = particle.GetCurrentColor(system);
                    frame.Colors[index * 4] = color.r; frame.Colors[index * 4 + 1] = color.g;
                    frame.Colors[index * 4 + 2] = color.b; frame.Colors[index * 4 + 3] = color.a;
                }
                frame.Materials = new[] { ReadMaterial(renderer.sharedMaterial, renderer) };
                return frame;
            }
            MeshFilter filter = renderer.GetComponent<MeshFilter>();
            Mesh mesh = filter != null ? filter.sharedMesh : null;
            if (mesh == null) return null;
            Vector3[] vertices = mesh.vertices;
            Vector2[] uv = mesh.uv;
            Vector2[] uv2 = mesh.uv2;
            Vector3[] normals = mesh.normals;
            Color32[] colors = mesh.colors32;
            frame.Vertices = new float[vertices.Length * 3];
            frame.Uv = new float[vertices.Length * 2];
            frame.Uv2 = new float[uv2.Length * 2];
            frame.Normals = new float[normals.Length * 3];
            frame.Colors = new byte[colors.Length * 4];
            for (int index = 0; index < vertices.Length; index++)
            {
                frame.Vertices[index * 3] = vertices[index].x;
                frame.Vertices[index * 3 + 1] = vertices[index].y;
                frame.Vertices[index * 3 + 2] = vertices[index].z;
                if (index < uv.Length) { frame.Uv[index * 2] = uv[index].x; frame.Uv[index * 2 + 1] = uv[index].y; }
            }
            for (int index = 0; index < uv2.Length; index++) { frame.Uv2[index * 2] = uv2[index].x; frame.Uv2[index * 2 + 1] = uv2[index].y; }
            for (int index = 0; index < normals.Length; index++)
            {
                frame.Normals[index * 3] = normals[index].x;
                frame.Normals[index * 3 + 1] = normals[index].y;
                frame.Normals[index * 3 + 2] = normals[index].z;
            }
            for (int index = 0; index < colors.Length; index++)
            {
                frame.Colors[index * 4] = colors[index].r; frame.Colors[index * 4 + 1] = colors[index].g;
                frame.Colors[index * 4 + 2] = colors[index].b; frame.Colors[index * 4 + 3] = colors[index].a;
            }
            Material[] materials = renderer.sharedMaterials;
            frame.Triangles = new int[mesh.subMeshCount][];
            frame.Materials = new PastSceneWire.MaterialState[mesh.subMeshCount];
            for (int submesh = 0; submesh < mesh.subMeshCount; submesh++)
            {
                frame.Triangles[submesh] = mesh.GetTriangles(submesh);
                frame.Materials[submesh] = ReadMaterial(materials[Math.Min(submesh, materials.Length - 1)], renderer);
            }
            return frame;
        }

        public static void ApplyMaterial(Material target, PastSceneWire.MaterialState state, Func<string, Texture> resolve)
        {
            if (state.Keywords != null && state.Keywords.Length > 0)
                target.shaderKeywords = state.Keywords;
            else
            {
                string[] existing = target.shaderKeywords;
                if (existing != null && existing.Length > 0) target.shaderKeywords = state.Keywords;
            }
            if (state.Texture != "") target.mainTexture = resolve(state.Texture);
            foreach (PastSceneWire.Property property in state.Properties)
            {
                if (property.Type == 0) target.SetFloat(property.Name, property.Values[0]);
                else if (property.Type == 1) target.SetVector(property.Name,
                    new Vector4(property.Values[0], property.Values[1], property.Values[2], property.Values[3]));
                else target.SetTexture(property.Name, property.Texture != "" ? resolve(property.Texture) : null);
            }
        }
    }

    public sealed class PastSceneVisual : IDisposable
    {
        // #619：主机那两道巨型激光在客机上没有。要分清「没发」「发了没建」「建了不可见」，
        // 先把这条 view 对应的 Source 留着，诊断时按前缀筛。
        public readonly string Source;
        public bool RogueBeamDamaging { get; private set; }
        public Mesh CurrentMesh { get { return mesh; } }
        public Transform RootTransform { get { return root != null ? root.transform : null; } }
        public bool RendererEnabled { get { return renderer != null && renderer.enabled; } }
        private readonly GameObject root;
        private readonly Mesh mesh;
        private readonly Renderer renderer;
        private readonly ParticleSystem system;
        private readonly GameObject container;
        private readonly Func<string, Texture> resolve;
        private Material[] materials = new Material[0];
        private string[] shaders = new string[0];
        private readonly List<Vector3> scratchVertices = new List<Vector3>();
        private readonly List<Vector2> scratchUv = new List<Vector2>();
        private readonly List<Vector2> scratchUv2 = new List<Vector2>();
        private readonly List<Color32> scratchColors = new List<Color32>();
        private readonly List<Vector3> scratchNormals = new List<Vector3>();
        private ParticleSystem.Particle[] scratchParticles = new ParticleSystem.Particle[0];
        private static readonly SceneAssetCache<string, Shader> pastSceneShaders = new SceneAssetCache<string, Shader>();
        // #619：`ShaderCache.Acquire` 返回 `Shader.Find(name)`，找不到就是 null，
        // `new Material(null)` 不抛但材质是坏的，此后每帧 `ApplyMaterial` 都 NRE
        // （w25 实测 22,857 次、间隔恒定 14 行）。这里只记录"哪些 shader 名在客机取不到"，
        // 由调用方一次性打出来；正常路径不产生任何额外动作。
        private static readonly HashSet<string> missingShaders = new HashSet<string>();

        public static string[] TakeMissingShaderNames()
        {
            string[] names = new string[missingShaders.Count];
            missingShaders.CopyTo(names);
            missingShaders.Clear();
            return names;
        }

        // #619：三个 shader 名取不到（Standard / tk2d/LitCutoutVertexColor /
        // Particles/Alpha Blended Premultiply），但不知道它们属于哪几条 view，
        // 所以没法判断画面上少了什么。这里把「缺这个 shader 的 view」一并记住。
        private static readonly List<string> missingShaderOwners = new List<string>();

        public static string[] TakeMissingShaderOwners()
        {
            string[] names = missingShaderOwners.ToArray();
            missingShaderOwners.Clear();
            return names;
        }

        // `ShaderCache.Acquire` 只做 `Shader.Find(name)`，而 `Shader.Find` 只认得**已经加载**
        // 的 shader。结局隧道用的 `Standard` / `tk2d/LitCutoutVertexColor` /
        // `Particles/Alpha Blended Premultiply` 在客机那一刻没有任何对象引用，于是取不到，
        // 建出来的材质缺 shader，Unity 画成洋红（用户截图 2026-11-08）。
        // 这里在 `Shader.Find` 失败后到全量已加载资源里按名字捞一次——已加载但未被
        // `Shader.Find` 索引到的情况能救回来；确实没加载的仍然返回 null，行为不变。
        internal static string[] FallbackShadersFor(string name)
        {
            if (name == "Particles/Multiply")
                return new string[] { "Mobile/Particles/Multiply", "Legacy Shaders/Particles/Multiply", "Particles/Multiply (Double)" };
            if (name == "Mobile/Particles/Multiply")
                return new string[] { "Particles/Multiply", "Legacy Shaders/Particles/Multiply", "Particles/Multiply (Double)" };
            return null;
        }

        private static Shader FindExactLoadedShader(string name)
        {
            if (string.IsNullOrEmpty(name)) return null;
            Shader shader = ShaderCache.Acquire(name);
            if (shader == null)
                foreach (Shader candidate in Resources.FindObjectsOfTypeAll<Shader>())
                    if (candidate != null && candidate.name == name) { shader = candidate; break; }
            return shader;
        }

        internal static Shader FindLoadedShader(string name)
        {
            if (string.IsNullOrEmpty(name)) return null;
            float now = Time.unscaledTime;
            Shader shader;
            if (pastSceneShaders.TryGet(name, now, out shader))
            {
                if (shader != null) return shader;
            }
            else
            {
                shader = FindExactLoadedShader(name);
                pastSceneShaders.Record(name, shader, now);
                if (shader != null) return shader;
            }
            // Exact shader is not loaded yet; try blend-compatible Multiply fallbacks
            // without poisoning pastSceneShaders[name] so a late-loaded exact shader still wins.
            string[] fallbacks = FallbackShadersFor(name);
            if (fallbacks != null)
            {
                for (int i = 0; i < fallbacks.Length; i++)
                {
                    string fb = fallbacks[i];
                    if (fb == name) continue;
                    Shader fbShader;
                    if (!pastSceneShaders.TryGet(fb, now, out fbShader))
                    {
                        fbShader = FindExactLoadedShader(fb);
                        pastSceneShaders.Record(fb, fbShader, now);
                    }
                    if (fbShader != null) return fbShader;
                }
            }
            return null;
        }

        internal static void ClearShaderCache()
        {
            pastSceneShaders.Clear();
            missingShaders.Clear();
            missingShaderOwners.Clear();
        }

        // #619：客机被主机推进 Past 楼层时会再加载一次自己的场景，Unity 随即销毁这些
        // 未挂 DontDestroyOnLoad 的 root；`pastSceneViews` 仍持有条目，字典查得到就复用，
        // 于是此后每一帧 `root.layer = ...` 都抛 NRE，画面一帧也没写进去（w19/w22/w23/w24
        // 各 9 万次）。这里只回答"还活着吗"，重建由调用方决定。
        public bool IsAlive()
        {
            return root != null;
        }

        public PastSceneVisual(PastSceneWire.Frame frame, ParticleSystem template, Func<string, Texture> resolve)
        {
            this.resolve = resolve;
            Source = frame.Source;
            if (frame.Kind == PastSceneWire.Particles && template != null)
            {
                container = new GameObject("EtgmPastParticleContainer_" + frame.Id);
                container.SetActive(false);
                root = UnityEngine.Object.Instantiate(template.gameObject, container.transform);
                root.name = "EtgmPastParticles_" + frame.Id;
                foreach (MonoBehaviour behaviour in root.GetComponentsInChildren<MonoBehaviour>(true))
                    UnityEngine.Object.DestroyImmediate(behaviour);
                while (root.transform.childCount > 0) UnityEngine.Object.DestroyImmediate(root.transform.GetChild(0).gameObject);
                system = root.GetComponent<ParticleSystem>();
            }
            else
            {
                root = new GameObject("EtgmPastScene_" + frame.Id);
                if (frame.Kind == PastSceneWire.Particles) system = root.AddComponent<ParticleSystem>();
            }
            if (system != null)
            {
                var main = system.main;
                main.playOnAwake = false;
                main.simulationSpace = ParticleSystemSimulationSpace.World;
                var emission = system.emission; emission.enabled = false;
                var shape = system.shape; shape.enabled = false;
                var color = system.colorOverLifetime; color.enabled = false;
                var colorSpeed = system.colorBySpeed; colorSpeed.enabled = false;
                var size = system.sizeOverLifetime; size.enabled = false;
                var sizeSpeed = system.sizeBySpeed; sizeSpeed.enabled = false;
                var rotation = system.rotationOverLifetime; rotation.enabled = false;
                var rotationSpeed = system.rotationBySpeed; rotationSpeed.enabled = false;
                var velocity = system.velocityOverLifetime; velocity.enabled = false;
                var force = system.forceOverLifetime; force.enabled = false;
                var collision = system.collision; collision.enabled = false;
                var subEmitters = system.subEmitters; subEmitters.enabled = false;
                var noise = system.noise; noise.enabled = false;
                system.Stop(false); system.Clear(false); system.Pause(false);
                renderer = system.GetComponent<ParticleSystemRenderer>();
                if (container != null) container.SetActive(true);
            }
            else
            {
                mesh = new Mesh();
                mesh.MarkDynamic();
                root.AddComponent<MeshFilter>().sharedMesh = mesh;
                renderer = root.AddComponent<MeshRenderer>();
            }
        }

        public void Apply(PastSceneWire.Frame frame)
        {            root.layer = frame.Layer;
            root.transform.position = new Vector3(frame.Values[0], frame.Values[1], frame.Values[2]);
            root.transform.rotation = Quaternion.Euler(frame.Values[3], frame.Values[4], frame.Values[5]);
            root.transform.localScale = new Vector3(frame.Values[6], frame.Values[7], frame.Values[8]);
            renderer.sortingLayerID = frame.SortingLayer;
            renderer.sortingOrder = frame.SortingOrder;
            bool replace = materials.Length != frame.Materials.Length;
            if (!replace)
                for (int index = 0; index < shaders.Length; index++) if (shaders[index] != frame.Materials[index].Shader) replace = true;
            if (replace)
            {
                foreach (Material material in materials) UnityEngine.Object.Destroy(material);
                materials = new Material[frame.Materials.Length];
                shaders = new string[materials.Length];
                for (int index = 0; index < materials.Length; index++) shaders[index] = frame.Materials[index].Shader;
            }
            bool materialChanged = replace;
            for (int index = 0; index < materials.Length; index++)
            {
                if (materials[index] == null)
                {
                    Shader shader = FindLoadedShader(shaders[index]);
                    if (shader != null) { materials[index] = new Material(shader); materialChanged = true; }
                    else if (replace) { missingShaders.Add(shaders[index]); missingShaderOwners.Add(Source + ":" + shaders[index]); }
                }
                if (materials[index] != null) PastSceneCapture.ApplyMaterial(materials[index], frame.Materials[index], resolve);
            }
            if (materialChanged) renderer.sharedMaterials = materials;
            if (system != null)
            {
                int count = frame.Vertices.Length / 10;
                var main = system.main; main.maxParticles = Math.Max(1, count);
                main.scalingMode = ParticleSystemScalingMode.Shape;
                if (scratchParticles.Length < count)
                    scratchParticles = new ParticleSystem.Particle[Math.Max(count, scratchParticles.Length * 2)];
                for (int index = 0; index < count; index++)
                {
                    int offset = index * 10;
                    scratchParticles[index] = new ParticleSystem.Particle { position = new Vector3(frame.Vertices[offset],
                        frame.Vertices[offset + 1], frame.Vertices[offset + 2]), startSize = frame.Vertices[offset + 3],
                        rotation = frame.Vertices[offset + 4], startLifetime = frame.Vertices[offset + 5],
                        remainingLifetime = frame.Vertices[offset + 6], randomSeed = (uint)frame.Vertices[offset + 7]
                            | ((uint)frame.Vertices[offset + 8] << 16), startColor = new Color32(frame.Colors[index * 4],
                            frame.Colors[index * 4 + 1], frame.Colors[index * 4 + 2], frame.Colors[index * 4 + 3]) };
                }
                system.SetParticles(scratchParticles, count);
                system.Pause(false);
            }
            else
            {
                int count = frame.Vertices.Length / 3;
                int uv2Count = frame.Uv2.Length / 2;
                int colorCount = frame.Colors.Length / 4;
                int normalCount = frame.Normals.Length / 3;
                scratchVertices.Clear();
                scratchUv.Clear();
                scratchUv2.Clear();
                scratchColors.Clear();
                scratchNormals.Clear();
                for (int index = 0; index < count; index++)
                {
                    scratchVertices.Add(new Vector3(frame.Vertices[index * 3], frame.Vertices[index * 3 + 1], frame.Vertices[index * 3 + 2]));
                    scratchUv.Add(new Vector2(frame.Uv[index * 2], frame.Uv[index * 2 + 1]));
                }
                for (int index = 0; index < colorCount; index++) scratchColors.Add(new Color32(frame.Colors[index * 4],
                    frame.Colors[index * 4 + 1], frame.Colors[index * 4 + 2], frame.Colors[index * 4 + 3]));
                for (int index = 0; index < normalCount; index++) scratchNormals.Add(new Vector3(frame.Normals[index * 3],
                    frame.Normals[index * 3 + 1], frame.Normals[index * 3 + 2]));
                for (int index = 0; index < uv2Count; index++) scratchUv2.Add(new Vector2(frame.Uv2[index * 2], frame.Uv2[index * 2 + 1]));
                mesh.Clear(false);
                mesh.SetVertices(scratchVertices);
                mesh.SetUVs(0, scratchUv);
                if (uv2Count > 0) mesh.SetUVs(1, scratchUv2);
                if (colorCount > 0) mesh.SetColors(scratchColors);
                if (normalCount > 0) mesh.SetNormals(scratchNormals);
                mesh.subMeshCount = frame.Triangles.Length;
                for (int submesh = 0; submesh < frame.Triangles.Length; submesh++) mesh.SetTriangles(frame.Triangles[submesh], submesh, false);
                mesh.RecalculateBounds();
            }
            renderer.enabled = frame.Visible;
            RogueBeamDamaging = frame.Visible && frame.Text == "rogue-beam-firing" && mesh != null;
        }

        // 诊断用：这条 view 当前的名字与可见/材质状态，一行读完。
        public string Describe()
        {
            if (root == null) return Source + "=dead";
            int slots = 0, missing = 0;
            foreach (Material material in materials) { slots++; if (material == null) missing++; }
            // w34：几何/可见性/材质槽/位置/layer/sorting 全部与主机逐项相同，画面仍然是空的。
            // 材质属性是最后一块没读过的：`BasicBeamController.ChangeTintColorShader`
            // （`decompiled/BasicBeamController.cs:2229-2246`）读写 `_EmissivePower` /
            // `_EmissiveColorPower`，而 `PastSceneCapture` 的属性名单里**没有这两个**。
            // 这里把 shader 名与几个关键属性的实际值一起读出来。
            Material first = materials.Length > 0 ? materials[0] : null;
            string shader = first != null && first.shader != null ? first.shader.name : "-";
            Vector3 position = root.transform.position;
            return Source + "=on:" + (renderer != null && renderer.enabled ? 1 : 0)
                + ":v" + (renderer != null && renderer.enabled && root.activeInHierarchy ? 1 : 0)
                + ":m" + slots + "/" + missing
                + ":g" + (mesh != null && mesh.vertices.Length > 0
                    ? mesh.vertices.Length + "/" + (mesh.subMeshCount > 0 ? mesh.GetTriangles(0).Length : 0) : "0")
                // 顶点数相同不代表铺开得一样远：`tk2dTiledSprite` 的网格按 `dimensions` 现算，
                // 顶点都塌在原点时数量不变、长度却是 0。这里读实际包围盒。
                + ":b" + (mesh != null ? mesh.bounds.size.x.ToString("F1") + "x" + mesh.bounds.size.y.ToString("F1") : "0")
                + ":L" + root.layer + ":" + (renderer != null ? renderer.sortingLayerID : 0)
                + ":" + (renderer != null ? renderer.sortingOrder : 0)
                + ":s{" + shader + "}"
                + ":e" + (first != null && first.HasProperty("_EmissivePower") ? first.GetFloat("_EmissivePower").ToString("F1") : "n/a")
                + ":c" + (first != null && first.HasProperty("_Color")
                    ? first.GetVector("_Color").w.ToString("F2") : "n/a")
                + ":o" + (first != null && first.HasProperty("_OverrideColor")
                    ? first.GetVector("_OverrideColor").w.ToString("F2") : "n/a")
                + ":t" + (first != null && first.mainTexture != null ? first.mainTexture.name : "none")
                // 303 张纹理都叫 `atlas0`，名字无法区分取到了哪一张。尺寸可以：
                // `Boss_Final_Pilot_Collection` 的图集是 1024×1024，而 303 张里
                // 只有 20 张是这个尺寸。两端一致才说明客机真的用了同一张。
                + ":ts" + (first != null && first.mainTexture != null
                    ? first.mainTexture.width + "x" + first.mainTexture.height : "0x0")
                + ":p(" + (int)position.x + "," + (int)position.y + "," + (int)position.z + ")";
        }

        public void Dispose()
        {
            foreach (Material material in materials) UnityEngine.Object.Destroy(material);
            if (mesh != null) UnityEngine.Object.Destroy(mesh);
            UnityEngine.Object.Destroy(root);
            if (container != null) UnityEngine.Object.Destroy(container);
        }
    }
}
