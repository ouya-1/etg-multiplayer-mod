using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using Dungeonator;
using EtgMultiplayer;
using UnityEngine;

public sealed partial class FourPlayerScenario
{
    private static SpectreTeleportBehavior FindSpectreAttack(AttackBehaviorBase attack)
    {
        if (attack is SpectreTeleportBehavior) return (SpectreTeleportBehavior)attack;
        IAttackBehaviorGroup group = attack as IAttackBehaviorGroup;
        if (group != null)
            for (int i = 0; i < group.Count; i++)
            {
                SpectreTeleportBehavior found = FindSpectreAttack(group.GetAttackBehavior(i));
                if (found != null) return found;
            }
        return null;
    }

    private static SpectreTeleportBehavior FindSpectreAttack(AIActor actor)
    {
        if (actor == null || actor.behaviorSpeculator == null || actor.behaviorSpeculator.AttackBehaviors == null) return null;
        foreach (AttackBehaviorBase attack in actor.behaviorSpeculator.AttackBehaviors)
        {
            SpectreTeleportBehavior found = FindSpectreAttack(attack);
            if (found != null) return found;
        }
        return null;
    }

    private AIActor NativeTeleportTemplate(string kind)
    {
        foreach (EnemyDatabaseEntry entry in EnemyDatabase.Instance.Entries)
        {
            if (entry == null || string.IsNullOrEmpty(entry.name)) continue;
            string name = entry.name.ToLowerInvariant();
            bool candidate = kind == "spectre" ? name.Contains("spectre") || name.Contains("specter")
                : name.Contains("shelleton") || name.Contains("skeleton");
            if (!candidate) continue;
            AIActor prefab = EnemyDatabase.GetOrLoadByGuid(entry.myGuid);
            Log("TELEPORT asset candidate name=" + entry.name + " guid=" + entry.myGuid);
            if (prefab != null && (kind == "spectre" ? FindSpectreAttack(prefab) != null
                : prefab.GetComponent<ShelletonRespawnController>() != null)) return prefab;
        }
        return null;
    }

    private AIActor TeleportFixtureActor(int id)
    {
        object state = Map("enemyStates")[id];
        return state == null ? null : Value<AIActor>(state, "actor");
    }

    private void LogTeleportVisual(string stage, AIActor actor)
    {
        if (role != "A" && role != "C") return;
        Camera camera = GameManager.Instance.MainCameraController.Camera;
        tk2dBaseSprite sprite = actor.sprite;
        tk2dSpriteAnimator animator = sprite.GetComponent<tk2dSpriteAnimator>();
        Log("TELEPORT visual stage=" + stage + " actor=" + actor.name
            + " root=" + actor.transform.position.ToString("F3")
            + " state=" + actor.State + " gone=" + actor.IsGone
            + " active=" + actor.gameObject.activeInHierarchy
            + " player=" + GameManager.Instance.PrimaryPlayer.transform.position.ToString("F3")
            + " camera=" + camera.transform.position.ToString("F3")
            + " clips=" + camera.nearClipPlane + ".." + camera.farClipPlane
            + " view=" + BraveUtility.ViewportToWorldpoint(Vector2.zero, ViewportType.Gameplay)
            + ".." + BraveUtility.ViewportToWorldpoint(Vector2.one, ViewportType.Gameplay)
            + " sprite=" + sprite.name + "/" + sprite.spriteId
            + " color=" + sprite.color + " local=" + sprite.transform.localPosition.ToString("F3")
            + " clip=" + (animator == null || animator.CurrentClip == null ? "null" : animator.CurrentClip.name)
            + " frame=" + (animator == null || animator.CurrentClip == null ? -1 : animator.CurrentFrame));
        foreach (Renderer renderer in actor.GetComponentsInChildren<Renderer>(true))
            Log("TELEPORT renderer stage=" + stage + " name=" + renderer.name
                + " enabled=" + renderer.enabled + " visible=" + renderer.isVisible
                + " active=" + renderer.gameObject.activeInHierarchy + " layer=" + renderer.gameObject.layer
                + " cameraLayer=" + ((camera.cullingMask & (1 << renderer.gameObject.layer)) != 0)
                + " position=" + renderer.transform.position.ToString("F3")
                + " local=" + renderer.transform.localPosition.ToString("F3")
                + " scale=" + renderer.transform.lossyScale.ToString("F3")
                + " bounds=" + renderer.bounds.ToString("F3")
                + " projection=" + camera.WorldToViewportPoint(renderer.bounds.center).ToString("F3")
                + " shader=" + (renderer.sharedMaterial == null ? "null" : renderer.sharedMaterial.shader.name));
    }

    private IEnumerator CheckTeleportSpritePixels(string stage, AIActor actor)
    {
        yield return new WaitForEndOfFrame();
        Renderer renderer = actor.sprite.renderer;
        Camera camera = GameManager.Instance.MainCameraController.Camera;
        Bounds bounds = renderer.bounds;
        Vector3 lower = camera.WorldToScreenPoint(bounds.min), upper = camera.WorldToScreenPoint(bounds.max);
        Texture2D beforeFrame = ScreenCapture.CaptureScreenshotAsTexture(1);
        Texture2D afterFrame = null;
        bool enabled = renderer.enabled;
        Camera.CameraCallback hide = delegate(Camera rendering) { if (renderer != null) renderer.enabled = false; };
        int visible = 0;
        try
        {
            Camera.onPreCull += hide;
            yield return new WaitForEndOfFrame();
            afterFrame = ScreenCapture.CaptureScreenshotAsTexture(1);
            Color32[] before = beforeFrame.GetPixels32(), after = afterFrame.GetPixels32();
            int width = beforeFrame.width, height = beforeFrame.height;
            int xMin = Mathf.Clamp(Mathf.FloorToInt(lower.x), 0, width - 1);
            int xMax = Mathf.Clamp(Mathf.CeilToInt(upper.x), 0, width - 1);
            int yMin = Mathf.Clamp(Mathf.FloorToInt(lower.y), 0, height - 1);
            int yMax = Mathf.Clamp(Mathf.CeilToInt(upper.y), 0, height - 1);
            for (int y = yMin; y <= yMax; y++)
                for (int x = xMin; x <= xMax; x++)
                {
                    int sample = y * width + x;
                    if (Math.Abs(before[sample].r - after[sample].r) + Math.Abs(before[sample].g - after[sample].g)
                        + Math.Abs(before[sample].b - after[sample].b) > 80) visible++;
                }
        }
        finally
        {
            Camera.onPreCull -= hide;
            if (renderer != null) renderer.enabled = enabled;
            UnityEngine.Object.Destroy(beforeFrame);
            if (afterFrame != null) UnityEngine.Object.Destroy(afterFrame);
        }
        Check(visible >= 16, stage + " enemy body contributes actual screen pixels (pixels=" + visible + ")");
    }

    // Pins the fixture foe onto the remote-player proxy that is standing in its own
    // room, the same choice the mod's selector makes, and returns it.
    private SpeculativeRigidbody PinTeleportTarget(AIActor actor)
    {
        if (actor == null) return null;
        RoomHandler room = actor.GetAbsoluteParentRoom();
        if (room == null) return null;
        SpeculativeRigidbody chosen = null;
        foreach (DictionaryEntry entry in Map("remoteTargetBodies"))
        {
            SpeculativeRigidbody body = entry.Value as SpeculativeRigidbody;
            if (body == null) continue;
            RoomHandler bodyRoom = GameManager.Instance.Dungeon.data.GetAbsoluteRoomFromPosition(
                body.transform.position.XY().ToIntVector2(VectorConversions.Floor));
            if (bodyRoom != room) continue;
            chosen = body;
            break;
        }
        if (chosen == null) return null;
        actor.OverrideTarget = chosen;
        actor.HasBeenEngaged = true;
        return chosen;
    }

    private IEnumerator RunOtherNativeTeleports(RoomHandler room)
    {
        foreach (string kind in new string[] { "spectre", "shelleton" })
        {
            AIActor owned = null;
            string fixture = Path.Combine(root, "teleport-" + kind + "-fixture.tsv");
            if (role == "A")
            {
                AIActor template = NativeTeleportTemplate(kind);
                Check(template != null, "the native database contains the actual " + kind + " teleport asset");
                if (failed) yield break;
                SpeculativeRigidbody target = Map("remoteTargetBodies")[2] as SpeculativeRigidbody;
                IntVector2? cell = room.GetNearestAvailableCell(target.UnitCenter + Vector2.right,
                    template.Clearance, template.PathableTiles);
                Check(cell.HasValue, kind + " has a native passable spawn cell near the remote target");
                if (failed) yield break;
                owned = AIActor.Spawn(template, cell.Value.ToVector2(), room, false, AIActor.AwakenAnimationType.Default, false);
                yield return null;
                yield return null;
                LogTeleportVisual(kind + "-spawned", owned);
                owned.behaviorSpeculator.enabled = false;
                if (owned.aiShooter != null) owned.aiShooter.enabled = false;
                owned.enabled = false;
                owned.State = AIActor.ActorState.Normal;
                owned.IsGone = false;
                owned.knockbackDoer.SetImmobile(true, "etgm-teleport-fixture");
                owned.specRigidbody.Velocity = Vector2.zero;
                owned.specRigidbody.Reinitialize();
                yield return WaitFor("the actual " + kind + " targets the remote participant", delegate
                {
                    return owned.TargetRigidbody == (SpeculativeRigidbody)Map("remoteTargetBodies")[2];
                }, 8f);
                if (failed) yield break;
                int networkId = 0;
                foreach (DictionaryEntry pair in Map("enemyStates"))
                    if (Value<AIActor>(pair.Value, "actor") == owned) { networkId = (int)pair.Key; break; }
                Check(networkId > 0, kind + " is registered as an authoritative native enemy");
                if (failed) yield break;
                File.WriteAllText(fixture + ".tmp", networkId + "\t" + owned.EnemyGuid);
                File.Move(fixture + ".tmp", fixture);
            }
            yield return WaitFor(kind + " native fixture identity", delegate { return File.Exists(fixture); }, 20f);
            if (failed) yield break;
            string[] identity = File.ReadAllText(fixture).Split('\t');
            int id = int.Parse(identity[0], CultureInfo.InvariantCulture);
            yield return WaitFor(kind + " native enemy appears on this process", delegate
            {
                AIActor actor = TeleportFixtureActor(id);
                return actor != null && actor.EnemyGuid == identity[1] && actor.sprite != null;
            }, 20f);
            if (failed) yield break;
            LogTeleportVisual(kind + "-replicated", TeleportFixtureActor(id));
            yield return BossBarrier("teleport-" + kind + "-ready");
            string[] phases = kind == "spectre" ? new string[] { "far", "near" } : new string[] { "reposition" };
            foreach (string phase in phases)
            {
                string stage = "teleport-" + kind + "-" + phase;
                string destination = Path.Combine(root, stage + "-target.tsv");
                if (role == "A")
                {
                    object behavior = kind == "spectre" ? (object)FindSpectreAttack(owned)
                        : owned.GetComponent<ShelletonRespawnController>();
                    FieldInfo stateField = kind == "spectre" ? behavior.GetType().GetField("m_state", Hidden) : null;
                    object oldState = stateField == null ? null : stateField.GetValue(behavior);
                    Vector2 before = owned.transform.position;
                    Vector3 hostPosition = GameManager.Instance.PrimaryPlayer.transform.position;
                    Vector3 hostCamera = BraveUtility.ViewportToWorldpoint(Vector2.zero, ViewportType.Camera);
                    // The native teleport samples around the foe's current target, so
                    // the fixture pins one instead of racing the mod's 0.2s selection
                    // (which clears the target on any tick that finds no candidate,
                    // e.g. while a dead foe still occupies the room).  This stage
                    // verifies the viewport-scoped native sampling, not target policy.
                    int waited = 0;
                    SpeculativeRigidbody pinned = PinTeleportTarget(owned);
                    while ((owned.TargetRigidbody == null || owned.TargetRigidbody != pinned) && waited < 180)
                    {
                        waited++;
                        yield return null;
                        if (waited % 10 == 0) pinned = PinTeleportTarget(owned);
                    }
                    Log("TELEPORT-TARGET " + stage + " pinned=" + (pinned != null ? pinned.name : "null")
                        + " waited=" + waited + " target=" + (owned.TargetRigidbody != null ? owned.TargetRigidbody.name : "null"));
                    int attempts = 0;
                    for (int frame = 0; frame < 30 && ((Vector2)owned.transform.position - before).sqrMagnitude < 0.001f; frame++)
                    {
                        try
                        {
                            if (stateField != null) stateField.SetValue(behavior,
                                Enum.Parse(stateField.FieldType, phase == "far" ? "TeleportIn" : "HauntIn"));
                            for (int attempt = 0; attempt < 5
                                && ((Vector2)owned.transform.position - before).sqrMagnitude < 0.001f; attempt++)
                            {
                                attempts++;
                                behavior.GetType().GetMethod(kind == "spectre" ? "DoTeleport" : "Reposition", Hidden)
                                    .Invoke(behavior, null);
                            }
                        }
                        finally { if (stateField != null) stateField.SetValue(behavior, oldState); }
                        if (((Vector2)owned.transform.position - before).sqrMagnitude >= 0.001f) break;
                        yield return null;
                    }
                    Log("TELEPORT-WAIT " + stage + " targetWaited=" + waited + " attempts=" + attempts
                        + " moved=" + (((Vector2)owned.transform.position - before).sqrMagnitude > 0.001f));
                    object[] viewport = new object[] { owned.TargetRigidbody, new Rect() };
                    bool hasView = (bool)typeof(EtgMultiplayerPlugin).GetMethod("TryRemoteViewport", Hidden).Invoke(mod, viewport);
                    // The three clauses are logged separately: "it did not move",
                    // "there is no remote viewport on this process" and "it moved
                    // outside the viewport" need completely different fixes.
                    Log("TELEPORT-NEAR " + stage + " phase=" + phase
                        + " moved=" + (((Vector2)owned.transform.position - before).sqrMagnitude > 0.001f)
                        + " dist2=" + ((Vector2)owned.transform.position - before).sqrMagnitude.ToString("0.000")
                        + " from=" + before + " to=" + (Vector2)owned.transform.position
                        + " hasView=" + hasView + " rect=" + ((Rect)viewport[1])
                        + " center=" + owned.specRigidbody.UnitCenter
                        + " inRect=" + ((Rect)viewport[1]).Contains(owned.specRigidbody.UnitCenter)
                        + " target=" + (owned.TargetRigidbody != null ? owned.TargetRigidbody.name : "null")
                        + " override=" + (owned.OverrideTarget != null ? owned.OverrideTarget.name : "null")
                        + " proxies=" + Map("remoteTargetBodies").Count
                        + " netTargets=" + ((IDictionary)Map("networkEnemyTargets")).Count
                        + " parentRoom=" + (owned.GetAbsoluteParentRoom() != null
                            ? owned.GetAbsoluteParentRoom().GetRoomName() : "null"));
                    Check(((Vector2)owned.transform.position - before).sqrMagnitude > 0.001f && hasView
                        && ((Rect)viewport[1]).Contains(owned.specRigidbody.UnitCenter),
                        stage + " moves through native cell sampling into the target participant's actual viewport");
                    Check(owned.GetAbsoluteParentRoom() == room
                        && GameManager.Instance.PrimaryPlayer.transform.position == hostPosition
                        && BraveUtility.ViewportToWorldpoint(Vector2.zero, ViewportType.Camera) == hostCamera,
                        stage + " preserves the native target room and never changes the host player or camera");
                    Check(typeof(EtgMultiplayerPlugin).GetField("enemyViewportScope",
                        BindingFlags.Static | BindingFlags.NonPublic).GetValue(null) == null,
                        stage + " leaves no scoped viewport after the actual patched native call");
                    if (failed) yield break;
                    Vector2 after = owned.transform.position;
                    Log("TELEPORT " + stage + " guid=" + owned.EnemyGuid + " from=" + before + " to=" + after);
                    File.WriteAllText(destination + ".tmp", after.x.ToString("R", CultureInfo.InvariantCulture)
                        + "\t" + after.y.ToString("R", CultureInfo.InvariantCulture));
                    File.Move(destination + ".tmp", destination);
                }
                yield return WaitFor(stage + " native destination published", delegate { return File.Exists(destination); }, 15f);
                if (failed) yield break;
                string[] fields = File.ReadAllText(destination).Split('\t');
                Vector2 expected = new Vector2(float.Parse(fields[0], CultureInfo.InvariantCulture),
                    float.Parse(fields[1], CultureInfo.InvariantCulture));
                yield return WaitFor(stage + " authoritative pose reaches this process", delegate
                {
                    AIActor actor = TeleportFixtureActor(id);
                    return actor != null && ((Vector2)actor.transform.position - expected).sqrMagnitude < 0.09f;
                }, 15f);
                if (failed) yield break;
                yield return YieldUnscaled(0.4f);
                AIActor observed = TeleportFixtureActor(id);
                LogTeleportVisual(stage, observed);
                if (role == "C")
                {
                    Check(observed.sprite.renderer.enabled && observed.sprite.renderer.isVisible,
                        stage + " actual enemy sprite is visible in the target client's camera");
                    if (!failed) yield return CheckTeleportSpritePixels(stage, observed);
                }
                using (StreamWriter file = new StreamWriter(Path.Combine(directory, stage + ".tsv")))
                {
                    Vector2 point = observed.transform.position;
                    file.WriteLine("id\tguid\tx\ty");
                    file.WriteLine(id + "\t" + observed.EnemyGuid + "\t" + point.x.ToString("R", CultureInfo.InvariantCulture)
                        + "\t" + point.y.ToString("R", CultureInfo.InvariantCulture));
                }
                yield return Capture(stage);
                yield return BossBarrier(stage);
                if (failed) yield break;
            }
            if (kind == "spectre")
                foreach (bool shown in new bool[] { false, true })
                {
                    string stage = "teleport-spectre-" + (shown ? "reappeared" : "hidden");
                    AIActor original = TeleportFixtureActor(id);
                    if (role == "A") owned.sprite.renderer.enabled = shown;
                    yield return WaitFor(stage + " preserves one actor with the host renderer state", delegate
                    {
                        AIActor actor = TeleportFixtureActor(id);
                        return actor == original && actor.sprite.renderer.enabled == shown;
                    }, 10f);
                    if (failed) yield break;
                    if (role == "C" && shown)
                    {
                        yield return YieldUnscaled(0.2f);
                        Check(original.sprite.renderer.isVisible, "the same Spectre is visible again without respawning");
                        yield return CheckTeleportSpritePixels(stage, original);
                    }
                    yield return Capture(stage);
                    yield return BossBarrier(stage);
                    if (failed) yield break;
                }
            if (role == "A") UnityEngine.Object.Destroy(owned.gameObject);
            yield return WaitFor(kind + " teleport fixture retires through ordinary enemy replication",
                delegate { return TeleportFixtureActor(id) == null; }, 15f);
            if (failed) yield break;
            yield return BossBarrier("teleport-" + kind + "-retired");
        }
    }
}
