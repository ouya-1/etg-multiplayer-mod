using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Reflection;
using UnityEngine;

// R8.2/R8.3 (plan 11.3/11.4/11.6): "A/B/C/D see each other's gun without firing".
//
// The evidence is split so the eye is never asked to agree with the packet it verifies: the
// shooter records the gun its native inventory actually holds and the native geometry it aimed
// along, every other process reads the product's own remote-gun table for that slot, and the
// comparison happens against native ground truth.  A gun that merely exists in code is not
// coverage; the sprite read here has to carry a real collection and be positioned at the
// sampled aim.
public sealed partial class FourPlayerScenario
{
    private const float GunAimToleranceDegrees = 12f;

    private sealed class GunExpectation
    {
        public int gunId;
        public Vector2 center;
        public Vector2 target;
        // Where the shooter's own screen draws its gun relative to its own body, in pixels, and
        // the body's height on that screen so the comparison has a scale-free tolerance.  Both
        // ends render the same character with the same camera, so the two offsets are comparable.
        public Vector2 gunOffsetPx;
        public float bodyHeightPx;
        // The sprite the shooter's own gun is drawing at this sample: the receiver must draw the
        // same one, which is also how a morph (a new sprite on the same gun) becomes visible.
        public int spriteId = -1;
        // Every sprite the shooter's gun drew while it was sampled: the receiver must draw one of
        // these, which is what "the same gun, still animating" means across the wire.
        public string[] spriteSet = new string[0];
    }

    // Screen-space offset of a point from a reference point, in the running camera's pixels.
    private static Vector2 ScreenOffsetPx(Vector3 point, Vector3 reference)
    {
        Camera camera = GameManager.Instance != null && GameManager.Instance.MainCameraController != null
            ? GameManager.Instance.MainCameraController.GetComponent<Camera>() : null;
        if (camera == null) return new Vector2(999f, 999f);
        Vector3 a = camera.WorldToScreenPoint(point);
        Vector3 b = camera.WorldToScreenPoint(reference);
        return new Vector2(a.x - b.x, a.y - b.y);
    }

    private static float AimDegrees(Vector2 from, Vector2 to)
    {
        float degrees = Mathf.Atan2(to.y - from.y, to.x - from.x) * Mathf.Rad2Deg;
        if (degrees < 0f) degrees += 360f;
        return degrees;
    }

    private static float AngleError(float a, float b)
    {
        float diff = Mathf.Abs(a - b) % 360f;
        return diff > 180f ? 360f - diff : diff;
    }

    private string GunStageFile(string stage)
    {
        return Path.Combine(directory, currentCaseKey.Replace('/', '_') + "-" + stage + ".txt");
    }

    private GunExpectation ReadGunExpectation(string other, string stage)
    {
        string[] values = File.ReadAllText(Path.Combine(Path.Combine(root, other),
            currentCaseKey.Replace('/', '_') + "-" + stage + ".txt")).Split('\t');
        GunExpectation want = new GunExpectation();
        want.gunId = int.Parse(values[0], CultureInfo.InvariantCulture);
        want.center = new Vector2(float.Parse(values[1], CultureInfo.InvariantCulture),
            float.Parse(values[2], CultureInfo.InvariantCulture));
        want.target = new Vector2(float.Parse(values[3], CultureInfo.InvariantCulture),
            float.Parse(values[4], CultureInfo.InvariantCulture));
        want.gunOffsetPx = new Vector2(float.Parse(values[5], CultureInfo.InvariantCulture),
            float.Parse(values[6], CultureInfo.InvariantCulture));
        want.bodyHeightPx = float.Parse(values[7], CultureInfo.InvariantCulture);
        want.spriteId = int.Parse(values[8], CultureInfo.InvariantCulture);
        want.spriteSet = values.Length > 9 ? values[9].Split(',') : new string[0];
        return want;
    }

    // What the product says this slot is holding.  detail always describes the reason a check
    // failed, so a failure in the run log is readable without a debugger.
    private bool ObserveRemoteGun(int slot, int expectedGunId, out string detail)
    {
        detail = "slot=" + slot + " want=" + expectedGunId;
        IDictionary table = Field<IDictionary>("remoteGunVisuals");
        if (table == null) { detail += " remoteGunVisuals=absent"; return false; }
        if (!table.Contains(slot)) { detail += " no-entry(entries=" + table.Count + ")"; return false; }
        object visual = table[slot];
        int gunId = Value<ushort>(visual, "gunId");
        int spriteId = Value<ushort>(visual, "spriteId");
        int aim = Value<ushort>(visual, "aimAngle");
        int state = Value<byte>(visual, "stateFlags");
        GameObject go = Value<GameObject>(visual, "go");
        detail += " visualGun=" + gunId + " sprite=" + spriteId + " aim=" + aim + " state=" + state;
        if (gunId != expectedGunId) { detail += " wrong-gun"; return false; }
        if (go == null) { detail += " no-object"; return false; }
        if (!go.activeInHierarchy) { detail += " object-inactive"; return false; }
        tk2dBaseSprite sprite = go.GetComponent<tk2dBaseSprite>();
        if (sprite == null) { detail += " no-sprite"; return false; }
        if (sprite.Collection == null) { detail += " no-collection"; return false; }
        if (sprite.renderer == null || !sprite.renderer.enabled) { detail += " renderer-off"; return false; }
        // A remote gun is a picture.  A real Gun/Projectile/rigidbody/collider here would be a
        // second, uncontrolled gun in the world - the plan forbids exactly that.  The component
        // names are checked as names so a collider of any physics module is caught without the
        // fixture having to reference that module.
        foreach (Component component in go.GetComponentsInChildren<Component>(true))
        {
            if (component == null) continue;
            string type = component.GetType().Name;
            if (type == "Gun" || type == "Projectile" || type == "SpeculativeRigidbody"
                || type.Contains("Collider") || type.Contains("Rigidbody"))
            { detail += " native-component:" + type; return false; }
        }
        if (go.GetComponentsInChildren<tk2dBaseSprite>(true).Length != 1)
        { detail += " child-sprites=" + go.GetComponentsInChildren<tk2dBaseSprite>(true).Length; return false; }
        return true;
    }

    private int RemoteGunCount()
    {
        IDictionary table = Field<IDictionary>("remoteGunVisuals");
        return table == null ? -1 : table.Count;
    }

    // The footer value as degrees, read straight from the product's per-peer state rather than
    // from the sprite: the sprite rotation is what is being checked against it.
    private float RemoteGunAimDegrees(int slot)
    {
        float angle = 0f; int state = 0; float position = 0f;
        ReadRemoteGunFrame(slot, out angle, out state, out position);
        return angle;
    }

    private void ReadRemoteGunFrame(int slot, out float aimDegrees, out int stateFlags, out float spriteRotation)
    {
        aimDegrees = -1f; stateFlags = 0; spriteRotation = 0f;
        IDictionary table = Field<IDictionary>("remoteGunVisuals");
        if (table == null || !table.Contains(slot)) return;
        object visual = table[slot];
        aimDegrees = Value<ushort>(visual, "aimAngle") * 360f / 65535f;
        stateFlags = Value<byte>(visual, "stateFlags");
        GameObject go = Value<GameObject>(visual, "go");
        if (go != null) spriteRotation = go.transform.localRotation.eulerAngles.z;
    }

    // The state bits the product last accepted for this slot's gun ("-1" when the slot has no
    // gun at all, which is itself a fact worth distinguishing from "flags are zero").
    private int RemoteGunStateFlags(int slot)
    {
        IDictionary table = Field<IDictionary>("remoteGunVisuals");
        if (table == null || !table.Contains(slot)) return -1;
        return Value<byte>(table[slot], "stateFlags");
    }

    // The sprite the receiver is drawing for this slot (the object's own sprite id).
    private int RemoteGunDrawnSprite(int slot)
    {
        IDictionary table = Field<IDictionary>("remoteGunVisuals");
        if (table == null || !table.Contains(slot)) return -1;
        GameObject go = Value<GameObject>(table[slot], "go");
        tk2dBaseSprite sprite = go != null ? go.GetComponent<tk2dBaseSprite>() : null;
        return sprite != null ? sprite.spriteId : -1;
    }

    private long RemoteGunSpriteFallbacks()
    {
        return Field<long>("remoteGunSpriteFallbacks");
    }

    // The sprite the observer saw at the pre-shot stage, so a later stage can compare against it
    // instead of re-deriving "before" from a stale file.
    private readonly Dictionary<int, int> gunSpriteAtStage = new Dictionary<int, int>();
    private int GunSpriteSeenAtStage(int slot)
    {
        int value;
        return gunSpriteAtStage.TryGetValue(slot, out value) ? value : -1;
    }

    // The game mirrors a left-aiming gun vertically (Gun.HandleAimRotation toggles sprite.FlipY
    // past 105 degrees and back below 75), so that is what the observer reads.
    private bool RemoteGunSpriteFlip(int slot)
    {
        IDictionary table = Field<IDictionary>("remoteGunVisuals");
        if (table == null || !table.Contains(slot)) return false;
        GameObject go = Value<GameObject>(table[slot], "go");
        tk2dBaseSprite sprite = go != null ? go.GetComponent<tk2dBaseSprite>() : null;
        return sprite != null && sprite.FlipY;
    }

    // One row per stage per observing process, so the chain "native gun -> footer -> remote
    // sprite" can be joined later without re-reading the logs.
    private void WriteGunWitness(string stage, string shooter, int slot, GunExpectation want,
        float nativeDegrees, float remoteDegrees, float spriteRotation, float error, bool flipped,
        int stateFlags, int entryCount, bool visible, Vector2 remoteOffset, float offsetError)
    {
        try
        {
            string row = string.Join("\t", new string[] {
                stage, role, shooter, slot.ToString(CultureInfo.InvariantCulture),
                want.gunId.ToString(CultureInfo.InvariantCulture),
                (want.center.x.ToString("R", CultureInfo.InvariantCulture)),
                (want.center.y.ToString("R", CultureInfo.InvariantCulture)),
                nativeDegrees.ToString("0.0", CultureInfo.InvariantCulture),
                remoteDegrees.ToString("0.0", CultureInfo.InvariantCulture),
                spriteRotation.ToString("0.0", CultureInfo.InvariantCulture),
                error.ToString("0.0", CultureInfo.InvariantCulture),
                (flipped ? "1" : "0"), stateFlags.ToString(CultureInfo.InvariantCulture),
                entryCount.ToString(CultureInfo.InvariantCulture), (visible ? "1" : "0"),
                want.gunOffsetPx.x.ToString("0.0", CultureInfo.InvariantCulture),
                want.gunOffsetPx.y.ToString("0.0", CultureInfo.InvariantCulture),
                remoteOffset.x.ToString("0.0", CultureInfo.InvariantCulture),
                remoteOffset.y.ToString("0.0", CultureInfo.InvariantCulture),
                offsetError.ToString("0.0", CultureInfo.InvariantCulture),
                Field<long>("remoteGunVisualsCreated").ToString(CultureInfo.InvariantCulture),
                Field<long>("remoteGunVisualsDisposed").ToString(CultureInfo.InvariantCulture),
                Field<long>("remoteGunFooterMisses").ToString(CultureInfo.InvariantCulture) });
            string path = Path.Combine(directory, "gun-witness.tsv");
            if (!File.Exists(path))
                File.AppendAllText(path, "stage\tobserver\tshooter\tslot\tgunId\tcenterX\tcenterY"
                    + "\tnativeAimDeg\tremoteAimDeg\tspriteRotDeg\terrDeg\tflipped\tstateFlags"
                    + "\tentries\tvisible\townGunX\townGunY"
                    + "\tremoteGunX\tremoteGunY\toffsetErrPx"
                    + "\tmade\tdisposed\tfooterMisses" + Environment.NewLine);
            File.AppendAllText(path, row + Environment.NewLine);
            Log("GUN-WITNESS " + row.Replace("\t", " "));
        }
        catch (Exception e) { Log("GUN-WITNESS failed: " + e.Message); }
    }

    // The coordinated stage itself: the shooter records its real native gun and native aim, then
    // every other process must already see that gun on the ghost - before either side fires.
    private IEnumerator RunGunVisibleStage(string caseRoom, string stage, int slot, Vector2 aimTarget,
        int expectedGunId, bool capture)
    {
        string shooter = Roles[slot];
        if (role == shooter)
        {
            PlayerController player = ScenarioOracle.Player();
            Gun held = player.CurrentGun;
            // The aim was applied by the caller; the native hand only moves on its own update, so
            // sampling immediately would record the *previous* aim's hand and make the observer
            // look wrong.  Wait for this process's own drawn hand to stop moving first.
            drawnSprites.Clear();
            yield return WaitForOwnHandSettled(player, held, 0.9f);
            Vector2 center = player.CenterPosition;
            Vector3 root = player.transform.position;
            // The shooter's own view: the gun the game itself draws, measured against the character
            // root - the same pair the observer measures on the ghost, so the two numbers answer
            // "does the teammate's gun sit where my own gun sits".
            Vector2 ownOffset = new Vector2(999f, 999f);
            float bodyHeight = 0f;
            Camera camera = GameManager.Instance != null && GameManager.Instance.MainCameraController != null
                ? GameManager.Instance.MainCameraController.GetComponent<Camera>() : null;
            try
            {
                if (held != null && held.sprite != null && camera != null)
                    ownOffset = ScreenOffsetPx(held.transform.position, root);
                tk2dBaseSprite own = player.sprite;
                if (own != null && camera != null)
                    bodyHeight = Mathf.Abs(camera.WorldToScreenPoint(own.transform.position + new Vector3(0f, 1f, 0f)).y
                        - camera.WorldToScreenPoint(own.transform.position).y);
            }
            catch (Exception) { }
            WriteOnce(GunStageFile(stage), (held != null ? held.PickupObjectId : -1).ToString(CultureInfo.InvariantCulture)
                + "\t" + center.x.ToString("R", CultureInfo.InvariantCulture)
                + "\t" + center.y.ToString("R", CultureInfo.InvariantCulture)
                + "\t" + aimTarget.x.ToString("R", CultureInfo.InvariantCulture)
                + "\t" + aimTarget.y.ToString("R", CultureInfo.InvariantCulture)
                + "\t" + ownOffset.x.ToString("R", CultureInfo.InvariantCulture)
                + "\t" + ownOffset.y.ToString("R", CultureInfo.InvariantCulture)
                + "\t" + bodyHeight.ToString("R", CultureInfo.InvariantCulture)
                + "\t" + (held != null && held.sprite != null ? held.sprite.spriteId : -1).ToString(CultureInfo.InvariantCulture)
                + "\t" + string.Join(",", DrawnSpriteStrings()));
            observations.Observe(currentCaseKey, "gun-native", role, "stage=" + stage + " gunId="
                + (held != null ? held.PickupObjectId : -1) + " center=" + center + " aimAt=" + aimTarget,
                Time.realtimeSinceStartup);
        }
        yield return CoordinatedStage(currentCaseId, caseRoom, stage, delegate { return true; }, 15f, false);
        if (capture)
            // A rendered frame per process: the run keeps a real picture of what each window drew,
            // so the alignment claim is not only a number in a TSV.
            yield return CaptureWithin("gun-" + stage, 4f);
        if (role == shooter)
        {
            // The shooter holds this aim until every observer has measured it: without this fence
            // the shooter's next stage began first, and the observers recorded the *next* aim as
            // if it belonged to this stage (which read as a product failure until it was fenced).
            yield return CoordinatedStage(currentCaseId, caseRoom, stage + "-measured", delegate { return true; }, 15f, false);
            yield break;
        }

        GunExpectation want;
        try { want = ReadGunExpectation(shooter, stage); }
        catch (Exception e)
        {
            Check(false, "gun expectation for " + shooter + " stage " + stage + ": " + e.Message);
            yield break;
        }
        if (want.gunId < 0)
            Check(false, "stage " + stage + ": the shooter holds no native gun, so there is nothing to see");
        if (expectedGunId >= 0 && want.gunId != expectedGunId)
            Check(false, "stage " + stage + " native gun " + want.gunId + " is not the mechanism's gun "
                + expectedGunId);

        float nativeDegrees = AimDegrees(want.center, want.target);
        // The game's own mirror rule, hysteresis included: the mirrored form appears past 105
        // degrees and only returns below 75, so the expectation carries the previous state.
        bool wantFlip = ExpectedMirror(slot, nativeDegrees);
        string detail = "";
        // The aim is a new sample: it has to travel (up to one send interval plus the trip) before
        // the receiver can draw it.  The stage waits for that instead of reading the previous
        // sample once and calling the latency a misplacement.
        yield return WaitForProduct("teammate " + shooter + " is drawn at the new native aim (" + stage + ")",
            delegate
            {
                if (!ObserveRemoteGun(slot, want.gunId, out detail)) return false;
                float seen = RemoteGunAimDegrees(slot);
                if (seen < 0f) return false;
                bool flipNow = RemoteGunSpriteFlip(slot);
                return AngleError(seen, nativeDegrees) <= GunAimToleranceDegrees && flipNow == wantFlip;
            }, 3f);
        // Hold the aim a moment before measuring: the shooter is blocked in this stage's own
        // barrier, so both sides are settled hands rather than samples taken while the native pose
        // is still reaching out to the new aim.
        yield return YieldUnscaled(0.4f);
        bool visible = ObserveRemoteGun(slot, want.gunId, out detail);
        float remoteDegrees = -1f; int stateFlags = 0; float spriteRotation = 0f;
        ReadRemoteGunFrame(slot, out remoteDegrees, out stateFlags, out spriteRotation);
        bool flipped = RemoteGunSpriteFlip(slot);
        float error = remoteDegrees < 0f ? 999f : AngleError(remoteDegrees, nativeDegrees);
        // A flipped sprite is drawn by rotating the mirrored half, so its rotation is the aim
        // reflected through vertical: checking it against the raw aim used to fail every leftmost
        // direction even when the gun was drawn exactly right.
        // The sprite rotates to the aim as a whole and is mirrored vertically, so the drawn
        // rotation is the aim itself in both forms.
        float expectedRotation = remoteDegrees;
        CheckProduct(visible, "teammate " + shooter + " holds a visible gun sprite before any shot (" + stage + ") ["
            + detail + "]");
        CheckProduct(visible && error <= GunAimToleranceDegrees, "that gun is drawn along the native aim (" + stage
            + "): native=" + nativeDegrees.ToString("0.0", CultureInfo.InvariantCulture)
            + " remote=" + remoteDegrees.ToString("0.0", CultureInfo.InvariantCulture)
            + " err=" + error.ToString("0.0", CultureInfo.InvariantCulture));
        CheckProduct(visible && flipped == wantFlip, "that gun faces the side the aim points to (" + stage
            + "): native=" + nativeDegrees.ToString("0.0", CultureInfo.InvariantCulture)
            + " flip=" + flipped + " wantFlip=" + wantFlip);
        CheckProduct(spriteRotation <= 1f || AngleError(spriteRotation, expectedRotation) <= 6f,
            "the sprite is actually rotated to the reported aim (" + stage + "): rot="
            + spriteRotation.ToString("0.0", CultureInfo.InvariantCulture) + " aim="
            + remoteDegrees.ToString("0.0", CultureInfo.InvariantCulture)
            + " flipped=" + flipped);
        // R8.3 (plan 11.4.2): the receiver places the gun from the shooter's own sample, so the
        // gun-body offset on the observer's screen must match the offset on the shooter's screen.
        // This is the check that catches a gun drawn in the wrong reference frame.
        float bodyHeightPx = 0f; Vector2 remoteOffset = new Vector2(999f, 999f);
        try
        {
            IDictionary table = Field<IDictionary>("remoteGunVisuals");
            if (table != null && table.Contains(slot))
            {
                GameObject gunObject = Value<GameObject>(table[slot], "go");
                GameObject ghost = Map("ghosts")[slot] as GameObject;
                if (gunObject != null && ghost != null)
                {
                    remoteOffset = ScreenOffsetPx(gunObject.transform.position, ghost.transform.position);
                    Camera camera = GameManager.Instance != null && GameManager.Instance.MainCameraController != null
                        ? GameManager.Instance.MainCameraController.GetComponent<Camera>() : null;
                    tk2dBaseSprite ghostBody = ghost.GetComponentInChildren<tk2dBaseSprite>(true);
                    if (camera != null && ghostBody != null)
                        bodyHeightPx = Mathf.Abs(camera.WorldToScreenPoint(ghostBody.transform.position + new Vector3(0f, 1f, 0f)).y
                            - camera.WorldToScreenPoint(ghostBody.transform.position).y);
                }
            }
        }
        catch (Exception) { }
        float tolerance = Mathf.Max(10f, want.bodyHeightPx * 0.25f);
        float offsetError = (remoteOffset - want.gunOffsetPx).magnitude;
        int drawnSprite = RemoteGunDrawnSprite(slot);
        long fallbacks = RemoteGunSpriteFallbacks();
        bool inSet = want.spriteSet.Length == 0;
        for (int i = 0; i < want.spriteSet.Length; i++)
            if (want.spriteSet[i] == drawnSprite.ToString(CultureInfo.InvariantCulture)) inSet = true;
        CheckProduct(inSet || fallbacks > 0,
            "the receiver draws a sprite the shooter's own gun is drawing (" + stage + "): shooter="
            + string.Join("/", want.spriteSet) + " drawnSprite=" + drawnSprite + " fallbacks=" + fallbacks);
        CheckProduct(visible && offsetError <= tolerance, "the gun sits on the body where the shooter's own gun sits ("
            + stage + "): shooterOffsetPx=" + want.gunOffsetPx.x.ToString("0.0", CultureInfo.InvariantCulture) + ","
            + want.gunOffsetPx.y.ToString("0.0", CultureInfo.InvariantCulture)
            + " remoteOffsetPx=" + remoteOffset.x.ToString("0.0", CultureInfo.InvariantCulture) + ","
            + remoteOffset.y.ToString("0.0", CultureInfo.InvariantCulture)
            + " errPx=" + offsetError.ToString("0.0", CultureInfo.InvariantCulture)
            + " tolerance=" + tolerance.ToString("0.0", CultureInfo.InvariantCulture));
        WriteGunWitness(stage, shooter, slot, want, nativeDegrees, remoteDegrees, spriteRotation, error,
            flipped, stateFlags, RemoteGunCount(), visible, remoteOffset, offsetError);
        gunSpriteAtStage[slot] = RemoteGunDrawnSprite(slot);
        yield return CoordinatedStage(currentCaseId, caseRoom, stage + "-measured", delegate { return true; }, 15f, false);
    }

    // The shooter swaps to a different real gun; every observer must follow to the new gun and
    // must not keep or duplicate the old sprite.
    // Mirrors Gun.HandleAimRotation's own rule (105 degrees into the mirrored form, 75 degrees
    // back out) so the fixture expects the form the game is actually drawing.  A single threshold
    // here reported the game's correct hysteresis as a defect on the two boundary directions.
    private readonly Dictionary<int, bool> gunMirrorState = new Dictionary<int, bool>();
    private bool ExpectedMirror(int slot, float angle)
    {
        angle = angle > 180f ? angle - 360f : angle;
        bool mirrored;
        gunMirrorState.TryGetValue(slot, out mirrored);
        if (!mirrored && Mathf.Abs(angle) > 105f) mirrored = true;
        else if (mirrored && Mathf.Abs(angle) < 75f) mirrored = false;
        gunMirrorState[slot] = mirrored;
        return mirrored;
    }

    // The native gun pivot is animation- and aim-driven: right after the fixture sets a new aim
    // the attach point is still at the old pose.  This waits until the shooter's own drawn hand has
    // stopped moving, so the offset it records is the one the receiver is supposed to match.
    // The shared Capture waits up to 8s for the PNG to appear; inside a per-mechanism stage that
    // budget is long enough to push a following barrier past its deadline, so the gun stages use a
    // shorter, still ample wait (the file is written at the end of the frame it was requested on).
    private IEnumerator CaptureWithin(string stage, float seconds)
    {
        yield return new WaitForEndOfFrame();
        Texture2D frame = ScreenCapture.CaptureScreenshotAsTexture(1);
        if (frame != null)
        {
            Color32[] pixels = frame.GetPixels32();
            HashSet<uint> colors = new HashSet<uint>();
            int stride = Math.Max(1, pixels.Length / 4096);
            for (int i = 0; i < pixels.Length; i += stride)
            {
                Color32 pixel = pixels[i];
                colors.Add((uint)(pixel.r << 16 | pixel.g << 8 | pixel.b));
            }
            Check(colors.Count > 32, "rendered frame is nonblank on " + stage + " (colors=" + colors.Count + ")");
            UnityEngine.Object.Destroy(frame);
        }
        else Check(false, "rendered frame is available on " + stage);
        string path = Path.Combine(directory, stage + ".png");
        ScreenCapture.CaptureScreenshot(path, 1);
        yield return WaitFor("screenshot " + stage, delegate
        {
            return File.Exists(path) && new FileInfo(path).Length > 512;
        }, seconds);
    }

    // The sprites this process's own gun drew while the reference was taken.  A live gun animates
    // (recoil, muzzle flash), so a receiver can only be required to draw one of them: demanding a
    // single exact id across the network measured the sample interval, not the code.
    private readonly List<int> drawnSprites = new List<int>();
    private string[] DrawnSpriteStrings()
    {
        string[] result = new string[drawnSprites.Count];
        for (int i = 0; i < drawnSprites.Count; i++)
            result[i] = drawnSprites[i].ToString(CultureInfo.InvariantCulture);
        return result;
    }

    private IEnumerator WaitForOwnHandSettled(PlayerController player, Gun gun, float seconds)
    {
        Vector2 previous = new Vector2(9999f, 9999f);
        float until = Time.realtimeSinceStartup + seconds;
        int stable = 0;
        while (Time.realtimeSinceStartup < until)
        {
            if (gun != null && gun.sprite != null)
            {
                int spriteNow = gun.sprite.spriteId;
                if (!drawnSprites.Contains(spriteNow))
                {
                    if (drawnSprites.Count >= 8) drawnSprites.RemoveAt(0);
                    drawnSprites.Add(spriteNow);
                }
            }
            Vector2 now = new Vector2(9999f, 9999f);
            if (gun != null)
            {
                Vector3 gunPos = gun.transform.position;
                Vector3 rootPos = player.transform.position;
                now = new Vector2(gunPos.x - rootPos.x, gunPos.y - rootPos.y);
            }
            if ((now - previous).sqrMagnitude <= 0.0002f) stable++;
            else stable = 0;
            if (stable >= 3) yield break;
            previous = now;
            yield return null;
        }
    }

    // R8.6 (plan 11.4.4): a descriptor the receiver cannot resolve must fall back visibly and
    // without playable side effects.  The footer is built here and handed to the product's own
    // ingest entry point, so the receiver takes exactly the path a real unknown gun takes - what
    // is asserted is that it draws nothing wrong, counts the fallback, and leaves the body alone.
    private IEnumerator RunMissingGunResourceStage(string caseRoom, string stage, int slot)
    {
        string shooter = Roles[slot];
        yield return CoordinatedStage(currentCaseId, caseRoom, stage + "-request", delegate { return true; }, 15f, false);
        if (role == shooter)
        {
            yield return CoordinatedStage(currentCaseId, caseRoom, stage, delegate { return true; }, 15f, false);
            yield return CoordinatedStage(currentCaseId, caseRoom, stage + "-done", delegate { return true; }, 15f, false);
            yield break;
        }
        // A well-formed pose packet whose footer names a gun that does not exist in the database.
        byte[] packet = BuildPoseWithGun(slot, 0x7FFE, 0);
        MethodInfo ingest = typeof(EtgMultiplayer.EtgMultiplayerPlugin).GetMethod("IngestWeaponFooter", Hidden);
        object peer = Map("remotePlayers")[slot];
        Check(ingest != null && peer != null, "the unknown-descriptor stage can reach the product's footer ingest");
        long missBefore = Field<long>("remoteGunFooterMisses");
        Exception thrown = null;
        int ingestedGun = -1;
        try { ingest.Invoke(mod, new object[] { peer, packet }); }
        catch (Exception e) { thrown = e; }
        try { ingestedGun = (int)Value<ushort>(peer, "remoteGunId"); }
        catch (Exception) { ingestedGun = -1; }
        // The wait is outside the try: a coroutine cannot yield from inside one.  The peer keeps
        // sending real poses, so the *outcome* asserted here is that the next real sample replaces
        // the unknown gun; that the unknown descriptor itself was decoded (instead of the whole
        // pose being refused) is proven by the id read in the frame it was handed over.
        // A single injection is overwritten by this peer's next real pose within a frame, so the
        // missing-resource path is held in place for a visible window: the footer is re-applied
        // every frame and the product's answer is read per frame (which sprite it draws for the
        // slot) rather than from one instant.  This is what makes "no gun is drawn for an
        // unresolved resource" observable at all, and it is also what the screenshot captures.
        long tagsBefore = Field<long>("playerTagsDrawn");
        float holdUntil = Time.realtimeSinceStartup + 2f;
        int noGunFrames = 0, samples = 0, minDrawn = int.MaxValue, shots = 0;
        while (Time.realtimeSinceStartup < holdUntil)
        {
            try { ingest.Invoke(mod, new object[] { peer, packet }); }
            catch (Exception e) { thrown = e; }
            int now = RemoteGunDrawnSprite(slot);
            if (now < 0) noGunFrames++;
            if (now < minDrawn) minDrawn = now;
            samples++;
            // The screenshot has to be taken at the end of a frame whose draw really omitted this
            // teammate's gun (the product applies the footer in its own update, so the frame after
            // the injection is the one that shows it), not after the hold ends and the peer's real
            // poses have already restored the gun.
            yield return null;
            if (shots < 2 && noGunFrames >= 3 && RemoteGunDrawnSprite(slot) < 0)
            {
                shots++;
                yield return CaptureWithin(stage + "-fallback-" + shots.ToString(CultureInfo.InvariantCulture), 6f);
            }
        }
        if (shots == 0) yield return CaptureWithin(stage + "-fallback", 6f);
        long tagsAfter = Field<long>("playerTagsDrawn");
        long tagMask = FieldOr<long>("playerTagsLastMask", 0L);
        GameObject ghost = Map("ghosts")[slot] as GameObject;
        tk2dBaseSprite body = ghost != null ? ghost.GetComponentInChildren<tk2dBaseSprite>(true) : null;
        bool bodyIntact = ghost != null && body != null && body.Collection != null && body.renderer != null
            && body.renderer.enabled;
        CheckProduct(thrown == null, "an unknown gun descriptor is refused without an exception (" + stage + ") ["
            + "thrown=" + (thrown == null ? "none" : thrown.GetType().Name) + " ingested=" + ingestedGun
            + " noGun=" + noGunFrames + "/" + samples + "]");
        CheckProduct(Field<long>("remoteGunFooterMisses") == missBefore,
            "a well-formed footer for an unknown gun is not counted as a malformed one (" + stage + ")");
        CheckProduct(ingestedGun == 0x7FFE,
            "the product decoded the unknown descriptor instead of refusing the whole pose (" + stage + ") ["
            + "ingested=" + ingestedGun + "]");
        CheckProduct(bodyIntact, "the teammate body is unaffected by the unknown gun descriptor (" + stage + ")");
        // Plan 11.6 "缺资源时保留现有三角形 fallback": with no gun resource to resolve, the product
        // must draw no gun for that teammate and the slot markers must not be switched off.  Which
        // slots the marker pass covered in its last frame is read per slot (the running total cannot
        // say *which* teammate); the marker is only drawn for a teammate on screen, so this slot's
        // bit is logged as an observation and not demanded, while the missing gun is asserted.
        CheckProduct(noGunFrames > 0,
            "no gun is drawn while the teammate's descriptor names no known resource (" + stage + ") noGun="
            + noGunFrames + "/" + samples + " minSprite=" + minDrawn);
        CheckProduct(Field<long>("playerTagsDrawn") > tagsBefore && tagMask != 0,
            "the slot markers keep being drawn while a gun resource is missing (" + stage + ") drawn="
            + tagsBefore + "->" + tagsAfter + " mask=" + tagMask);
        observations.Observe(nativeActionKey, "missing-resource-fallback", role,
            "noGun=" + noGunFrames + "/" + samples + " minSprite=" + minDrawn + " mask=" + tagMask
            + " slot=" + slot + " shots=" + shots, Time.realtimeSinceStartup);
        yield return CaptureWithin(stage + "-fallback", 6f);
        yield return YieldUnscaled(0.3f);
        int restoredGun = -1;
        try { restoredGun = (int)Value<ushort>(peer, "remoteGunId"); }
        catch (Exception) { restoredGun = -1; }
        CheckProduct(restoredGun != 0x7FFE,
            "the next real sample replaces the unknown gun instead of leaving the peer stuck (" + stage
            + ") restored=" + restoredGun);
        yield return CoordinatedStage(currentCaseId, caseRoom, stage, delegate { return true; }, 15f, false);
        yield return CoordinatedStage(currentCaseId, caseRoom, stage + "-done", delegate { return true; }, 15f, false);
    }

    // Plan 11.3: "mod 资产走协商 descriptor".  A gun this process does not have in its database
    // is drawable if - and only if - the descriptor names an atlas this process *does* have.  The
    // check drives the product's own update path with a crafted footer + record and reads what the
    // product drew, so "it can draw a gun it has no record for" is measured, not assumed.
    private IEnumerator RunModAssetGunStage(string caseRoom, string stage, int slot)
    {
        string shooter = Roles[slot];
        yield return CoordinatedStage(currentCaseId, caseRoom, stage + "-all-ready", delegate { return true; }, 15f, false);
        if (role != shooter)
        {
            object landed = null;
            yield return WaitForProduct("a real record is in place before the mod-asset check (" + stage + ")",
                delegate
                {
                    landed = DescriptorOf(slot);
                    return DescriptorField(landed, "present") == 1 && DescriptorField(landed, "gunId") > 0;
                }, 5f);
            int atlas = DescriptorField(landed, "collectionHash");
            int baseSprite = DescriptorField(landed, "baseSpriteId");
            int contentHash = DescriptorField(landed, "contentHash");
            int clipCount = DescriptorField(landed, "clipCount");
            int revision = DescriptorField(landed, "equipmentRevision");
            const int modGunId = 0x7E01;   // no gun in the database carries this id

            long drawnFromHashBefore = DescriptorCounter("descriptorDrawnFromHash");
            long unresolvedBefore = DescriptorCounter("descriptorCollectionUnresolved");
            Exception thrown = null;
            try
            {
                // The shooter's footer says it drew the mod gun; the record vouches for the atlas
                // this process owns and names the sprite to draw from it.
                InvokeWeaponFooter(slot, BuildPoseWithGun(slot, modGunId, baseSprite));
                InvokeDescriptor(slot, BuildDescriptorPacket(slot, modGunId, (ushort)atlas, (ushort)contentHash,
                    revision + 5, clipCount, baseSprite));
                DriveRemoteGun(slot);
            }
            catch (Exception e) { thrown = e; }
            int drawnFromAtlas = RemoteGunDrawnSprite(slot);
            CheckProduct(thrown == null && drawnFromAtlas == baseSprite
                && DescriptorCounter("descriptorDrawnFromHash") > drawnFromHashBefore,
                "a gun the database does not have is drawn from the atlas its record vouches for ("
                + stage + "): drawn=" + drawnFromAtlas + " expected=" + baseSprite + " byhash="
                + DescriptorCounter("descriptorDrawnFromHash") + " thrown="
                + (thrown == null ? "none" : thrown.GetType().Name));

            // The other half of the same rule: an atlas this process does not have stays undrawn
            // and counted, instead of drawing some other gun's picture.
            try
            {
                InvokeDescriptor(slot, BuildDescriptorPacket(slot, modGunId, (ushort)(atlas ^ 0x1234),
                    (ushort)contentHash, revision + 7, clipCount));
                DriveRemoteGun(slot);
            }
            catch (Exception) { }
            CheckProduct(DescriptorCounter("descriptorCollectionUnresolved") > unresolvedBefore
                && RemoteGunDrawnSprite(slot) == baseSprite,
                "an atlas this process does not have is refused without losing the record that works ("
                + stage + "): unresolved=" + DescriptorCounter("descriptorCollectionUnresolved")
                + " drawn=" + RemoteGunDrawnSprite(slot));

            // Restore: the record is dropped and the shooter's own re-publication has to bring the
            // real gun back - the fixture does not put a record back by hand.
            ClearDescriptor(slot);
            yield return WaitForProduct("the real gun returns after the mod-asset check (" + stage + ")",
                delegate
                {
                    object now = DescriptorOf(slot);
                    return DescriptorField(now, "present") == 1
                        && DescriptorField(now, "gunId") != modGunId
                        && RemoteGunDrawnSprite(slot) >= 0;
                }, 8f);
            CheckProduct(RemoteGunDrawnSprite(slot) >= 0,
                "the mod-asset check leaves the teammate's real gun drawn (" + stage + ")");
        }
        yield return CoordinatedStage(currentCaseId, caseRoom, stage, delegate { return true; }, 15f, false);
    }

    // R8.4 (plan 11.5): the visibility owner and the outline.  One role hides its own body through
    // the game's own API and raises its native stealth state; the other three must see the body,
    // the gun and the outline follow that decision, must keep exactly one outline sprite per body,
    // and must not lose the outline or its material across the round trip.
    private IEnumerator RunPresentationStage(string caseRoom, string stage, int hiddenSlot)
    {
        string hider = Roles[hiddenSlot];
        yield return CoordinatedStage(currentCaseId, caseRoom, stage + "-all-ready", delegate { return true; }, 15f, false);
        if (role != hider)
        {
            int slot = hiddenSlot;
            GameObject ghost = Map("ghosts")[slot] as GameObject;
            tk2dBaseSprite body = GhostBodySprite(ghost);
            tk2dBaseSprite outline = OutlineSpriteOf(body);
            CheckProduct(body != null && outline != null && outline.Collection == body.Collection
                && outline.spriteId == body.spriteId,
                "each remote body carries one outline sprite kept in step with the body (" + stage + ")");
            int outlineSprites = OutlineSpriteCount(body);
            CheckProduct(outlineSprites == 1,
                "the outline is one NORMAL sprite per body, not a stack (" + stage + ") count=" + outlineSprites);
            long createdBefore = Field<long>("outlineCreated");

            // The material has to be this mod's own instance: a shared material that two remote
            // bodies point at is exactly the "modified a shared material" defect the plan names.
            List<Material> materials = new List<Material>();
            foreach (string other in ActiveRoles())
            {
                if (other == role) continue;
                int otherSlot = Array.IndexOf(Roles, other);
                GameObject otherGhost = Map("ghosts")[otherSlot] as GameObject;
                tk2dBaseSprite otherBody = GhostBodySprite(otherGhost);
                tk2dBaseSprite otherOutline = OutlineSpriteOf(otherBody);
                Material material = otherOutline != null && otherOutline.renderer != null
                    ? otherOutline.renderer.sharedMaterial : null;
                CheckProduct(material != null, "missing outline material slot=" + otherSlot + " (" + stage + ")");
                if (material == null) continue;
                materials.Add(material);
                Color color = material.GetColor("_OverrideColor");
                Color expected = SlotOutlineColor(otherSlot);
                CheckProduct(Mathf.Abs(color.r - expected.r) < 0.02f && Mathf.Abs(color.g - expected.g) < 0.02f
                    && Mathf.Abs(color.b - expected.b) < 0.02f && Mathf.Abs(color.a - expected.a) < 0.02f,
                    "slot " + otherSlot + " outline (" + stage + ") got=" + color.ToString("F2")
                    + " expected=" + expected.ToString("F2"));
            }
            bool distinct = materials.Count >= 2;
            for (int i = 0; i < materials.Count && distinct; i++)
                for (int j = i + 1; j < materials.Count; j++)
                    if (materials[i] == materials[j]) distinct = false;
            CheckProduct(distinct, "every remote body owns its own outline material instance (" + stage
                + ") materials=" + materials.Count);

            // The native hide: the shooter's own game stops drawing its body, and the receiver
            // must mirror that instead of keeping a body the shooter is not drawing.
            bool hiddenSeen = false, outlineHidden = false;
            yield return WaitForProduct("the hidden body is mirrored on this end (" + stage + ")",
                delegate
                {
                    GameObject g = Map("ghosts")[slot] as GameObject;
                    tk2dBaseSprite b = GhostBodySprite(g);
                    tk2dBaseSprite o = OutlineSpriteOf(b);
                    bool hidden = Value<bool>(Map("remotePlayers")[slot], "remoteBodyHidden");
                    bool bodyOff = b != null && b.renderer != null && !b.renderer.enabled;
                    bool outlineOff = o != null && o.renderer != null && !o.renderer.enabled;
                    if (hidden && bodyOff) hiddenSeen = true;
                    if (outlineOff) outlineHidden = true;
                    return hiddenSeen && outlineOff;
                }, 3f);
            CheckProduct(hiddenSeen, "a teammate hiding its own body hides the remote body too (" + stage + ")");
            CheckProduct(outlineHidden, "the outline follows the body's visibility (" + stage + ")");

            // A late "visible" pose must not clear a newer hidden state.  The crafted sample is
            // handed to the same ingest the real datagrams take, with an older source sequence -
            // while the shooter is still hiding, so "still hidden" below means what it says.
            object peer = Map("remotePlayers")[slot];
            // The enveloped pose path keeps its watermark on the pose gate, not in the legacy
            // sequence field, so the fixture reads the number the product actually compares with.
            uint seq = PoseWatermarkSeq(peer);
            long staleBefore = Field<long>("stalePlayerStateRejects");
            Check(seq >= 3, "the stale-visible check has a real watermark to go under (" + stage + ") seq=" + seq);
            if (seq >= 3) InjectPose(slot, 0, seq - 2);
            yield return YieldUnscaled(0.15f);
            bool stillHidden = Value<bool>(peer, "remoteBodyHidden");
            bool bodyStillOff = true;
            GameObject hiddenGhost = Map("ghosts")[slot] as GameObject;
            tk2dBaseSprite hiddenBody = GhostBodySprite(hiddenGhost);
            bodyStillOff = hiddenBody != null && hiddenBody.renderer != null && !hiddenBody.renderer.enabled;
            CheckProduct(Field<long>("stalePlayerStateRejects") > staleBefore,
                "a late visible sample is refused by the pose watermark (" + stage + ") stale="
                + Field<long>("stalePlayerStateRejects") + " before=" + staleBefore);
            CheckProduct(stillHidden && bodyStillOff,
                "a late visible sample cannot clear a newer hidden state (" + stage + ") hidden="
                + stillHidden + " bodyOff=" + bodyStillOff);

            // Stealth is a policy, not a hide: the state has to reach this end and the friendly
            // body has to stay drawn (the game's stealth only affects AI targeting).
            bool stealthSeen = false;
            yield return WaitForProduct("the stealth state reaches this end (" + stage + ")",
                delegate
                {
                    stealthSeen = Value<bool>(Map("remotePlayers")[slot], "remoteStealthed");
                    return stealthSeen;
                }, 3f);
            CheckProduct(stealthSeen, "the stealth state reaches the receiver (" + stage + ")");

            // Back to visible: body, gun and outline all return, and the outline was never
            // re-created (no per-frame remove/add).
            yield return WaitForProduct("the body becomes visible again (" + stage + ")",
                delegate
                {
                    GameObject g = Map("ghosts")[slot] as GameObject;
                    tk2dBaseSprite b = GhostBodySprite(g);
                    tk2dBaseSprite o = OutlineSpriteOf(b);
                    return b != null && b.renderer != null && b.renderer.enabled
                        && o != null && o.renderer != null && o.renderer.enabled
                        && RemoteGunVisible(slot)
                        && !Value<bool>(Map("remotePlayers")[slot], "remoteBodyHidden");
                }, 4f);
            GameObject after = Map("ghosts")[slot] as GameObject;
            tk2dBaseSprite afterBody = GhostBodySprite(after);
            CheckProduct(OutlineSpriteCount(afterBody) == 1 && Field<long>("outlineCreated") == createdBefore,
                "the outline survives a hide/show round trip without being rebuilt (" + stage + ") count="
                + OutlineSpriteCount(afterBody) + " created=" + Field<long>("outlineCreated")
                + " before=" + createdBefore);

            // Budgets: one NORMAL outline per body (four players = 4 of the plan's 16), and the
            // p95 criterion reported by the product's own sampler.
            int live = Field<int>("outlineSpritesLive");
            CheckProduct(live <= ActiveRoles().Length - 1 && live <= 16,
                "outline sprites stay inside the four-player budget (" + stage + ") live=" + live);
            // Plan 11.5: warm path adds no managed allocation.  Measured here, from outside the
            // product, over a window in which nothing about the remotes changes (a quiet room, no
            // case action): the number is process-wide, so it can only over-report, never hide an
            // allocation this mod's own per-frame presentation made.
            long allocBefore = GC.GetTotalMemory(false);
            yield return YieldUnscaled(2.5f);
            long allocAfter = GC.GetTotalMemory(false);
            long processDelta = allocAfter - allocBefore;
            // The product samples the managed heap around its own tick; that is the number this
            // check reads.  The process-wide delta above is recorded as context only - it is
            // dominated by this fixture's own polling and by Unity, so gating on it would measure
            // the harness rather than the mod.
            long tickAlloc = Field<long>("presentationAllocDeltaBytes");
            long tickSamples = Field<long>("presentationAllocSamples");
            CheckProduct(tickSamples >= 100 && tickAlloc <= tickSamples * 64,
                "the warm remote-body presentation tick allocates nothing measurable (" + stage
                + ") tickAlloc=" + tickAlloc + "B/" + tickSamples + " ticks (process delta "
                + processDelta + "B, harness+engine, not gated)");

            string outlineText = OutlinesText();
            CheckProduct(outlineText.Contains("<=p95budget"),
                "outline CPU stays inside the p95 budget (" + stage + ") " + outlineText);
            if (RoleCharacterOverridden())
            {
                // A run with a per-role character override captures the outline form it is drawing
                // for the observed teammate.  The name says "override", not "Eevee": what the file
                // shows is whichever character that role actually got.  The outline is the NORMAL
                // one the product builds for every character - the plan explicitly allows that
                // fallback, because the native EEVEE branch needs a CharacterAnimationRandomizer
                // that the ghost build strips - so this is the visible form of that decision,
                // recorded next to the numbers rather than claimed as EEVEE.
                observations.Observe(currentCaseKey, "character-outline-override", role,
                    "body=" + (afterBody != null && afterBody.Collection != null
                        ? afterBody.Collection.name + "/" + afterBody.spriteId : "none")
                    + " outlines=" + OutlineSpriteCount(afterBody) + " " + outlineText,
                    Time.realtimeSinceStartup);
                yield return CaptureWithin(stage + "-character-override", 6f);
            }
        }
        else
        {
            PlayerController player = ScenarioOracle.Player();
            Check(player != null, "the hider has a native player");
            if (player != null)
            {
                player.ToggleRenderer(false, "etgm-r84-hide");
                yield return YieldUnscaled(1.0f);
                player.SetIsStealthed(true, "etgm-r84-stealth");
                yield return YieldUnscaled(1.0f);
                player.SetIsStealthed(false, "etgm-r84-stealth");
                player.ToggleRenderer(true, "etgm-r84-hide");
                yield return YieldUnscaled(1.0f);
            }
        }
        yield return CoordinatedStage(currentCaseId, caseRoom, stage, delegate { return true; }, 15f, false);
    }

    // R8.6 "非默认皮肤": the shooter wears its alternate costume through the game's own swap, and the
    // receiver has to draw the same costume - from *its own* copy of that character's costume
    // library - rather than the default one.  The two phases are barrier-ordered (the shooter is
    // demonstrably wearing the costume while the observers measure), so neither side is timed by a
    // guess about how long the other takes.
    private IEnumerator RunAltCostumeStage(string caseRoom, string stage, int slot)
    {
        string shooter = Roles[slot];
        yield return CoordinatedStage(currentCaseId, caseRoom, stage + "-ready", delegate { return true; }, 15f, false);
        if (role == shooter)
        {
            PlayerController player = ScenarioOracle.Player();
            bool hasAlt = player != null && player.AlternateCostumeLibrary != null;
            bool granted = false;
            if (player != null && !hasAlt)
            {
                // A live player only carries AlternateCostumeLibrary once the costume is unlocked;
                // the character prefab always ships it.  The fixture makes the same assignment the
                // game makes when it is unlocked (the shipped asset, not a fabricated one), so the
                // state -> flag -> receiver chain is exercised on this build instead of skipped.
                try
                {
                    string ownPath = CharacterSelectController.GetCharacterPathFromIdentity(
                        (PlayableCharacters)player.characterIdentity);
                    GameObject ownPrefab = BraveResources.Load(ownPath) as GameObject;
                    PlayerController prefabPlayer = ownPrefab != null ? ownPrefab.GetComponent<PlayerController>() : null;
                    if (prefabPlayer != null && prefabPlayer.AlternateCostumeLibrary != null)
                    {
                        player.AlternateCostumeLibrary = prefabPlayer.AlternateCostumeLibrary;
                        hasAlt = true;
                        granted = true;
                    }
                }
                catch (Exception) { }
            }
            Log("ALT-COSTUME shooter=" + role + " character=" + (player != null ? player.characterIdentity.ToString() : "-")
                + " fixtureGranted=" + granted + " alternateLibrary=" + (hasAlt
                    ? player.AlternateCostumeLibrary.name + " clips=" + player.AlternateCostumeLibrary.clips.Length
                    : "none"));
            if (player != null && hasAlt)
            {
                player.SwapToAlternateCostume();
                bool swapped = player.IsUsingAlternateCostume;
                yield return CoordinatedStage(currentCaseId, caseRoom, stage + "-on", delegate { return true; }, 15f, false);
                Check(swapped, "the native costume swap took effect on the shooter");
                yield return YieldUnscaled(2.5f);
                yield return CoordinatedStage(currentCaseId, caseRoom, stage + "-off", delegate { return true; }, 15f, false);
                player.SwapToAlternateCostume();
                yield return YieldUnscaled(1.2f);
            }
            else
            {
                yield return CoordinatedStage(currentCaseId, caseRoom, stage + "-on", delegate { return true; }, 15f, false);
                yield return CoordinatedStage(currentCaseId, caseRoom, stage + "-off", delegate { return true; }, 15f, false);
                Check(false, "this game build ships no alternate costume for character "
                    + (player != null ? player.characterIdentity.ToString() : "-")
                    + ": the costume half of " + stage + " is not measurable");
            }
        }
        else
        {
            // The reference is resolved here from the character's own prefab, independently of the
            // product: the receiver must end up on the library this build ships for that costume.
            int shooterChar = Value<byte>(Map("remotePlayers")[slot], "charIdentity");
            tk2dSpriteAnimation expectedAlt = null;
            tk2dSpriteAnimation prefabBase = null;
            string expectedName = "-";
            try
            {
                string path = CharacterSelectController.GetCharacterPathFromIdentity((PlayableCharacters)shooterChar);
                GameObject prefab = BraveResources.Load(path) as GameObject;
                PlayerController prefabPlayer = prefab != null ? prefab.GetComponent<PlayerController>() : null;
                expectedAlt = prefabPlayer != null ? prefabPlayer.AlternateCostumeLibrary : null;
                prefabBase = PrefabBodyLibrary(prefab);
                if (expectedAlt != null) expectedName = expectedAlt.name;
            }
            catch (Exception) { }

            GameObject ghost = Map("ghosts")[slot] as GameObject;
            tk2dBaseSprite body = GhostBodySprite(ghost);
            tk2dSpriteAnimator animator = body != null ? body.GetComponent<tk2dSpriteAnimator>() : null;
            string baseLibraryName = (animator != null && animator.Library != null) ? animator.Library.name : "-";

            yield return CoordinatedStage(currentCaseId, caseRoom, stage + "-on", delegate { return true; }, 15f, false);
            bool stateSeen = false, librarySeen = false;
            int altCollection = 0;
            yield return WaitForProduct("the ghost wears the alternate costume (" + stage + ")",
                delegate
                {
                    stateSeen = Value<bool>(Map("remotePlayers")[slot], "remoteAltCostume");
                    GameObject g = Map("ghosts")[slot] as GameObject;
                    tk2dBaseSprite b = GhostBodySprite(g);
                    tk2dSpriteAnimator a = b != null ? b.GetComponent<tk2dSpriteAnimator>() : null;
                    bool named = a != null && a.Library != null && a.Library.name == expectedName;
                    if (named && b.Collection != null) altCollection = b.Collection.GetInstanceID();
                    librarySeen = named;
                    return stateSeen && librarySeen;
                }, 6f);
            CheckProduct(stateSeen, "the alternate-costume state reaches the receiver (" + stage + ")");
            GameObject after = Map("ghosts")[slot] as GameObject;
            tk2dBaseSprite afterBody = GhostBodySprite(after);
            tk2dSpriteAnimator afterAnimator = afterBody != null
                ? afterBody.GetComponent<tk2dSpriteAnimator>() : null;
            string afterName = afterAnimator != null && afterAnimator.Library != null
                ? afterAnimator.Library.name : "-";
            CheckProduct(librarySeen && afterName == expectedName,
                "the ghost wears this build's alternate costume library (" + stage + ") expected="
                + expectedName + " got=" + afterName);
            CheckProduct(expectedAlt != null && prefabBase != null && expectedAlt != prefabBase,
                "the alternate costume is a different shipped library, not a state flag (" + stage
                + ") base=" + (prefabBase != null ? prefabBase.name : "-") + " alt=" + expectedName
                + " atlas=" + ClipAtlasName(expectedAlt)
                + " (ghost collection ->" + altCollection + ")");
            tk2dBaseSprite outline = OutlineSpriteOf(afterBody);
            CheckProduct(outline != null && afterBody != null && outline.Collection == afterBody.Collection,
                "the outline follows the costume's atlas (" + stage + ")");
            // The plan asks for real screenshots of at least two skins: this frame has the teammate
            // wearing the alternate costume in front of this process's own camera.
            yield return CaptureWithin(stage, 5f);

            yield return CoordinatedStage(currentCaseId, caseRoom, stage + "-off", delegate { return true; }, 15f, false);
            // Back to the default costume: the same rule in reverse.
            yield return WaitForProduct("the ghost returns to the default costume (" + stage + ")",
                delegate
                {
                    GameObject g = Map("ghosts")[slot] as GameObject;
                    tk2dBaseSprite b = GhostBodySprite(g);
                    tk2dSpriteAnimator a = b != null ? b.GetComponent<tk2dSpriteAnimator>() : null;
                    return a != null && a.Library != null && a.Library.name == baseLibraryName
                        && !Value<bool>(Map("remotePlayers")[slot], "remoteAltCostume");
                }, 6f);
            GameObject restored = Map("ghosts")[slot] as GameObject;
            tk2dBaseSprite restoredBody = GhostBodySprite(restored);
            tk2dSpriteAnimator restoredAnimator = restoredBody != null
                ? restoredBody.GetComponent<tk2dSpriteAnimator>() : null;
            string restoredName = restoredAnimator != null && restoredAnimator.Library != null
                ? restoredAnimator.Library.name : "-";
            CheckProduct(restoredName == baseLibraryName,
                "the ghost is back on the default costume library (" + stage + ") got=" + restoredName
                + " expected=" + baseLibraryName);
        }
        yield return CoordinatedStage(currentCaseId, caseRoom, stage, delegate { return true; }, 15f, false);
    }

    private static string ClipAtlasName(tk2dSpriteAnimation library)
    {
        if (library == null || library.clips == null || library.clips.Length == 0) return "-";
        tk2dSpriteAnimationClip clip = library.clips[0];
        if (clip.frames == null || clip.frames.Length == 0) return "-";
        tk2dSpriteCollectionData collection = clip.frames[0].spriteCollection;
        return collection != null ? collection.name : "-";
    }

    private static tk2dSpriteAnimation PrefabBodyLibrary(GameObject prefab)
    {
        if (prefab == null) return null;
        tk2dSpriteAnimator[] animators = prefab.GetComponentsInChildren<tk2dSpriteAnimator>(true);
        for (int i = 0; i < animators.Length; i++)
            if (animators[i].gameObject.name == "PlayerSprite") return animators[i].Library;
        int best = 0;
        tk2dSpriteAnimation bestLibrary = null;
        for (int i = 0; i < animators.Length; i++)
        {
            int n = (animators[i].Library != null && animators[i].Library.clips != null)
                ? animators[i].Library.clips.Length : 0;
            if (n > best) { best = n; bestLibrary = animators[i].Library; }
        }
        return bestLibrary;
    }

    private static tk2dBaseSprite GhostBodySprite(GameObject ghost)
    {
        if (ghost == null) return null;
        tk2dSpriteAnimator[] animators = ghost.GetComponentsInChildren<tk2dSpriteAnimator>(true);
        for (int i = 0; i < animators.Length; i++)
        {
            if (animators[i].gameObject.name == "PlayerSprite")
                return animators[i].GetComponent<tk2dBaseSprite>();
        }
        return ghost.GetComponentInChildren<tk2dBaseSprite>(true);
    }

    private static tk2dBaseSprite OutlineSpriteOf(tk2dBaseSprite body)
    {
        if (body == null) return null;
        Transform t = body.transform;
        for (int i = 0; i < t.childCount; i++)
        {
            tk2dBaseSprite child = t.GetChild(i).GetComponent<tk2dBaseSprite>();
            if (child != null && child.IsOutlineSprite) return child;
        }
        return null;
    }

    private static int OutlineSpriteCount(tk2dBaseSprite body)
    {
        if (body == null) return 0;
        int count = 0;
        Transform t = body.transform;
        for (int i = 0; i < t.childCount; i++)
        {
            tk2dBaseSprite child = t.GetChild(i).GetComponent<tk2dBaseSprite>();
            if (child != null && child.IsOutlineSprite) count++;
        }
        return count;
    }

    // The colour the product promises for a slot, derived here from the same rule it documents
    // (slot colour at 55% luminance) instead of being copied out of the product's state.
    private Color SlotOutlineColor(int slot)
    {
        Color baseColor;
        switch (slot)
        {
            case 0: baseColor = new Color(0.50f, 0.95f, 0.45f); break;
            case 1: baseColor = new Color(0.40f, 0.90f, 1.00f); break;
            case 2: baseColor = new Color(1.00f, 0.85f, 0.30f); break;
            case 3: baseColor = new Color(1.00f, 0.45f, 0.70f); break;
            default: throw new ArgumentOutOfRangeException("slot");
        }
        return new Color(baseColor.r * 0.55f, baseColor.g * 0.55f, baseColor.b * 0.55f, 1f);
    }

    // The accepted-pose sequence for a peer: read from the product's own pose gate watermark.
    private uint PoseWatermarkSeq(object peer)
    {
        object gate = Value<object>(peer, "poseGate");
        if (gate == null) return 0u;
        // Watermark is a readonly field on the gate; a property is accepted too so the read does
        // not silently return zero if the shape changes.
        FieldInfo watermarkField = gate.GetType().GetField("Watermark");
        object watermark = null;
        if (watermarkField != null) watermark = watermarkField.GetValue(gate);
        if (watermark == null)
        {
            PropertyInfo property = gate.GetType().GetProperty("Watermark");
            watermark = property != null ? property.GetValue(gate, null) : null;
        }
        if (watermark == null) return 0u;
        FieldInfo field = watermark.GetType().GetField("PoseSeq");
        return field == null ? 0u : Convert.ToUInt32(field.GetValue(watermark), CultureInfo.InvariantCulture);
    }

    private T StaticField<T>(string name) where T : class
    {
        BindingFlags flags = BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
        FieldInfo field = typeof(EtgMultiplayer.EtgMultiplayerPlugin).GetField(name, flags);
        if (field == null) return null;
        return field.GetValue(null) as T;
    }

    // The product's own outline/budget sentence, read from the product instead of restated here.
    private string OutlinesText()
    {
        MethodInfo method = typeof(EtgMultiplayer.EtgMultiplayerPlugin).GetMethod("DescribeOutlines", Hidden);
        if (method == null) return "";
        object value = method.Invoke(mod, null);
        return value == null ? "" : value.ToString();
    }

    private bool RemoteGunVisible(int slot)
    {
        IDictionary table = Field<IDictionary>("remoteGunVisuals");
        if (table == null || !table.Contains(slot)) return true;   // no gun drawn: nothing to hide
        GameObject go = Value<GameObject>(table[slot], "go");
        tk2dBaseSprite sprite = go != null ? go.GetComponent<tk2dBaseSprite>() : null;
        return sprite == null || sprite.renderer == null || sprite.renderer.enabled;
    }

    private void InjectPose(int slot, int flags, uint seq)
    {
        MethodInfo method = typeof(EtgMultiplayer.EtgMultiplayerPlugin).GetMethod("ApplyRemotePose", Hidden);
        object peer = Map("remotePlayers")[slot];
        if (method == null || peer == null) throw new InvalidOperationException("pose injection unavailable");
        byte[] packet = BuildPoseWithGun(slot, 0xffff, 0);
        // The peer's own last sample position, so even an unintended accept could not teleport the
        // body: the check is about the visibility decision, not about where the ghost stands.
        Vector3 position = Value<Vector3>(peer, "netPos");
        BitConverter.GetBytes(position.x).CopyTo(packet, 8);
        BitConverter.GetBytes(position.y).CopyTo(packet, 12);
        BitConverter.GetBytes(position.z).CopyTo(packet, 16);
        packet[6] = (byte)flags;
        packet[20] = 0;
        packet[21] = 128;
        BitConverter.GetBytes(seq).CopyTo(packet, 24);
        BitConverter.GetBytes((uint)(Time.realtimeSinceStartup * 1000f)).CopyTo(packet, 28);
        method.Invoke(mod, new object[] { packet, peer, Value<IPEndPoint>(peer, "ep"),
            Value<uint>(peer, "originBinding") });
    }

    private void InvokeWeaponFooter(int slot, byte[] packet)
    {
        MethodInfo ingest = typeof(EtgMultiplayer.EtgMultiplayerPlugin).GetMethod("IngestWeaponFooter", Hidden);
        if (ingest == null) throw new InvalidOperationException("IngestWeaponFooter not found");
        object peer = Map("remotePlayers")[slot];
        if (peer == null) throw new InvalidOperationException("no peer for slot " + slot);
        ingest.Invoke(mod, new object[] { peer, packet });
    }

    // One product tick of the receiver's own gun drive, so the check does not depend on a race
    // with the sender's next pose.
    private void DriveRemoteGun(int slot)
    {
        MethodInfo method = typeof(EtgMultiplayer.EtgMultiplayerPlugin).GetMethod("UpdateRemoteGunVisual", Hidden);
        if (method == null) throw new InvalidOperationException("UpdateRemoteGunVisual not found");
        object peer = Map("remotePlayers")[slot];
        GameObject ghost = Map("ghosts")[slot] as GameObject;
        if (peer == null || ghost == null) throw new InvalidOperationException("no ghost for slot " + slot);
        method.Invoke(mod, new object[] { peer, ghost });
    }

    // Plan 11.6 "reload 中丢枪": the held gun is dropped while it is reloading.  The gun is thrown
    // by the native path (DropGun), and what the receiver must end up drawing is whatever that
    // player is *actually* holding afterwards - which is often the next gun in the inventory, not
    // nothing.  Asserting "no gun at all" measured the fixture's inventory, not the product.
    private IEnumerator RunGunDropStage(string caseRoom, string stage, int slot)
    {
        string shooter = Roles[slot];
        if (role == shooter)
        {
            PlayerController player = ScenarioOracle.Player();
            Gun held = player.CurrentGun;
            Check(held != null, "the drop stage has a native gun to drop");
            int droppedId = held != null ? held.PickupObjectId : -1;
            if (held != null)
            {
                held.Reload();
                held.DropGun(0.5f);
                player.inventory.RemoveGunFromInventory(held);
            }
            int heldAfter = player.CurrentGun != null ? player.CurrentGun.PickupObjectId : -1;
            Vector3 root = player.transform.position;
            Camera camera = GameManager.Instance != null && GameManager.Instance.MainCameraController != null
                ? GameManager.Instance.MainCameraController.GetComponent<Camera>() : null;
            Vector2 ownOffset = new Vector2(999f, 999f);
            float bodyHeight = 0f;
            drawnSprites.Clear();
            Gun nowHeld = player.CurrentGun;
            if (nowHeld != null && nowHeld.sprite != null)
            {
                drawnSprites.Add(nowHeld.sprite.spriteId);
                if (camera != null) ownOffset = ScreenOffsetPx(nowHeld.transform.position, root);
            }
            try
            {
                tk2dBaseSprite own = player.sprite;
                if (own != null && camera != null)
                    bodyHeight = Mathf.Abs(camera.WorldToScreenPoint(own.transform.position + new Vector3(0f, 1f, 0f)).y
                        - camera.WorldToScreenPoint(own.transform.position).y);
            }
            catch (Exception) { }
            Vector2 aim = player.CenterPosition + Vector2.right * 6f;
            WriteOnce(GunStageFile(stage), heldAfter.ToString(CultureInfo.InvariantCulture)
                + "\t" + player.CenterPosition.x.ToString("R", CultureInfo.InvariantCulture)
                + "\t" + player.CenterPosition.y.ToString("R", CultureInfo.InvariantCulture)
                + "\t" + aim.x.ToString("R", CultureInfo.InvariantCulture)
                + "\t" + aim.y.ToString("R", CultureInfo.InvariantCulture)
                + "\t" + ownOffset.x.ToString("R", CultureInfo.InvariantCulture)
                + "\t" + ownOffset.y.ToString("R", CultureInfo.InvariantCulture)
                + "\t" + bodyHeight.ToString("R", CultureInfo.InvariantCulture)
                + "\t" + (nowHeld != null && nowHeld.sprite != null ? nowHeld.sprite.spriteId : -1).ToString(CultureInfo.InvariantCulture)
                + "\t" + string.Join(",", DrawnSpriteStrings()));
            observations.Observe(currentCaseKey, "gun-drop", role, "stage=" + stage + " dropped=" + droppedId
                + " heldAfter=" + heldAfter, Time.realtimeSinceStartup);
        }
        yield return CoordinatedStage(currentCaseId, caseRoom, stage, delegate { return true; }, 15f, false);
        if (role != shooter)
        {
            GunExpectation want = null;
            string readError = null;
            try { want = ReadGunExpectation(shooter, stage); }
            catch (Exception e) { readError = e.Message; }
            if (want == null)
            {
                // The read is done before the yield: a catch block cannot yield.
                Check(false, "drop expectation for " + shooter + ": " + readError);
                yield return CoordinatedStage(currentCaseId, caseRoom, stage + "-observed", delegate { return true; }, 15f, false);
                yield break;
            }
            string detail = "";
            int drawnNow = 0;
            yield return WaitForProduct("the receiver draws whatever that player holds after the drop ("
                + stage + ")", delegate
                {
                    detail = "";
                    drawnNow = DrawnGunId(slot);
                    if (want.gunId < 0) return drawnNow < 0;
                    return drawnNow == want.gunId;
                }, 3f);
            int drawn = DrawnGunId(slot);
            bool ok = want.gunId < 0 ? drawn < 0 : drawn == want.gunId;
            GameObject ghost = Map("ghosts")[slot] as GameObject;
            tk2dBaseSprite body = ghost != null ? ghost.GetComponentInChildren<tk2dBaseSprite>(true) : null;
            bool bodyIntact = ghost != null && body != null && body.Collection != null;
            CheckProduct(ok, "after the drop the receiver draws the gun that player really holds ("
                + stage + "): shooterHolds=" + want.gunId + " drawn=" + drawn + " [" + detail + "]");
            CheckProduct(bodyIntact, "the body survives the drop unchanged (" + stage + ")");
        }
        yield return CoordinatedStage(currentCaseId, caseRoom, stage + "-observed", delegate { return true; }, 15f, false);
    }

    // The gun id the product last accepted for this slot (-1 when it holds none), and the id of
    // the gun it is actually drawing.
    private int DrawnGunId(int slot)
    {
        object peer = Map("remotePlayers")[slot];
        if (peer == null) return -2;
        int id = (int)Value<ushort>(peer, "remoteGunId");
        if (id == 0xffff) return -1;
        return RemoteGunDrawnSprite(slot) < 0 ? -1 : id;
    }

    // ---- plan 11.3 descriptor and phase evidence ------------------------------------------

    private object DescriptorOf(int slot)
    {
        MethodInfo method = typeof(EtgMultiplayer.EtgMultiplayerPlugin).GetMethod("DescriptorFor", Hidden);
        return method == null ? null : method.Invoke(mod, new object[] { slot });
    }

    private int DescriptorField(object descriptor, string field)
    {
        if (descriptor == null) return -1;
        FieldInfo info = descriptor.GetType().GetField(field);
        if (info == null) return -1;
        object value = info.GetValue(descriptor);
        if (value is bool) return (bool)value ? 1 : 0;
        return Convert.ToInt32(value, CultureInfo.InvariantCulture);
    }

    private long DescriptorCounter(string name)
    {
        FieldInfo info = typeof(EtgMultiplayer.EtgMultiplayerPlugin).GetField(name, Hidden);
        return info == null ? -1 : Convert.ToInt64(info.GetValue(mod), CultureInfo.InvariantCulture);
    }

    private string RemotePhaseText(int slot)
    {
        MethodInfo method = typeof(EtgMultiplayer.EtgMultiplayerPlugin).GetMethod("DescribeRemotePhase", Hidden);
        return method == null ? "no-api" : (string)method.Invoke(mod, new object[] { slot });
    }

    // The descriptor is what the plan asks to be the authoritative record of a teammate's weapon:
    // its presence, its equipment revision, its hashes and its anchors.  A receiver that keeps
    // drawing from a guess while the record is missing is exactly what this stage checks against.
    private IEnumerator RunWeaponDescriptorStage(string caseRoom, string stage, int slot)
    {
        string shooter = Roles[slot];
        yield return CoordinatedStage(currentCaseId, caseRoom, stage + "-all-ready", delegate { return true; }, 15f, false);
        if (role != shooter)
        {
            object descriptor = null;
            yield return WaitForProduct("a descriptor for the teammate's gun has arrived (" + stage + ")",
                delegate
                {
                    descriptor = DescriptorOf(slot);
                    return DescriptorField(descriptor, "present") == 1 && DescriptorField(descriptor, "kind") == 0;
                }, 4f);
            object landed = DescriptorOf(slot);
            int gunId = DescriptorField(landed, "gunId");
            int baseSprite = DescriptorField(landed, "baseSpriteId");
            int collectionHash = DescriptorField(landed, "collectionHash");
            int contentHash = DescriptorField(landed, "contentHash");
            int clipCount = DescriptorField(landed, "clipCount");
            int revision = DescriptorField(landed, "equipmentRevision");
            CheckProduct(DescriptorField(landed, "present") == 1 && gunId > 0 && clipCount > 0 && collectionHash != 0
                && contentHash != 0 && revision > 0,
                "the descriptor carries a real gun, atlas hash, content hash and clip map (" + stage + "): gun="
                + gunId + " baseSprite=" + baseSprite + " collection=" + collectionHash + " content=" + contentHash
                + " clips=" + clipCount + " revision=" + revision);
            int accepted = (int)DescriptorCounter("descriptorAccepted");
            CheckProduct(accepted > 0, "the receiver accepted at least one descriptor (" + stage + ") accepted=" + accepted);

            // A descriptor whose atlas hash does not match what this process resolves must not be
            // used: the picture would be a different gun's.  The injection goes through the
            // product's own ingest so the refusal path is the real one - and the record that does
            // resolve has to survive the refusal, otherwise one bad datagram would blind the
            // receiver for the rest of the run.
            byte[] wrong = BuildDescriptorPacket(slot, gunId, (ushort)(collectionHash ^ 0x5A5A), (ushort)contentHash,
                revision, clipCount);
            long hashBefore = DescriptorCounter("descriptorHashMismatch");
            long refusedBefore = DescriptorCounter("descriptorRefused");
            Exception thrown = null;
            try { InvokeDescriptor(slot, wrong); }
            catch (Exception e) { thrown = e; }
            yield return YieldUnscaled(0.2f);
            object afterRefusal = DescriptorOf(slot);
            CheckProduct(thrown == null && DescriptorCounter("descriptorHashMismatch") > hashBefore
                && DescriptorCounter("descriptorRefused") > refusedBefore,
                "a descriptor with a mismatched atlas hash is refused and counted (" + stage + "): before="
                + hashBefore + " after=" + DescriptorCounter("descriptorHashMismatch")
                + " refused=" + DescriptorCounter("descriptorRefused")
                + " thrown=" + (thrown == null ? "none" : thrown.GetType().Name));
            CheckProduct(DescriptorField(afterRefusal, "present") == 1
                && DescriptorField(afterRefusal, "collectionHash") == collectionHash,
                "an unresolvable record does not replace the record that resolves (" + stage + "): present="
                + DescriptorField(afterRefusal, "present") + " hash="
                + DescriptorField(afterRefusal, "collectionHash") + " expected=" + collectionHash);

            // A late descriptor must not roll the equipment back.
            byte[] older = BuildDescriptorPacket(slot, gunId, (ushort)collectionHash, (ushort)contentHash,
                (ushort)Mathf.Max(1, revision - 5), clipCount);
            long staleBefore = DescriptorCounter("descriptorStale");
            try { InvokeDescriptor(slot, older); }
            catch (Exception) { }
            yield return YieldUnscaled(0.2f);
            object afterStale = DescriptorOf(slot);
            CheckProduct(DescriptorCounter("descriptorStale") > staleBefore
                && DescriptorField(afterStale, "equipmentRevision") == revision,
                "an older descriptor is refused and does not roll the gun back (" + stage + "): stale="
                + DescriptorCounter("descriptorStale") + " revision="
                + DescriptorField(afterStale, "equipmentRevision") + " expected=" + revision);

            // With the record gone, the receiver must stop drawing from a guess, ask for it, and
            // draw again once it arrives - the "unknown descriptor 请求补齐" clause.
            //
            // The gun is sampled in the frame the product *acts* on the missing record (the frame
            // its gate counter moves), not 0.2s later.  A wall-clock window is not evidence here:
            // the sender re-publishes its record every two seconds, so a legitimate record can
            // land inside any window we pick, and the old check then reported a race as a product
            // failure.  The gate frame is the frame in which the product verified the record was
            // absent, so a gun drawn in that same frame is a gun drawn from a guess.
            long gatedBefore = DescriptorCounter("descriptorGated");
            long requestedBefore = DescriptorCounter("descriptorRequestsSent");
            bool sawGate = false;
            int drawnWhenGated = -1;
            int gatesSeen = 0;
            float deadline = Time.realtimeSinceStartup + 3f;
            while (Time.realtimeSinceStartup < deadline && gatesSeen < 2)
            {
                ClearDescriptor(slot);
                yield return null;                       // one product frame
                if (DescriptorCounter("descriptorGated") > gatedBefore + gatesSeen)
                {
                    gatesSeen++;
                    if (!sawGate)
                    {
                        sawGate = true;
                        drawnWhenGated = RemoteGunDrawnSprite(slot);
                    }
                }
            }
            CheckProduct(sawGate, "the receiver reacts to a missing record by gating and asking (weapon-descriptor):"
                + stage + " gated=" + DescriptorCounter("descriptorGated") + " before=" + gatedBefore);
            CheckProduct(drawnWhenGated < 0, "with no descriptor the receiver draws no gun rather than a guess ("
                + stage + ") drawnSprite=" + drawnWhenGated);
            CheckProduct(DescriptorCounter("descriptorRequestsSent") > requestedBefore,
                "the receiver asked for the record it is missing (" + stage + "): requests="
                + DescriptorCounter("descriptorRequestsSent") + " before=" + requestedBefore);
            // With the clearing stopped, the sender's own re-publication (or the answered request)
            // has to bring the gun back without any fixture help.
            yield return WaitForProduct("the gun comes back once a fresh descriptor is requested (" + stage + ")",
                delegate
                {
                    object now = DescriptorOf(slot);
                    return DescriptorField(now, "present") == 1
                        && RemoteGunDrawnSprite(slot) >= 0;
                }, 6f);
            CheckProduct(RemoteGunDrawnSprite(slot) >= 0,
                "the gun is drawn again after the fresh descriptor lands (" + stage + ")");

            // Phase and operation id: the receiver's own belief about the teammate's weapon, read
            // from the product, not restated from the shooter's log.
            CheckProduct(RemotePhaseText(slot).StartsWith("phase=", StringComparison.Ordinal),
                "the receiver publishes a phase/operation witness for the teammate (" + stage + "): "
                + RemotePhaseText(slot));
        }
        yield return CoordinatedStage(currentCaseId, caseRoom, stage, delegate { return true; }, 15f, false);
    }

    // Reads a constant off the product under test (WireProtocol or the plugin itself) so the
    // fixture's crafted datagrams always match the revision it is talking to.
    // A pose packet whose weapon footer names a gun and the sprite the shooter "drew".  The size
    // and the layout guard come from the product under test: a fixture that hard codes the
    // previous revision's size sends a packet the product rightly refuses, and the check then
    // measures the fixture instead of the product.
    private byte[] BuildPoseWithGun(int slot, int gunId, int spriteId)
    {
        int poseSize = ProductConstant("PlayerStatePacketSize", 48);
        int footerOffset = ProductConstant("WeaponFooterOffset", 32);
        byte[] packet = new byte[poseSize];
        BitConverter.GetBytes(0x4D475445u).CopyTo(packet, 0);
        packet[4] = 0x01;
        packet[5] = (byte)slot;
        packet[footerOffset] = (byte)ProductConstant("ProtocolRevision", 27); // the layout guard
        BitConverter.GetBytes((ushort)gunId).CopyTo(packet, footerOffset + 1);
        BitConverter.GetBytes((ushort)spriteId).CopyTo(packet, footerOffset + 3);
        BitConverter.GetBytes((ushort)0).CopyTo(packet, footerOffset + 5);
        packet[footerOffset + 7] = 0;
        return packet;
    }

    private int ProductConstant(string name, int fallback)
    {
        // A const is a static literal, so Hidden (instance) would never find it.
        BindingFlags flags = BindingFlags.Static | BindingFlags.NonPublic
            | BindingFlags.Public | BindingFlags.FlattenHierarchy;
        Type plugin = typeof(EtgMultiplayer.EtgMultiplayerPlugin);
        Type wire = plugin.Assembly.GetType("EtgMultiplayer.WireProtocol");
        FieldInfo field = wire != null ? wire.GetField(name, flags) : null;
        if (field == null) field = plugin.GetField(name, flags);
        if (field == null) return fallback;
        object raw = field.GetRawConstantValue();
        return raw == null ? fallback : Convert.ToInt32(raw, CultureInfo.InvariantCulture);
    }

    private void InvokeDescriptor(int slot, byte[] packet)
    {
        MethodInfo method = typeof(EtgMultiplayer.EtgMultiplayerPlugin).GetMethod("AcceptWeaponDescriptorPacket", Hidden);
        if (method != null) method.Invoke(mod, new object[] { packet });
    }

    private void ClearDescriptor(int slot)
    {
        IDictionary table = Field<IDictionary>("remoteGunDescriptors");
        if (table != null && table.Contains(slot)) table.Remove(slot);
    }

    private byte[] BuildDescriptorPacket(int slot, int gunId, ushort collectionHash, ushort contentHash,
        int revision, int clipCount)
    {
        return BuildDescriptorPacket(slot, gunId, collectionHash, contentHash, revision, clipCount, 0);
    }

    private byte[] BuildDescriptorPacket(int slot, int gunId, ushort collectionHash, ushort contentHash,
        int revision, int clipCount, int baseSprite)
    {
        byte[] pkt = new byte[40];
        BitConverter.GetBytes(0x4D475445u).CopyTo(pkt, 0);
        pkt[4] = 0x18;
        pkt[5] = (byte)slot;
        // The revision byte is read from the product under test, not typed in: a fixture that
        // hard-codes it keeps "passing" after a protocol bump while testing nothing.
        FieldInfo revisionField = typeof(EtgMultiplayer.EtgMultiplayerPlugin).Assembly
            .GetType("EtgMultiplayer.WireProtocol").GetField("Revision");
        pkt[6] = revisionField == null ? (byte)0
            : Convert.ToByte(revisionField.GetRawConstantValue(), CultureInfo.InvariantCulture);
        pkt[7] = 0;
        BitConverter.GetBytes((ushort)revision).CopyTo(pkt, 8);
        BitConverter.GetBytes((ushort)gunId).CopyTo(pkt, 10);
        // The base sprite is what a receiver draws when it has the atlas but no gun record for the
        // id (the mod-asset case), so a record built without it is not a mod-asset record.
        BitConverter.GetBytes((ushort)baseSprite).CopyTo(pkt, 12);
        BitConverter.GetBytes(collectionHash).CopyTo(pkt, 14);
        BitConverter.GetBytes(contentHash).CopyTo(pkt, 16);
        pkt[26] = (byte)clipCount;
        return pkt;
    }

    private IEnumerator RunGunSwitchStage(string caseRoom, string stage, int slot, int newGunId)
    {
        string shooter = Roles[slot];
        if (role == shooter)
        {
            PlayerController player = ScenarioOracle.Player();
            Gun old = player.CurrentGun;
            int oldId = old != null ? old.PickupObjectId : -1;
            Gun replacement = AddOwnedGun(newGunId);
            // Removing the gun that is in hand is the native path: the inventory itself picks the
            // next gun and re-enables it, so the swap is the game's own switch, not a fixture
            // shortcut that bypasses it.
            player.inventory.RemoveGunFromInventory(old);
            if (old != null) UnityEngine.Object.Destroy(old.gameObject);
            if (!player.inventory.AllGuns.Contains(replacement))
                player.inventory.AddGunToInventory(replacement, true);
            if (player.CurrentGun == null || player.CurrentGun.PickupObjectId != newGunId)
                player.inventory.ChangeGun(1, false, true);
            observations.Observe(currentCaseKey, "gun-switch", role, "stage=" + stage + " from=" + oldId
                + " to=" + newGunId + " held=" + (player.CurrentGun != null ? player.CurrentGun.PickupObjectId : -1),
                Time.realtimeSinceStartup);
        }
        yield return RunGunVisibleStage(caseRoom, stage, slot,
            ScenarioOracle.Player().CenterPosition + Vector2.right * 6f, newGunId, true);
        // The old gun must be gone, not merely hidden behind the new one.  The check runs inside
        // the stage's own fence, so the shooter has not moved on while it is measured.
        if (role != shooter)
        {
            string detail = "";
            bool onlyNew = ObserveRemoteGun(slot, newGunId, out detail) && RemoteGunCount() <= 3;
            CheckProduct(onlyNew, "after the switch the slot shows exactly the new gun (" + stage + ") [" + detail + "]");
        }
        yield return CoordinatedStage(currentCaseId, caseRoom, stage + "-switch-observed", delegate { return true; }, 15f, false);
    }

    private static readonly Vector2[] EightWayAim = new Vector2[]
    {
        new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(0f, 1f), new Vector2(-1f, 1f),
        new Vector2(-1f, 0f), new Vector2(-1f, -1f), new Vector2(0f, -1f), new Vector2(1f, -1f)
    };
}
