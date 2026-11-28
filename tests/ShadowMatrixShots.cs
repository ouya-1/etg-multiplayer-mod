using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using HarmonyLib;
using UnityEngine;

public sealed partial class ShadowMatrixProbe
{
#if MATRIX_SHOT_VISUAL
    // Wire samples are taken before receiver-side normalization. Never infer wire kind from frame.kind.
    [Serializable] private sealed class ShotSample
    {
        public uint seq, id;
        public int owner, kind, template, rgba, sprite, renderedFrame, renderObject;
        public bool shown, onCamera, pure, art;
        public float wireX, wireY, x, y;
        public long utc;
        public string collection;
    }
    [Serializable] private sealed class ShotSource
    {
        public int instanceId;
        public uint id;
        public bool nativeEnd;
        public int sampleCount;
    }
    [Serializable] private sealed class ShotVerdict
    {
        public string stage;
        public int owner, sourceInstance, expectedTemplate, nativeShadowFire;
        public uint id, endSeq;
        public int[] matchedPhases;
        public bool sourceSamplesComplete;
        public bool shooter, nativeEnd, retired, badShell, pass;
    }
    private static readonly Color32[] shotColors = { new Color32(244, 81, 160, 255), new Color32(70, 193, 202, 255), new Color32(248, 178, 58, 255) };
    private Projectile probeShot;
    private tk2dSpriteCollectionData uniqueArt;
    private bool shotWindow, shotSender, shotExternal, shotVisualPassed = true;
    private int shotSeat, expectedTemplate;
    private byte[] builtShots;
    private ShotSource shotSource;
    private readonly List<ShotSample> samples = new List<ShotSample>();
    private readonly Dictionary<uint, ShotSample> receivedWire = new Dictionary<uint, ShotSample>();
    private readonly Dictionary<uint, GameObject> endRoots = new Dictionary<uint, GameObject>();
    private readonly Dictionary<uint, uint> acceptedEnds = new Dictionary<uint, uint>();
    private static int Rgba(Color32 c) { return (c.r << 24) | (c.g << 16) | (c.b << 8) | c.a; }

    private void InstallShotObservation(Type product)
    {
        Type probe = typeof(ShadowMatrixProbe);
        harmony.Patch(AccessTools.Method(product, "BuildPlayerShotPacket"), postfix: new HarmonyMethod(probe, "ShotBuilt"));
        harmony.Patch(AccessTools.Method(product, "PlayerShotModelNoteBatchSent"), prefix: new HarmonyMethod(probe, "ShotSent"));
        harmony.Patch(AccessTools.Method(product, "HandlePlayerShots"), prefix: new HarmonyMethod(probe, "ShotArrived"));
        harmony.Patch(AccessTools.Method(product, "HandlePlayerShotEnds"), prefix: new HarmonyMethod(probe, "ShotEnding"), postfix: new HarmonyMethod(probe, "ShotEnded"));
    }
    private static ShotSample WireSample(byte[] p, int index)
    {
        int o = 24 + 52 * index;
        return new ShotSample { owner = p[5], seq = BitConverter.ToUInt32(p, 8), id = BitConverter.ToUInt32(p, o),
            template = BitConverter.ToUInt16(p, o + 4), kind = p[o + 8], shown = (p[o + 9] & 1) != 0,
            sprite = BitConverter.ToUInt16(p, o + 10), wireX = BitConverter.ToSingle(p, o + 12), wireY = BitConverter.ToSingle(p, o + 16),
            rgba = Rgba(new Color32(p[o + 48], p[o + 49], p[o + 50], p[o + 51])) };
    }
    private static void ShotBuilt(byte[] __result) { if (instance.shotWindow && instance.shotSender) instance.builtShots = __result; }
    // This callback is only reached after actual transport Sent, not just allocation of an id or a packet.
    private static void ShotSent(IList __0)
    {
        ShadowMatrixProbe v = instance;
        if (!v.shotWindow || !v.shotSender || v.probeShot == null || v.builtShots == null || v.builtShots[4] != 0x77) return;
        for (int i = 0; i < __0.Count; i++)
        {
            object shot = Read(__0[i], "local");
            if (shot == null || !ReferenceEquals(Read(Read(shot, "frame"), "projectile"), v.probeShot) || v.probeShot.Owner != v.player) continue;
            ShotSample s = WireSample(v.builtShots, i);
            if (s.id != Convert.ToUInt32(Read(__0[i], "id")) || s.owner != v.shotSeat) continue;
            v.shotSource.id = s.id;
            if (v.RecordSprite(s, v.probeShot.sprite)) v.samples.Add(s);
        }
    }
    private static void ShotArrived(byte[] __0)
    {
        ShadowMatrixProbe v = instance;
        if (!v.shotWindow || v.shotSender || __0 == null || __0.Length < 24 || __0[4] != 0x77 || __0[5] != v.shotSeat || __0.Length != 24 + 52 * __0[6]) return;
        for (int i = 0; i < __0[6]; i++) { ShotSample s = WireSample(__0, i); v.receivedWire[s.id] = s; }
    }
    private static void ShotEnding(byte[] __0)
    {
        ShadowMatrixProbe v = instance;
        if (!v.shotWindow || v.shotSender || __0 == null || __0.Length < 24 || __0[4] != 0x78 || __0[5] != v.shotSeat || __0.Length != 24 + 4 * __0[6]) return;
        IDictionary table = (IDictionary)Read(v.mod, "teammateShots");
        for (int i = 0; i < __0[6]; i++) {
            uint id = BitConverter.ToUInt32(__0, 24 + i * 4);
            object shot = table[((ulong)(uint)v.shotSeat << 32) | id];
            tk2dSprite sprite = shot == null ? null : Read(shot, "visual") as tk2dSprite;
            if (sprite != null) v.endRoots[id] = sprite.gameObject;
        }
    }
    private static void ShotEnded(byte[] __0, bool __result)
    {
        ShadowMatrixProbe v = instance;
        if (!__result || !v.shotWindow || v.shotSender || __0[4] != 0x78 || __0[5] != v.shotSeat) return;
        for (int i = 0; i < __0[6]; i++) {
            uint id = BitConverter.ToUInt32(__0, 24 + i * 4);
            if (!v.acceptedEnds.ContainsKey(id)) v.acceptedEnds.Add(id, BitConverter.ToUInt32(__0, 8));
        }
    }
    // Only fully matching observations go into the join; log mismatching native and wire values as well.
    private bool RecordSprite(ShotSample s, tk2dBaseSprite sprite)
    {
        if (sprite == null || sprite.Collection == null || sprite.renderer == null) return false;
        Vector3 pos = sprite.transform.position;
        s.x = pos.x; s.y = pos.y; s.utc = DateTime.UtcNow.Ticks; s.collection = sprite.Collection.name;
        s.renderedFrame = sprite.spriteId; s.renderObject = sprite.gameObject.GetInstanceID();
        s.onCamera = sprite.gameObject.activeInHierarchy && sprite.renderer.enabled && sprite.renderer.isVisible;
        bool visible = sprite.gameObject.activeInHierarchy && sprite.renderer.enabled;
        int color = Rgba(sprite.color);
        bool match = visible == s.shown && color == s.rgba && (!visible || s.onCamera)
            && Vector2.Distance(new Vector2(s.wireX, s.wireY), new Vector2(s.x, s.y)) <= 0.35f;
        Note(shotSender ? "sent-native" : "received-render", JsonUtility.ToJson(s) + " actualShown=" + visible + " actualRGBA=" + color + " match=" + match);
        return match;
    }
    private void SampleShotRender()
    {
        IDictionary table = (IDictionary)Read(mod, "teammateShots");
        foreach (ShotSample s in receivedWire.Values) {
            if (s.utc != 0) continue;
            object shot = table[((ulong)(uint)shotSeat << 32) | s.id];
            if (shot == null || Convert.ToUInt32(Read(Read(shot, "frame"), "sequence")) != s.seq) continue;
            tk2dSprite sprite = Read(shot, "visual") as tk2dSprite;
            if (sprite == null || sprite.Collection == null) continue;
            s.pure = true;
            foreach (Component c in sprite.GetComponentsInChildren<Component>(true)) {
                Collider collider = c as Collider;
                if (!(c is Transform || c is tk2dBaseSprite || c is MeshFilter || c is MeshRenderer || (collider != null && !collider.enabled))) s.pure = false;
            }
            tk2dSpriteCollectionData akArt = (PickupObjectDatabase.GetById(externalIds[1]) as Gun).DefaultModule.projectiles[0].GetComponentInChildren<tk2dBaseSprite>(true).Collection;
            s.art = shotExternal ? sprite.Collection == akArt && sprite.spriteId == s.sprite && correctlyResolved.Contains(s.id)
                : sprite.Collection != akArt && sprite.spriteId >= 0 && sprite.spriteId < sprite.Collection.spriteDefinitions.Length;
            if (RecordSprite(s, sprite)) samples.Add(s);
            else s.utc = 0; // the render loop can still apply this accepted sequence next frame
        }
    }
    private void TakeProbeShot(Projectile p)
    {
        if (shotSource.instanceId != 0 || p == null || p.Owner != player) return;
        probeShot = p;
        ShotSource source = shotSource;
        source.instanceId = p.GetInstanceID();
        p.OnDestruction += delegate(Projectile ended) { if (ReferenceEquals(ended, p)) source.nativeEnd = true; };
        p.baseData = new ProjectileData(p.baseData); p.baseData.speed = 0.65f; p.UpdateSpeed();
        p.sprite.color = shotColors[0];
    }
    private void SpawnNonGun()
    {
        // Borrow native motion/collision only. Neither the instance name nor this per-process collection
        // belongs to a registered gun. The shooter is real; never call product capture/receive directly.
        Gun stock = (Gun)PickupObjectDatabase.GetById(15);
        Projectile p = UnityEngine.Object.Instantiate(stock.DefaultModule.projectiles[0].gameObject,
            player.CenterPosition + Vector2.right * 0.9f, Quaternion.identity).GetComponent<Projectile>();
        p.gameObject.SetActive(true);
        p.name = "MatrixItemShot-" + role;
        if (p.spriteAnimator != null) p.spriteAnimator.enabled = false;
        p.sprite.SetSprite(uniqueArt, 0);
        p.Owner = player; p.Shooter = player.specRigidbody; p.PossibleSourceGun = null; // Owner setter fills this from CurrentGun.
        TakeProbeShot(p); p.SendInDirection(Vector2.right, true);
        Require(p.sprite.Collection == uniqueArt && p.PossibleSourceGun == null, "Non-gun source was not prepared.");
        player.CustomPostProcessProjectile(p, 1f);
    }
    private IEnumerator RunShotVisuals()
    {
        Texture2D tex = new Texture2D(8, 8);
        Require(externalIds[0] >= 0 && externalIds[1] >= 0 && externalIds[0] != externalIds[1], "Synthetic external guns missing.");
        string other = role == "A" ? "B" : "A";
        string[] slots = File.ReadAllLines(Path.Combine(root, other + "-synthetic-layout.tsv"));
        for (int k = 0; k < 2; k++) {
            string[] row = slots[k].Split('\t');
            Require(row[0] == externalKeys[k] && Int32.Parse(row[1]) == externalIds[request.swapExternal ? 1 - k : k], "Unexpected synthetic slot: " + slots[k]);
        }
        for (int y = 0; y < 8; y++) for (int x = 0; x < 8; x++) tex.SetPixel(x,y, (x == 3 || x == 4 || y == 3 || y == 4) ? Color.white : Color.clear);
        tex.Apply(); tex.filterMode = FilterMode.Point;
        uniqueArt = tk2dSpriteCollectionData.CreateFromTexture(tex, tk2dSpriteCollectionSize.PixelsPerMeter(16f),
            new string[] { "item-cross" }, new Rect[] { new Rect(0,0,8,8) }, new Vector2[] { new Vector2(4,4) });
        uniqueArt.name = "MatrixItemArt-" + role;
        // The native PixelCollider reads CurrentSprite.colliderVertices on Start and on motion.
        // tk2d box encoding is centre + half extents: this private 8px/16ppu cross has a 0.5-unit box.
        tk2dSpriteDefinition def = uniqueArt.spriteDefinitions[0];
        def.colliderType = tk2dSpriteDefinition.ColliderType.Box;
        def.colliderVertices = new Vector3[] { Vector3.zero, new Vector3(.25f, .25f, .05f) };
        foreach (string sender in new string[] { "A", "B" }) {
            foreach (bool external in new bool[] { false, true }) yield return ObserveShotStage(sender, external);
            yield return ObserveBeamStage(sender);
        }
    }
    private IEnumerator ObserveShotStage(string sender, bool external)
    {
        phase = (external ? "hint-" : "item-") + sender;
        shotSender = role == sender; shotSeat = sender == "A" ? 0 : 1; shotExternal = external;
        expectedTemplate = external ? Convert.ToInt32(Invoke(mod, "ToWireGunId", externalIds[1])) : 65535;
        samples.Clear(); receivedWire.Clear(); acceptedEnds.Clear(); endRoots.Clear(); correctlyResolved.Clear();
        shotSource = new ShotSource(); probeShot = null; builtShots = null;
        if (shotSender) { EquipFreshTestGun(external ? externalIds[1] : 15); SetAim(7f, 0f); }
        yield return Barrier(phase + "-equip"); yield return Hold(.7f);
        expectedRelayPrefab = external && !shotSender ? (Gun)PickupObjectDatabase.GetById(externalIds[1]) : null;
        shadowFireCalls = 0; watchFire = !shotSender; shotWindow = true;
        yield return Barrier(phase + "-ready");
        if (shotSender && external) { player.CurrentGun.PostProcessProjectile += TakeProbeShot; SetTrigger(true); }
        else if (shotSender) SpawnNonGun();
        float start = Time.realtimeSinceStartup, birth = -1f;
        bool snapped = false, released = false;
        while (Time.realtimeSinceStartup - start < 6f) {
            if (shotSender && probeShot != null && probeShot.gameObject.activeInHierarchy) {
                if (birth < 0f) { birth = Time.realtimeSinceStartup; if (external) ReleaseFire(); }
                float age = Time.realtimeSinceStartup - birth;
                int step = age < .65f ? 0 : age < 1.30f ? 1 : 2;
                probeShot.sprite.color = shotColors[step]; probeShot.sprite.renderer.enabled = step != 1;
                if (!released && age > 2.15f) { probeShot.baseData.speed = 18f; probeShot.UpdateSpeed(); released = true; } // normal wall contact
            }
            if (!shotSender) SampleShotRender();
            if (!snapped && (samples.Exists(s => s.shown && s.onCamera) || Time.realtimeSinceStartup - start > .55f)) {
                CaptureShot("shot-" + phase + "-" + role + ".png"); snapped = true;
            }
            yield return null;
        }
        shotWindow = false; watchFire = false; expectedRelayPrefab = null;
        if (shotSender && external) { ReleaseFire(); player.CurrentGun.PostProcessProjectile -= TakeProbeShot; }
        string path = Path.Combine(root, phase + "-source.json"), rows = Path.Combine(root, phase + "-source.jsonl");
        if (shotSender) {
            // This Unity serializes a single ShotSample but silently omitted ShotSource.samples.
            // Keep the real rows flat; never reconstruct a sample from a default or from the receiving end.
            File.WriteAllLines(rows, samples.ConvertAll(s => JsonUtility.ToJson(s)).ToArray());
            shotSource.sampleCount = samples.Count;
            File.WriteAllText(path, JsonUtility.ToJson(shotSource));
        }
        yield return Barrier(phase + "-logged");
        ShotSource src = File.Exists(path) ? JsonUtility.FromJson<ShotSource>(ReadShared(path)) : null;
        if (src == null) {
            weaponReports.Add("{\"stage\":\"" + phase + "\",\"pass\":false,\"reason\":\"missing source header\"}");
            shotVisualPassed = false;
            yield return Barrier(phase + "-done"); yield break;
        }
        List<ShotSample> sent = new List<ShotSample>();
        if (File.Exists(rows)) foreach (string line in File.ReadAllLines(rows)) {
            ShotSample tx = JsonUtility.FromJson<ShotSample>(line);
            if (tx != null && tx.seq != 0 && tx.id == src.id && tx.owner == shotSeat && tx.utc > 0) sent.Add(tx);
        }
        bool sourceComplete = sent.Count > 0 && sent.Count == src.sampleCount;
        ShotVerdict result = new ShotVerdict { stage = phase, shooter = shotSender, owner = shotSeat, sourceInstance = src.instanceId,
            id = src.id, expectedTemplate = expectedTemplate, nativeEnd = src.nativeEnd, sourceSamplesComplete = sourceComplete,
            pass = src.instanceId != 0 && src.id != 0 && src.nativeEnd && sourceComplete && sent.TrueForAll(s => s.kind == 3 && s.template == expectedTemplate) };
        if (!shotSender) {
            GameObject retiring;
            result.retired = acceptedEnds.TryGetValue(src.id, out result.endSeq) && endRoots.TryGetValue(src.id, out retiring) && retiring == null
                && !((IDictionary)Read(mod, "teammateShots")).Contains(((ulong)(uint)shotSeat << 32) | src.id);
            result.matchedPhases = new int[3]; result.nativeShadowFire = shadowFireCalls;
            ShotSample first = null;
            foreach (ShotSample rx in samples) {
                if (rx.id != src.id) continue;
                if (first == null) first = rx;
                if (!rx.pure || !rx.art || rx.kind != 3 || rx.template != expectedTemplate || rx.renderObject != first.renderObject
                    || !external && (rx.collection != first.collection || rx.renderedFrame != first.renderedFrame)) result.badShell = true;
                foreach (ShotSample tx in sent) {
                    if (tx.id != rx.id || tx.owner != rx.owner || tx.seq != rx.seq || tx.kind != rx.kind || tx.template != rx.template || tx.shown != rx.shown
                        || tx.rgba != rx.rgba || tx.wireX != rx.wireX || tx.wireY != rx.wireY || tx.sprite != rx.sprite) continue;
                    int color = Array.FindIndex(shotColors, c => Rgba(c) == tx.rgba);
                    if (color < 0 || tx.shown != (color != 1)) continue;
                    result.matchedPhases[color]++;
                    Note("STRICT", "owner=" + tx.owner + " id=" + tx.id + " seqA=seqB=" + tx.seq + " deltaMs=" + ((double)(rx.utc-tx.utc)/TimeSpan.TicksPerMillisecond) + " txXY=" + tx.x + "," + tx.y + " renderXY=" + rx.x + "," + rx.y);
                    break;
                }
            }
            result.pass &= !result.badShell && Array.TrueForAll(result.matchedPhases, n => n > 0) && result.retired && result.nativeShadowFire == 0;
        }
        string json = JsonUtility.ToJson(result);
        weaponReports.Add(json); Note("shot-verdict", json);
        shotVisualPassed &= result.pass;
        yield return Barrier(phase + "-done");
    }
    private IEnumerator ObserveBeamStage(string sender)
    {
        phase = "beam-" + sender;
        bool shooting = role == sender, seen = false;
        if (shooting) { EquipFreshTestGun(331); SetAim(7f, 0f); }
        yield return Barrier(phase + "-equip"); yield return Hold(.8f);
        // Only the active direction contributes evidence. Missing counter readings are not a zero delta.
        long tx = SafeReadLong(shooting ? "playerShotFramesSent" : "playerShotSnapshotsReceived"),
             meshTx = SafeReadLong(shooting ? "meshChunksSent" : "playerMeshFramesReceived");
        yield return Barrier(phase + "-fire"); if (shooting) SetTrigger(true);
        float until = Time.realtimeSinceStartup + 1.8f; bool captured = false;
        while (Time.realtimeSinceStartup < until) {
            foreach (Projectile p in StaticReferenceManager.AllProjectiles) {
                if (p == null) continue;
                BeamController b = p.GetComponent<BeamController>();
                if (b == null || b.Gun == null || b.Gun.PickupObjectId != 331 || !(shooting ? b.Owner == player : isShadow(b.Owner))) continue;
                BasicBeamController basic = b as BasicBeamController;
                tk2dTiledSprite body = basic == null ? null : Read(basic, "m_beamSprite") as tk2dTiledSprite;
                if (body != null && body.gameObject.activeInHierarchy && body.renderer != null && body.renderer.enabled && body.renderer.isVisible) seen = true;
            }
            if (!captured && (seen || until - Time.realtimeSinceStartup < .6f)) { CaptureShot("shot-" + phase + "-" + role + ".png"); captured = true; }
            yield return null;
        }
        if (shooting) ReleaseFire(); yield return Barrier(phase + "-released"); yield return Hold(.4f);
        long shotsAfter = SafeReadLong(shooting ? "playerShotFramesSent" : "playerShotSnapshotsReceived"),
             meshAfter = SafeReadLong(shooting ? "meshChunksSent" : "playerMeshFramesReceived");
        long? shots = tx >= 0 && shotsAfter >= 0 ? (long?)(shotsAfter - tx) : null;
        long? meshes = meshTx >= 0 && meshAfter >= 0 ? (long?)(meshAfter - meshTx) : null;
        bool pass = seen && shots == 0 && meshes == 0;
        weaponReports.Add("{\"stage\":\"" + phase + "\",\"pass\":" + (pass ? "true" : "false") + ",\"visibleNativeBeam\":" + (seen ? "true" : "false")
            + ",\"shotDelta\":" + (shots.HasValue ? shots.ToString() : "null") + ",\"meshDelta\":" + (meshes.HasValue ? meshes.ToString() : "null") + "}");
        shotVisualPassed &= pass;
        yield return Barrier(phase + "-done");
    }
#endif
#if MATRIX_STOCK_COMBAT
    // Same stock-only scene/window as CharacterMode Combat (#1953). No visual trace hooks here.
    private IEnumerator RunStockCombat()
    {
        int slot = role == "A" ? 1 : 0;
        Require(player.characterIdentity == PlayableCharacters.Pilot, "Combat control requires two stock Pilots.");
        EquipFreshTestGun(15); SetAim(7f, 0f);
        Gun remote = null;
        yield return Wait("stock remote Pilot holding AK", delegate {
            object rig = ((IDictionary)Read(mod, "shadowPeers"))[slot];
            if (rig == null) return false;
            PlayerController pc = (PlayerController)Read(rig, "pc"); remote = (Gun)Read(rig, "activeGun");
            return pc != null && !pc.enabled && pc.characterIdentity == PlayableCharacters.Pilot && remote != null
                && remote.PickupObjectId == 15 && remote == pc.CurrentGun && remote.CurrentOwner == pc;
        }, 12f);
        foreach (string sender in new string[] { "A", "B" }) {
            phase = "stock-ak-" + sender;
            bool shooting = role == sender;
            Gun observed = shooting ? player.CurrentGun : remote;
            GameActor owner = observed.CurrentOwner;
            Require(shooting ? owner == player : owner != player && owner is PlayerController, "Wrong AK owner for " + phase);
            int shots = 0;
            Action<Projectile> count = delegate(Projectile p) { if (p != null && p.Owner == owner) shots++; };
            observed.PostProcessProjectile += count;
            long tx = SafeReadLong("playerShotFramesSent"), rx = SafeReadLong("playerShotSnapshotsReceived");
            yield return Barrier(phase + "-start"); shots = 0;
            BeginFrameWindow(phase, 4f); if (shooting) SetTrigger(true);
            while (activeWindow != null) yield return null;
            observed.PostProcessProjectile -= count;
            CaptureShot("shot-" + phase + "-" + role + ".png");
            if (shooting) ReleaseFire();
            yield return Barrier(phase + "-done"); yield return Hold(.5f);
            long relay = shooting ? SafeReadLong("playerShotFramesSent") - tx : SafeReadLong("playerShotSnapshotsReceived") - rx;
            weaponReports.Add("{\"window\":\"" + phase + "\",\"localShooter\":" + (shooting ? "true" : "false") + ",\"gun\":15,\"nativeShots\":" + shots + ",\"relayDelta\":" + relay + "}");
            Require(tx >= 0 && rx >= 0 && observed.PickupObjectId == 15 && shots > 0 && relay == 0, "Missing or double-drawn stock AK: " + phase);
        }
    }
#endif
}
