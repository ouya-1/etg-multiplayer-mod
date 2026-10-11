using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using FullSerializer;
using UnityEngine;

public sealed partial class RealPlayProbe
{
    [Serializable]
    private sealed class ProjectileVisualCapture
    {
        public int schema = 4, frame, floor, totalStates, omittedStates;
        public int localPlayerTotal, localPlayerOmitted, teammateTotal, teammateOmitted;
        public float unityTime, unityUnscaledTime;
        public Vector4 shaderGlobalTime;
        public long tick, frequency;
        public string requestedImage, sampledUtc, role, error, localPlayerError, teammateError;
        public ProjectileVisualRow[] rows, localPlayerRows, teammateRows;
    }
    [Serializable]
    private sealed class ProjectileVisualRow
    {
        public uint id, stateSequence;
        public int owner, kind, template, module, variant, wireSpriteId, spriteId;
        public string projectile, collection, sprite, error;
        public bool active, rendererEnabled, overrideMaterial, blackBullet;
        public Vector3 position;
        public Color color;
        public Vector2[] uvs;
        public ProjectileVisualMaterial material, definitionMaterial;
    }
    [Serializable]
    private sealed class ProjectileVisualMaterial
    {
        public string name, shader, texture;
        public string[] keywords;
        public ProjectileVisualProperty[] properties;
    }
    [Serializable]
    private sealed class ProjectileVisualProperty
    {
        public string name, texture;
        public Color color;
        public float scalar;
    }

    [Serializable]
    private sealed class EnemyVisualCapture
    {
        public int schema = 1, frame, floor, totalSprites, omittedSprites;
        public string requestedImage, sampledUtc, role, error;
        public float unityUnscaledTime;
        public int cameraMask;
        public Vector3 cameraPosition, cameraAngles;
        public EnemyVisualRow[] rows;
    }

    [Serializable]
    private sealed class EnemyVisualRow
    {
        public int enemyId, spriteId, layer, sortingLayer, sortingOrder, renderQueue, vertexCount;
        public string kind, guid, path, collection, sprite, error;
        public bool active, enabled, rendererEnabled, rendererVisible, cameraLayerVisible;
        public bool perpendicular, overrideMaterial, flipX, flipY, ignoresTiltworldDepth;
        public float height;
        public Vector2 dimensions;
        public Vector3 position, angles, scale, boundsCenter, boundsSize;
        public Vector3[] worldVertices, viewportVertices;
        public Color color;
        public ProjectileVisualMaterial material;
    }

    private static ProjectileVisualMaterial ReadProjectileVisualMaterial(Material material)
    {
        if (material == null) return null;
        Texture mainTexture = material.HasProperty("_MainTex") ? material.GetTexture("_MainTex") : null;
        ProjectileVisualMaterial result = new ProjectileVisualMaterial {
            name = material.name, shader = material.shader == null ? null : material.shader.name,
            texture = mainTexture == null ? null : mainTexture.name,
            keywords = material.shaderKeywords
        };
        List<ProjectileVisualProperty> properties = new List<ProjectileVisualProperty>();
        foreach (string name in new string[] { "_Color", "_OverrideColor", "_EmissiveColor", "_CrackBaseColor" })
            if (material.HasProperty(name))
                properties.Add(new ProjectileVisualProperty { name = name, color = material.GetColor(name) });
        foreach (string name in new string[] { "_BlackBullet", "_EmissivePower", "_EmissiveColorPower",
            "_HueShift", "_TimeHueShiftFactor", "_SaturationShift", "_ValueShift", "_CharAmount", "_CrackAmount", "_ReflectionYOffset" })
            if (material.HasProperty(name))
                properties.Add(new ProjectileVisualProperty { name = name, scalar = material.GetFloat(name) });
        foreach (string name in new string[] { "_PaletteTex", "_PaletteTexture", "_CracksTex" })
            if (material.HasProperty(name))
            {
                Texture texture = material.GetTexture(name);
                properties.Add(new ProjectileVisualProperty { name = name, texture = texture == null ? null : texture.name });
            }
        result.properties = properties.ToArray();
        return result;
    }

    private ProjectileVisualCapture ReadProjectileVisuals(string image)
    {
        ProjectileVisualCapture capture = new ProjectileVisualCapture {
            requestedImage = Path.GetFileName(image), sampledUtc = DateTimeOffset.Now.ToString("o"),
            frame = Time.frameCount, floor = GameManager.Instance.CurrentFloor, role = role,
            unityTime = Time.time, unityUnscaledTime = Time.unscaledTime,
            shaderGlobalTime = Shader.GetGlobalVector("_Time"),
            tick = System.Diagnostics.Stopwatch.GetTimestamp(), frequency = System.Diagnostics.Stopwatch.Frequency
        };
        List<ProjectileVisualRow> rows = new List<ProjectileVisualRow>();
        try
        {
            IDictionary states = Field<IDictionary>(role == "A" ? "hostProjectiles" : "remoteProjectiles");
            capture.totalStates = states.Count;
            foreach (DictionaryEntry entry in states)
            {
                if (rows.Count >= 256) break;
                ProjectileVisualRow row = new ProjectileVisualRow { id = (uint)entry.Key };
                rows.Add(row);
                try
                {
                    object state = entry.Value;
                    row.stateSequence = Member<uint>(state, "sequence");
                    row.owner = Member<int>(state, "owner");
                    row.kind = Member<byte>(state, "kind");
                    row.template = Member<ushort>(state, "template");
                    row.module = Member<byte>(state, "module");
                    row.variant = Member<byte>(state, "variant");
                    row.wireSpriteId = Member<ushort>(state, "spriteId");
                    Projectile projectile = Member<Projectile>(state, "projectile");
                    if (projectile == null) { row.error = "missing-or-destroyed projectile"; continue; }
                    row.projectile = projectile.name;
                    row.position = projectile.transform.position;
                    row.active = projectile.gameObject.activeInHierarchy;
                    row.blackBullet = projectile.IsBlackBullet;
                    tk2dBaseSprite sprite = projectile.sprite;
                    if (sprite == null) { row.error = "missing sprite"; continue; }
                    ReadProjectileVisualSprite(row, sprite);
                }
                catch (Exception error) { row.error = error.ToString(); }
            }
            capture.omittedStates = states.Count - rows.Count;
        }
        catch (Exception error) { capture.error = error.ToString(); }
        capture.rows = rows.ToArray();
        capture.localPlayerRows = ReadPlayerProjectileVisuals(true, out capture.localPlayerTotal,
            out capture.localPlayerOmitted, out capture.localPlayerError);
        capture.teammateRows = ReadPlayerProjectileVisuals(false, out capture.teammateTotal,
            out capture.teammateOmitted, out capture.teammateError);
        return capture;
    }

    private static void ReadProjectileVisualSprite(ProjectileVisualRow row, tk2dBaseSprite sprite)
    {
        row.spriteId = sprite.spriteId;
        row.collection = sprite.Collection == null ? null : sprite.Collection.name;
        row.color = sprite.color;
        row.overrideMaterial = sprite.usesOverrideMaterial;
        tk2dSpriteDefinition definition = sprite.GetCurrentSpriteDef();
        if (definition != null)
        {
            row.sprite = definition.name;
            row.uvs = definition.uvs;
            row.definitionMaterial = ReadProjectileVisualMaterial(definition.material);
        }
        Renderer renderer = sprite.renderer;
        row.rendererEnabled = renderer != null && renderer.enabled;
        // Never access Renderer.material: the observer must not instantiate or alter a material.
        row.material = renderer == null ? null : ReadProjectileVisualMaterial(renderer.sharedMaterial);
    }

    private ProjectileVisualRow[] ReadPlayerProjectileVisuals(bool local, out int total, out int omitted,
        out string error)
    {
        total = omitted = 0; error = null;
        List<ProjectileVisualRow> rows = new List<ProjectileVisualRow>();
        try
        {
            IDictionary shots = Field<IDictionary>(local ? "localPlayerShots" : "teammateShots");
            total = shots.Count;
            foreach (DictionaryEntry entry in shots)
            {
                if (rows.Count >= 256) break;
                ProjectileVisualRow row = new ProjectileVisualRow();
                rows.Add(row);
                try
                {
                    object frame = Member<object>(entry.Value, "frame");
                    row.id = Member<uint>(frame, "id");
                    // Local frames do not populate owner; use the sender's actual network slot.
                    row.owner = local ? (role == "A" ? 0 : Field<byte>("mySlot")) : Member<int>(frame, "owner");
                    row.stateSequence = Member<uint>(frame, "sequence");
                    row.kind = Member<byte>(frame, "kind");
                    row.template = Member<ushort>(frame, "template");
                    row.module = Member<byte>(frame, "module");
                    row.variant = Member<byte>(frame, "variant");
                    row.wireSpriteId = Member<ushort>(frame, "spriteId");
                    tk2dBaseSprite sprite;
                    if (local)
                    {
                        Projectile projectile = Member<Projectile>(frame, "projectile");
                        if (projectile == null) { row.error = "missing-or-destroyed projectile"; continue; }
                        row.projectile = projectile.name;
                        row.blackBullet = projectile.IsBlackBullet;
                        sprite = projectile.sprite != null ? projectile.sprite
                            : projectile.GetComponentInChildren<tk2dBaseSprite>(true);
                    }
                    else sprite = Member<tk2dBaseSprite>(entry.Value, "visual");
                    if (sprite == null) { row.error = "missing sprite"; continue; }
                    if (!local) row.projectile = sprite.name;
                    row.position = sprite.transform.position;
                    row.active = sprite.gameObject.activeInHierarchy;
                    ReadProjectileVisualSprite(row, sprite);
                }
                catch (Exception failure) { row.error = failure.ToString(); }
            }
            omitted = total - rows.Count;
        }
        catch (Exception failure) { error = failure.ToString(); }
        return rows.ToArray();
    }

    private void CaptureProjectileVisuals(string image)
    {
        if (mod == null || !GameManager.HasInstance || GameManager.Instance.IsLoadingLevel
            || GameManager.Instance.Dungeon == null) return;
        // This is request-time metadata, not a claim that the asynchronous screenshot has this exact frame.
        ProjectileVisualCapture capture = ReadProjectileVisuals(image);
        string directory = Path.Combine(output, "projectile-visuals");
        Directory.CreateDirectory(directory);
        File.WriteAllText(Path.Combine(directory, Path.GetFileName(image) + ".json"),
            fsJsonPrinter.PrettyJson(ProjectileVisualData(capture)));
    }

    private static fsData ProjectileVisualData(object value)
    {
        if (value == null) return fsData.Null;
        if (value is string) return new fsData((string)value);
        if (value is bool) return new fsData((bool)value);
        if (value is int || value is uint || value is long) return new fsData(Convert.ToInt64(value));
        if (value is float)
        {
            float number = (float)value;
            if (float.IsNaN(number) || float.IsInfinity(number))
                throw new InvalidDataException("Non-finite projectile visual value");
            return new fsData((double)number);
        }
        Array array = value as Array;
        if (array != null)
        {
            List<fsData> items = new List<fsData>(array.Length);
            foreach (object item in array) items.Add(ProjectileVisualData(item));
            return new fsData(items);
        }
        Type type = value.GetType();
        if (type != typeof(ProjectileVisualCapture) && type != typeof(ProjectileVisualRow)
            && type != typeof(EnemyVisualCapture) && type != typeof(EnemyVisualRow)
            && type != typeof(ProjectileVisualMaterial) && type != typeof(ProjectileVisualProperty)
            && type != typeof(Vector2) && type != typeof(Vector3) && type != typeof(Vector4) && type != typeof(Color))
            throw new InvalidDataException("Unexpected projectile visual type: " + type.FullName);
        // Only copied data fields, never Unity properties or live object getters.
        Dictionary<string, fsData> fields = new Dictionary<string, fsData>();
        foreach (FieldInfo field in type.GetFields(BindingFlags.Public | BindingFlags.Instance))
            fields.Add(field.Name, ProjectileVisualData(field.GetValue(value)));
        return new fsData(fields);
    }
}
