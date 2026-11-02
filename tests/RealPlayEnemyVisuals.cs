using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using Dungeonator;
using FullSerializer;
using UnityEngine;

public sealed partial class RealPlayProbe
{
    private readonly HashSet<int> capturedEnemyLasers = new HashSet<int>();
    private int capturedEnemyLaserFloor = -1;
    private float enemyLaserCaptureAt;
    private readonly Dictionary<string, int> observedStatueBankShots = new Dictionary<string, int>();

    private void InstallProbeStatueBankTrace(HarmonyLib.Harmony observation)
    {
        // Observe after the product callback has returned, so registry membership is an
        // actual capture result, not an inference from bank/Owner component types.
        observation.Patch(HarmonyLib.AccessTools.Method(typeof(EtgMultiplayer.EtgMultiplayerPlugin),
            "EnemyBankProjectileCreated"), postfix: new HarmonyLib.HarmonyMethod(
                typeof(RealPlayProbe), "ObserveProbeStatueBankShot"));
    }

    public static void ObserveProbeStatueBankShot(AIBulletBank __0, string __1, GameObject __2)
    {
        RealPlayProbe p = instance;
        if (p == null || p.mod == null || p.trace == null || __0 == null || __2 == null) return;
        try
        {
            BossStatuesController statues = __0.GetComponentInParent<BossStatuesController>();
            BossStatueController statue = __0.GetComponentInParent<BossStatueController>();
            if (statues == null && statue == null) return;
            Projectile projectile = __2.GetComponent<Projectile>();
            bool registered = projectile != null && p.Field<IDictionary>("hostProjectileIds").Contains(projectile);
            string key = (GameManager.HasInstance ? GameManager.Instance.CurrentFloor : -1) + ":"
                + __0.GetInstanceID() + ":" + __1 + ":" + registered;
            int count;
            if (!p.observedStatueBankShots.TryGetValue(key, out count)
                && p.observedStatueBankShots.Count >= 32) return;
            p.observedStatueBankShots[key] = ++count;
            if (count > 4 && count != 64 && count != 256) return;
            UnityEngine.Object owner = projectile == null ? null : projectile.Owner;
            p.Log("STATUE BANK after-product frame=" + Time.frameCount + " role=" + p.role
                + " bank=" + __0.name + " bankInstance=" + __0.GetInstanceID()
                + " rootController=" + (statues != null) + " statueController=" + (statue != null)
                + " bankAIActor=" + (__0.aiActor != null) + " bankGameActor=" + (__0.gameActor != null)
                + " cartTurret=" + (__0.GetComponentInParent<CartTurretController>() != null)
                + " simpleTurret=" + (__0.GetComponentInParent<SimpleTurretController>() != null)
                + " bullet=" + __1 + " created=" + __2.name
                + " ownerType=" + (owner == null ? "null" : owner.GetType().FullName)
                + " ownerName=" + (owner == null ? "null" : owner.name)
                + " registered=" + registered + " observedKeyCount=" + count);
        }
        catch (Exception error) { p.Log("STATUE BANK observation error=" + error); }
    }

    private void ObserveEnemyLaserPresentation()
    {
        if (trace == null || mod == null || !GameManager.HasInstance || GameManager.Instance.IsLoadingLevel
            || GameManager.Instance.Dungeon == null || Time.unscaledTime < enemyLaserCaptureAt) return;
        enemyLaserCaptureAt = Time.unscaledTime + 0.1f;
        ObserveStatueEyeMoment();
        if (!explosionResourcesStarted && !GameManager.Instance.IsFoyer && EnemyDatabase.Instance != null
            && Environment.GetEnvironmentVariable("ETGM_PROBE_EXPLOSION_RESOURCES") == "1")
        {
            explosionResourcesStarted = true;
            StartCoroutine(ObserveExplosionResources());
        }
        int floor = ProbeObservationWorld();
        if (floor != capturedEnemyLaserFloor)
        {
            capturedEnemyLaserFloor = floor;
            capturedEnemyLasers.Clear();
        }
        if (capturedEnemyLasers.Count >= 12) return;
        try
        {
            foreach (DictionaryEntry entry in Field<IDictionary>(role == "A" ? "hostEnemyLasers" : "enemyLaserViews"))
            {
                int id = (int)entry.Key;
                if (capturedEnemyLasers.Contains(id)) continue;
                tk2dTiledSprite sprite = Member<tk2dTiledSprite>(entry.Value, role == "A" ? "source" : "sprite");
                if (sprite == null || !sprite.gameObject.activeInHierarchy || sprite.renderer == null
                    || !sprite.renderer.enabled || sprite.color.a <= 0.05f || sprite.dimensions.x < 16f) continue;
                capturedEnemyLasers.Add(id);
                Log("LASER PRESENTATION sample id=" + id + " frame=" + Time.frameCount
                    + " floor=" + floor + " role=" + role);
                CaptureProbeScreenshot(Path.Combine(output, "laser-f" + floor + "-enemy" + id + ".png"));
                break;
            }
        }
        catch (Exception error) { Log("LASER PRESENTATION observation error=" + error); }
    }

    private void CaptureEnemyVisuals(string image)
    {
        if (mod == null || !GameManager.HasInstance || GameManager.Instance.IsLoadingLevel
            || GameManager.Instance.Dungeon == null) return;
        EnemyVisualCapture capture = new EnemyVisualCapture {
            requestedImage = Path.GetFileName(image), sampledUtc = DateTimeOffset.Now.ToString("o"),
            frame = Time.frameCount, floor = ProbeObservationWorld(),
            role = role, unityUnscaledTime = Time.unscaledTime
        };
        List<EnemyVisualRow> rows = new List<EnemyVisualRow>();
        Camera camera = GameManager.Instance.MainCameraController == null ? null
            : GameManager.Instance.MainCameraController.Camera;
        if (camera != null)
        {
            capture.cameraMask = camera.cullingMask;
            capture.cameraPosition = camera.transform.position;
            capture.cameraAngles = camera.transform.eulerAngles;
        }
        try
        {
            HashSet<int> sampled = new HashSet<int>();
            IDictionary states = Field<IDictionary>("enemyStates");
            IDictionary lasers = Field<IDictionary>(role == "A" ? "hostEnemyLasers" : "enemyLaserViews");
            foreach (DictionaryEntry entry in lasers)
            {
                int id = (int)entry.Key;
                AIActor actor = states.Contains(id) ? Member<AIActor>(states[id], "actor") : null;
                tk2dBaseSprite sprite = Member<tk2dTiledSprite>(entry.Value, role == "A" ? "source" : "sprite");
                AddEnemyVisual(capture, rows, sampled, camera, id, actor, sprite, "laser");
            }
            PlayerController player = GameManager.Instance.PrimaryPlayer;
            CaptureStatueEyeVisuals(capture, rows, sampled, camera, player);
            foreach (DictionaryEntry entry in states)
            {
                AIActor actor = Member<AIActor>(entry.Value, "actor");
                if (actor == null || player == null || player.CurrentRoom == null) continue;
                if (actor.ParentRoom != player.CurrentRoom && GameManager.Instance.Dungeon.data.GetAbsoluteRoomFromPosition(
                    actor.CenterPosition.ToIntVector2(VectorConversions.Floor)) != player.CurrentRoom) continue;
                int id = (int)entry.Key;
                foreach (tk2dBaseSprite sprite in actor.GetComponentsInChildren<tk2dBaseSprite>(true))
                    AddEnemyVisual(capture, rows, sampled, camera, id, actor, sprite,
                        sprite == actor.sprite ? "actor" : "native-child");
                BossStatueController statue = actor.GetComponent<BossStatueController>();
                if (statue != null)
                {
                    AddEnemyVisual(capture, rows, sampled, camera, id, actor,
                        statue.landVfx == null ? null : statue.landVfx.sprite, "statue-land-reference");
                    AddEnemyVisual(capture, rows, sampled, camera, id, actor,
                        statue.attackVfx == null ? null : statue.attackVfx.sprite, "statue-attack-reference");
                }
            }
            foreach (DictionaryEntry entry in Field<IDictionary>("enemyVfxDying"))
            {
                AIActor actor = Member<AIActor>(entry.Value, "actor");
                if (actor == null || Time.unscaledTime > Member<float>(entry.Value, "until")) continue;
                int id = Convert.ToInt32(entry.Key);
                foreach (tk2dBaseSprite sprite in actor.GetComponentsInChildren<tk2dBaseSprite>(true))
                    AddEnemyVisual(capture, rows, sampled, camera, id, actor, sprite,
                        sprite == actor.sprite ? "dying-actor" : "dying-child");
            }
            if (role != "A")
                foreach (DictionaryEntry entry in Field<IDictionary>("bossChildren"))
                {
                    AIActor actor = Member<AIActor>(entry.Value, "actor");
                    foreach (DictionaryEntry part in Member<IDictionary>(entry.Value, "parts"))
                        AddEnemyVisual(capture, rows, sampled, camera, (int)entry.Key, actor,
                            Member<tk2dSprite>(part.Value, "sprite"), "mirrored-boss-child");
                }
        }
        catch (Exception error) { capture.error = error.ToString(); }
        capture.rows = rows.ToArray();
        capture.omittedSprites = capture.totalSprites - rows.Count;
        string directory = Path.Combine(output, "enemy-visuals");
        Directory.CreateDirectory(directory);
        // Like projectile metadata, this samples the request, not the later captured image frame.
        File.WriteAllText(Path.Combine(directory, Path.GetFileName(image) + ".json"),
            fsJsonPrinter.PrettyJson(ProjectileVisualData(capture)));
    }

    private static void CaptureStatueEyeVisuals(EnemyVisualCapture capture, List<EnemyVisualRow> rows,
        HashSet<int> sampled, Camera camera, PlayerController player)
    {
        if (player == null || player.CurrentRoom == null) return;
        foreach (BossStatuesIntroDoer intro in player.CurrentRoom.GetComponentsAbsoluteInRoom<BossStatuesIntroDoer>())
        {
            if (intro == null || intro.eyeVfx == null || intro.eyeVfx.effects == null) continue;
            VFXPool pool = intro.eyeVfx;
            // Read serialized resources and retained instances without GetEffect (which
            // advances sequential/random pools), spawning, or changing any renderer.
            for (int group = 0; group < pool.effects.Length; group++)
            {
                VFXComplex complex = pool.effects[group];
                if (complex == null || complex.effects == null) continue;
                for (int index = 0; index < complex.effects.Length; index++)
                {
                    VFXObject effect = complex.effects[index];
                    if (effect == null || effect.effect == null) continue;
                    foreach (tk2dBaseSprite sprite in effect.effect.GetComponentsInChildren<tk2dBaseSprite>(true))
                        AddEnemyVisual(capture, rows, sampled, camera, -1, null, sprite,
                            "statue-eye-resource pool=" + pool.type + " group=" + group + " effect=" + index
                            + " attached=" + effect.attached + " orphaned=" + effect.orphaned);
                }
                // Iterating each non-null complex also tolerates sparse resource arrays.
                complex.ForEach(delegate(GameObject go)
                {
                    if (go == null) return;
                    foreach (tk2dBaseSprite sprite in go.GetComponentsInChildren<tk2dBaseSprite>(true))
                    {
                        BossStatueController statue = sprite.GetComponentInParent<BossStatueController>();
                        AddEnemyVisual(capture, rows, sampled, camera, -1,
                            statue == null ? null : statue.aiActor, sprite, "statue-eye-retained");
                    }
                });
            }
        }
    }

    private static void AddEnemyVisual(EnemyVisualCapture capture, List<EnemyVisualRow> rows,
        HashSet<int> sampled, Camera camera, int id, AIActor actor, tk2dBaseSprite sprite, string kind)
    {
        if (sprite == null || !sampled.Add(sprite.GetInstanceID())) return;
        capture.totalSprites++;
        if (rows.Count >= 512) return;
        EnemyVisualRow row = new EnemyVisualRow { enemyId = id, kind = kind,
            guid = actor == null ? null : actor.EnemyGuid };
        rows.Add(row);
        try
        {
            row.path = sprite.name;
            for (Transform parent = sprite.transform.parent; parent != null; parent = parent.parent)
            {
                row.path = parent.name + "/" + row.path;
                if (actor != null && parent == actor.transform) break;
            }
            row.active = sprite.gameObject.activeInHierarchy;
            row.enabled = sprite.enabled;
            row.layer = sprite.gameObject.layer;
            row.spriteId = sprite.spriteId;
            row.collection = sprite.Collection == null ? null : sprite.Collection.name;
            tk2dSpriteDefinition definition = sprite.GetCurrentSpriteDef();
            row.sprite = definition == null ? null : definition.name;
            row.position = sprite.transform.position;
            row.angles = sprite.transform.eulerAngles;
            row.scale = sprite.transform.lossyScale;
            row.height = sprite.HeightOffGround;
            row.perpendicular = sprite.IsPerpendicular;
            row.ignoresTiltworldDepth = sprite.ignoresTiltworldDepth;
            row.overrideMaterial = sprite.usesOverrideMaterial;
            row.flipX = sprite.FlipX; row.flipY = sprite.FlipY; row.color = sprite.color;
            tk2dTiledSprite tiled = sprite as tk2dTiledSprite;
            if (tiled != null) row.dimensions = tiled.dimensions;
            Renderer renderer = sprite.renderer;
            if (renderer == null) { row.error = "missing renderer"; return; }
            row.rendererEnabled = renderer.enabled;
            row.rendererVisible = renderer.isVisible;
            row.cameraLayerVisible = camera != null && (camera.cullingMask & (1 << row.layer)) != 0;
            row.sortingLayer = renderer.sortingLayerID; row.sortingOrder = renderer.sortingOrder;
            row.boundsCenter = renderer.bounds.center; row.boundsSize = renderer.bounds.size;
            Material material = renderer.sharedMaterial;
            row.material = ReadProjectileVisualMaterial(material);
            row.renderQueue = material == null ? 0 : material.renderQueue;
            MeshFilter filter = sprite.GetComponent<MeshFilter>();
            Mesh mesh = filter == null ? null : filter.sharedMesh;
            if (mesh != null)
            {
                row.vertexCount = mesh.vertexCount;
                Vector3[] vertices = mesh.vertices;
                int count = Math.Min(vertices.Length, 64);
                row.worldVertices = new Vector3[count];
                row.viewportVertices = camera == null ? null : new Vector3[count];
                for (int i = 0; i < count; i++)
                {
                    row.worldVertices[i] = sprite.transform.TransformPoint(vertices[i]);
                    if (camera != null) row.viewportVertices[i] = camera.WorldToViewportPoint(row.worldVertices[i]);
                }
            }
        }
        catch (Exception error) { row.error = error.ToString(); }
    }
}
