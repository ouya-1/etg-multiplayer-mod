using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using Dungeonator;
using UnityEngine;

public sealed partial class RealPlayProbe
{
    private int captureSequence;
    [Serializable]
    private sealed class CaptureRequest
    {
        public int schema = 1, sequence, frame;
        public string name, requestedUtc;
    }
    private bool DesktopCapture { get { return Arg("-etgm-screenshot-capture") == "desktop"
        || Arg("-etgm-screenshot-capture") == "window"; } }

    private void CaptureProbeScreenshot(string path)
    {
        // "Owned runtime" means *inside* this probe's own output directory, not that the file sits
        // directly in it. Every prior boss fixture already writes phase shots to
        // <output>/screenshots/<phase>.png (see the fixture's own evidence table), so an exact-directory
        // comparison rejected all of them: R2 logged "screenshot <phase> failed: Screenshot outside owned
        // runtime" for intro-start/intro-end/combat/death/done while the fixture reported success. A
        // path outside the owned directory is still refused, including ../ escapes and sibling prefixes.
        string owned = Path.GetFullPath(output).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        string full = Path.GetFullPath(path);
        if (!full.StartsWith(owned + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Screenshot outside owned runtime");
        string parent = Path.GetDirectoryName(full);
        if (!String.IsNullOrEmpty(parent)) Directory.CreateDirectory(parent);
        if (!lightRecording)
        {
            CaptureProjectileVisuals(path);
            CaptureEnemyVisuals(path);
            RecordProbeCameraCapture(path);
        }
        if (!DesktopCapture) { ScreenCapture.CaptureScreenshot(path); return; }
        string directory = Path.Combine(output, "capture-requests");
        Directory.CreateDirectory(directory);
        CaptureRequest request = new CaptureRequest {
            sequence = ++captureSequence, frame = Time.frameCount, name = Path.GetFileName(path),
            requestedUtc = DateTime.UtcNow.ToString("o")
        };
        string destination = Path.Combine(directory, request.sequence.ToString("D6") + ".json");
        File.WriteAllText(destination + ".tmp", JsonUtility.ToJson(request));
        File.Move(destination + ".tmp", destination);
        Log("CAPTURE REQUEST sequence=" + request.sequence + " name=" + request.name + " frame=" + request.frame);
    }

    private IEnumerator DrainProbeCaptures()
    {
        if (!DesktopCapture) yield break;
        yield return Wait("desktop diagnostic captures", delegate {
            for (int i = 1; i <= captureSequence; i++)
                if (!File.Exists(Path.Combine(Path.Combine(output, "captures"), i.ToString("D6") + ".json"))) return false;
            return true;
        }, 5f);
    }

    // ------------------------------------------------------------------ #242 boss animation burst
    // "The boss animation is still frozen on the client" cannot be settled by the per-second
    // BOSS-ANIM line: in both recorded runs it prints about every 3.0 s (never the 1 s its guard at
    // src/EtgMultiplayerBosses.cs:511 implies), and a constant spriteId across those samples is
    // equally consistent with "frozen" and with "the samples fell outside the frozen window". This
    // records a dense series instead -- 20 Hz for 12 s from the moment the client is really inside
    // its boss room -- together with the state behind every frame:
    //   * Time.timeScale, BraveTime.DeltaTime and the actor's LocalTimeScale/LocalDeltaTime, i.e. the
    //     dt the replica's tk2dSpriteAnimator actually advances on
    //     (decompiled/tk2dSpriteAnimator.cs:1096 GetDeltaTime -> aiActor.LocalDeltaTime,
    //     decompiled/AIActor.cs:463 LocalDeltaTime = BraveTime.DeltaTime * LocalTimeScale);
    //   * GameManager.IsBossIntro and the player's input override;
    //   * the boss actor's spriteId, sprite name, animator enabled/playing/clip/frame;
    //   * the boss's screen rectangle (WorldToScreenPoint of its sprite bounds) so the pixel diff can
    //     crop the boss out of a frame that also moves for unrelated reasons (the fixture's own clock
    //     overlay changes every frame, and candles/particles keep flickering).
    // Capture stays asynchronous (ScreenCapture.CaptureScreenshot): no synchronous pixel read on the
    // render thread. Pacing uses Time.realtimeSinceStartup, so a frozen timeScale cannot stall it.
    private const int BossShotHz = 20;
    private const float BossShotSeconds = 12f;
    private readonly float[] bossShotBox = new float[4];
    private float bossShotNextAt, bossShotStopAt;
    private float bossShotSeconds = BossShotSeconds;
    private int bossShotHz = BossShotHz;
    private int bossShotIndex, bossShotErrors;
    private bool bossShotArmed, bossShotFinished;
    private string bossShotDir;
    // A run can contain one boss room per floor. The first burst used to latch "finished" for the
    // whole process, so -Floors 3 captured Gatling Gull but never Meduzi/Gorgun (run20, 2F boss:
    // BOSS-ANIM worked, boss-shots absent). Reset on every different BOSS room so each floor gets
    // its own burst; the room name also keeps floor 1 and floor 2 files from overwriting each other.
    private RoomHandler bossShotRoom;

    private void BossShotsTick(RoomHandler room)
    {
        BossShotsTick(room, BossShotSeconds, BossShotHz);
    }

    // The room-entry fixture calls this with the full boss window and a lower cadence: the whole
    // fight (not only the first 12 s) must be covered, and the caller stops it explicitly after the
    // death hold.  The original 20 Hz / 12 s callers keep the one-argument form above.
    private void BossShotsTick(RoomHandler room, float seconds, int hz)
    {
        if (room == null || room.area == null) return;
        if (seconds <= 0f || hz <= 0) return;
        if (room.area.PrototypeRoomCategory != PrototypeDungeonRoom.RoomCategory.BOSS) return;
        if (!ReferenceEquals(room, bossShotRoom))
        {
            bossShotRoom = room;
            bossShotArmed = false;
            bossShotFinished = false;
            bossShotIndex = 0;
            bossShotErrors = 0;
            bossShotNextAt = 0f;
            bossShotStopAt = 0f;
            bossShotSeconds = seconds;
            bossShotHz = hz;
        }
        float now = Time.realtimeSinceStartup;
        if (!bossShotArmed)
        {
            // Arm only once the local player is standing in the room: the intro starts right after
            // entry and a burst that began in the corridor would spend its budget outside the room.
            // Both roles are captured: the host frame is the only same-window reference for "what
            // the client should have drawn", and for Gorgun the host body is what the client mirrors.
            if (combatPlayer == null || combatPlayer.CurrentRoom != room) return;
            bossShotArmed = true;
            string roomDir = room.GetRoomName();
            foreach (char invalid in Path.GetInvalidFileNameChars()) roomDir = roomDir.Replace(invalid, '_');
            // Unity 2017.4's mscorlib has no 3-argument Path.Combine; the fixture compiles against it.
            bossShotDir = Path.Combine(Path.Combine(output, "boss-shots"), roomDir);
            Directory.CreateDirectory(bossShotDir);
            bossShotSeconds = seconds;
            bossShotHz = hz;
            bossShotStopAt = now + bossShotSeconds;
            bossShotNextAt = now;
            File.WriteAllText(Path.Combine(bossShotDir, "index.tsv"),
                "index\tpng\trealtime\tframe\ttimeScale\tbraveDelta\tisBossIntro\tinputOverride"
                + "\tbossId\tspriteId\tanimEnabled\tanimPlaying\tclip\tclipFrame\tlocalDelta"
                + "\tsx\tsy\tsw\tsh\tlocalTimeScale\tbossName\tspriteName\tbossX\tbossY"
                + "\tstateClipIndex\tstateFrameIndex\tortho\n");
            Log("BOSS-SHOTS begin role=" + role + " room=" + room.GetRoomName() + " hz=" + bossShotHz
                + " seconds=" + bossShotSeconds.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture));
        }
        if (bossShotFinished) return;
        if (now >= bossShotStopAt || bossShotIndex >= bossShotHz * (int)bossShotSeconds)
        {
            bossShotFinished = true;
            Log("BOSS-SHOTS end role=" + role + " frames=" + bossShotIndex + " errors=" + bossShotErrors
                + " dir=" + bossShotDir);
            return;
        }
        if (now < bossShotNextAt) return;
        bossShotNextAt += 1f / bossShotHz;
        if (bossShotNextAt < now) bossShotNextAt = now;
        try
        {
            bossShotIndex++;
            string name = role + "_" + bossShotIndex.ToString("D4", System.Globalization.CultureInfo.InvariantCulture) + ".png";
            ScreenCapture.CaptureScreenshot(Path.Combine(bossShotDir, name));
            string row = BossShotRow(bossShotIndex, name, room);
            File.AppendAllText(Path.Combine(bossShotDir, "index.tsv"), row);
        }
        catch (Exception error)
        {
            // A row that cannot be built must say why: a silently empty index is how this burst first
            // looked like "no boss was ever found" when the real cause was an exception per frame.
            bossShotErrors++;
            if (bossShotErrors <= 3)
                Log("BOSS-SHOTS row error " + bossShotErrors + ": " + error.GetType().Name + ": " + error.Message);
        }
    }

    private void BossShotsStop()
    {
        if (!bossShotArmed || bossShotFinished) return;
        bossShotFinished = true;
        Log("BOSS-SHOTS stop role=" + role + " frames=" + bossShotIndex + " errors=" + bossShotErrors
            + " dir=" + bossShotDir);
    }

    // The product replica map is the actor the client actually draws.  The room's own live list can
    // contain a generation ghost at a far host-space transform (the Gorgun/Meduzi window-1/15 ghost),
    // which makes a screenshot crop measure the wrong object.  Prefer the nearest product boss replica
    // to the room centre; keep the room list only as the authority fallback.
    private AIActor BossShotReplicaActor(RoomHandler room)
    {
        if (room == null || room.area == null) return null;
        try
        {
            System.Collections.IDictionary states = Field<System.Collections.IDictionary>("enemyStates");
            if (states == null) return null;
            AIActor best = null;
            float bestDistance = float.MaxValue;
            Vector2 center = room.area.UnitCenter;
            foreach (DictionaryEntry entry in states)
            {
                AIActor candidate = Member<AIActor>(entry.Value, "actor");
                if (candidate == null || candidate.gameObject == null || !candidate.gameObject.activeInHierarchy) continue;
                if (candidate.healthHaver == null || !candidate.healthHaver.IsBoss) continue;
                float distance = Vector2.Distance(candidate.CenterPosition, center);
                if (best == null || distance < bestDistance) { best = candidate; bestDistance = distance; }
            }
            return best;
        }
        catch (Exception) { return null; }
    }

    private AIActor BossShotActor(RoomHandler room)
    {
        AIActor replica = BossShotReplicaActor(room);
        if (replica != null) return replica;
        if (role != "A") return null;
        List<AIActor> enemies = null;
        try { enemies = room.GetActiveEnemies(RoomHandler.ActiveEnemyType.All); }
        catch (Exception) { return null; }
        if (enemies == null || enemies.Count == 0) return null;
        AIActor largest = null;
        float largestArea = -1f;
        for (int i = 0; i < enemies.Count; i++)
        {
            AIActor candidate = enemies[i];
            if (candidate == null || candidate.gameObject == null || !candidate.gameObject.activeInHierarchy) continue;
            if (candidate.healthHaver != null && candidate.healthHaver.IsBoss) return candidate;
            float area = 0f;
            try { Bounds bounds = candidate.sprite.GetBounds(); area = bounds.size.x * bounds.size.y; }
            catch (Exception) { }
            if (area > largestArea) { largestArea = area; largest = candidate; }
        }
        // No actor is flagged as a boss on the replica side, so the room's biggest sprite stands in:
        // a boss room's other live actors are small enemies, and its boss is the one drawn large.
        return largest;
    }

    private string BossShotRow(int index, string name, RoomHandler room)
    {
        AIActor boss = BossShotActor(room);
        int bossId = -1, spriteId = -1, animEnabled = 0, animPlaying = 0, clipFrame = -1;
        int stateClipIndex = -1, stateFrameIndex = -1;
        float ortho = -1f;
        string clip = "none", bossName = "none", spriteName = "none";
        float localDelta = -1f, localTimeScale = -1f, bossX = -1f, bossY = -1f;
        bossShotBox[0] = bossShotBox[1] = bossShotBox[2] = bossShotBox[3] = -1f;
        if (boss != null)
        {
            bossId = boss.GetInstanceID();
            bossName = string.IsNullOrEmpty(boss.name) ? "unnamed" : boss.name;
            // Every replica read is guarded on its own: tk2dSpriteAnimator.CurrentFrame dereferences
            // currentClip without a null check (decompiled/tk2dSpriteAnimator.cs:192-196), and one
            // unguarded read here used to abort the whole row (170 frames, zero index rows).
            // The product's own replica state for this id: if st.frameIndex is the 255 sentinel
            // (src/EtgMultiplayerMod.cs:3960) the body frame is applied by neither Play nor SetSprite,
            // which is the difference between "the animator is broken" and "the product never asked
            // it to animate anything".
            try
            {
                System.Collections.IDictionary states = Field<System.Collections.IDictionary>("enemyStates");
                int bossInstance = bossId;
                foreach (DictionaryEntry entry in states)
                {
                    AIActor candidate = Member<AIActor>(entry.Value, "actor");
                    if (candidate == null || candidate.GetInstanceID() != bossInstance) continue;
                    // The product fields are byte (src/EtgMultiplayerMod.cs:261, :713). Casting the
                    // boxed value to int throws InvalidCastException and the catch below used to turn
                    // that into a silent -1, which is why this column read -1 for 212/212 frames.
                    stateClipIndex = Convert.ToInt32(Member<object>(entry.Value, "clipIndex"));
                    stateFrameIndex = Convert.ToInt32(Member<object>(entry.Value, "frameIndex"));
                    break;
                }
            }
            catch (Exception) { }
            try { localTimeScale = boss.LocalTimeScale; } catch (Exception) { }
            try { localDelta = boss.LocalDeltaTime; } catch (Exception) { }
            Vector2 position = boss.transform.position;
            bossX = position.x;
            bossY = position.y;
            tk2dBaseSprite sprite = null;
            try { sprite = boss.sprite; } catch (Exception) { }
            if (sprite != null)
            {
                try { spriteId = sprite.spriteId; } catch (Exception) { }
                try
                {
                    tk2dSpriteDefinition definition = sprite.GetCurrentSpriteDef();
                    if (definition != null && !string.IsNullOrEmpty(definition.name)) spriteName = definition.name;
                }
                catch (Exception) { }
                try
                {
                    Bounds bounds = sprite.GetBounds();
                    Camera camera = GameManager.Instance.MainCameraController.Camera;
                    if (camera != null)
                    {
                        // Project the centre and scale by the orthographic pixel-per-unit instead of
                        // projecting the min/max corners: the corner form collapses to 0,0,0,0 whenever
                        // a bound corner lands behind the camera plane (seen in the first burst).
                        ortho = camera.orthographicSize;
                        Vector3 centre = camera.WorldToScreenPoint(new Vector3(bounds.center.x, bounds.center.y, 0f));
                        float pixelsPerUnit = ortho > 0.001f ? Screen.height / (ortho * 2f) : 1f;
                        float halfWidth = Mathf.Abs(bounds.size.x) * pixelsPerUnit * 0.5f;
                        float halfHeight = Mathf.Abs(bounds.size.y) * pixelsPerUnit * 0.5f;
                        if (halfWidth < 1f) halfWidth = 1f;
                        if (halfHeight < 1f) halfHeight = 1f;
                        bossShotBox[0] = Mathf.Clamp(centre.x - halfWidth, 0f, Screen.width);
                        bossShotBox[1] = Mathf.Clamp(centre.y - halfHeight, 0f, Screen.height);
                        bossShotBox[2] = Mathf.Clamp(centre.x + halfWidth, 0f, Screen.width);
                        bossShotBox[3] = Mathf.Clamp(centre.y + halfHeight, 0f, Screen.height);
                        // A hidden body's sprite bounds can collapse to zero during the intro
                        // (Gull phase 1-2: bodyOn=0). The actor's screen position is still valid, so
                        // fall back to a fixed 320x320 crop around it instead of writing a 0x0 box
                        // that the analyzer rejects -- that forces it to diff the whole frame and
                        // count unrelated candle/particle motion as boss animation.
                        if (bossShotBox[2] - bossShotBox[0] < 40f || bossShotBox[3] - bossShotBox[1] < 40f)
                        {
                            // The gameplay camera's projection of the actor is not usable here (the
                            // actor sits under a scaled room parent; its world position projects to
                            // ~17116,16576 and clamping collapses the box). The native boss-intro
                            // camera centres the boss, so the central half of the frame is the
                            // reliable crop and does not depend on the parent transform at all.
                            bossShotBox[0] = Screen.width * 0.25f;
                            bossShotBox[1] = Screen.height * 0.25f;
                            bossShotBox[2] = Screen.width * 0.75f;
                            bossShotBox[3] = Screen.height * 0.75f;
                        }
                    }
                }
                catch (Exception) { }
            }
            tk2dSpriteAnimator animator = null;
            try { animator = boss.spriteAnimator; } catch (Exception) { }
            if (animator != null)
            {
                try
                {
                    animEnabled = animator.enabled ? 1 : 0;
                    animPlaying = animator.Playing ? 1 : 0;
                    tk2dSpriteAnimationClip current = animator.CurrentClip;
                    if (current != null)
                    {
                        clip = current.name;
                        clipFrame = animator.CurrentFrame;
                    }
                }
                catch (Exception) { }
            }
        }
        System.Globalization.CultureInfo culture = System.Globalization.CultureInfo.InvariantCulture;
        return index.ToString(culture) + "\t" + name
            + "\t" + Time.realtimeSinceStartup.ToString("0.000", culture)
            + "\t" + Time.frameCount.ToString(culture)
            + "\t" + Time.timeScale.ToString("0.000", culture)
            + "\t" + BraveTime.DeltaTime.ToString("0.00000", culture)
            + "\t" + (GameManager.IsBossIntro ? 1 : 0)
            + "\t" + (combatPlayer != null && combatPlayer.IsInputOverridden ? 1 : 0)
            + "\t" + bossId.ToString(culture)
            + "\t" + spriteId.ToString(culture)
            + "\t" + animEnabled.ToString(culture)
            + "\t" + animPlaying.ToString(culture)
            + "\t" + clip
            + "\t" + clipFrame.ToString(culture)
            + "\t" + localDelta.ToString("0.00000", culture)
            + "\t" + bossShotBox[0].ToString("0", culture)
            + "\t" + bossShotBox[1].ToString("0", culture)
            + "\t" + bossShotBox[2].ToString("0", culture)
            + "\t" + bossShotBox[3].ToString("0", culture)
            + "\t" + localTimeScale.ToString("0.000", culture)
            + "\t" + bossName
            + "\t" + spriteName
            + "\t" + bossX.ToString("0.00", culture)
            + "\t" + bossY.ToString("0.00", culture)
            + "\t" + stateClipIndex.ToString(culture)
            + "\t" + stateFrameIndex.ToString(culture)
            + "\t" + ortho.ToString("0.000", culture) + "\n";
    }
}
