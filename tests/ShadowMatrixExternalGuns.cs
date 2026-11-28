// Controlled AK-47 clones, not third-party mod code. Unity copies this tag with the actual prefab;
// it identifies the instance independently of the pose ID, wire template or slot reported by the mod.
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using HarmonyLib;
using UnityEngine;

public sealed class ShadowMatrixGunTag : MonoBehaviour { public string stableKey; }

public sealed partial class ShadowMatrixProbe
{
    private static readonly string[] externalKeys = { "matrix:safe", "matrix:relay" };
    private static readonly int[] externalIds = { -1, -1 };
    private static readonly int[] shadowInitializations = new int[2];
    private static Func<GameActor, bool> isShadow;
    private static bool watchFire;
    private static int shadowFireCalls;
    private static Gun lastDriven;
    private static Gun expectedRelayPrefab;
    private static uint renderingShot;
    private static readonly HashSet<uint> correctlyResolved = new HashSet<uint>();

    // These clones share AK artwork. A visible sprite alone cannot distinguish which gun prefab
    // the receiver actually resolved while creating it; observe the real product call, not a re-lookup.
    private static void ObserveRenderStart(object __1)
    {
        if (expectedRelayPrefab != null && (tk2dSprite)Read(__1, "visual") == null)
            renderingShot = Convert.ToUInt32(Read(Read(__1, "frame"), "id"));
    }

    private static void ObserveRelayPrefab(Gun __result)
    {
        if (renderingShot == 0) return;
        if (__result == expectedRelayPrefab) correctlyResolved.Add(renderingShot);
        renderingShot = 0; // first resolver call creates this sprite, not the later trail/effect lookups
    }

    private static void ObserveRenderEnd() { renderingShot = 0; }

    private static void ObserveMatrixGunOwner(Gun __instance, GameActor __0)
    {
        int k = Array.IndexOf(externalIds, __instance.PickupObjectId);
        if (k >= 0 && isShadow(__0)) shadowInitializations[k]++;
    }

    // Count Attack/ContinueAttack on ANY native shadow gun, even a wrongly driven stock or safe gun.
    private static void ObserveMatrixFire(Gun __instance)
    {
        if (!watchFire || !isShadow(__instance.CurrentOwner)) return;
        shadowFireCalls++;
        lastDriven = __instance;
    }

    // Prefix observes content loading; it neither replaces the fingerprint nor alters an admission result.
    private static void RegisterMatrixGuns()
    {
        if (externalIds[0] >= 0 && externalIds[1] >= 0) return;
        PickupObjectDatabase db = PickupObjectDatabase.Instance;
        if (db == null || db.Objects == null || db.Objects.Count <= 15) return;
        Gun original = db.Objects[15] as Gun;
        if (original == null) return;
        GameObject holder = new GameObject("ShadowMatrixExternalPrefabs");
        holder.SetActive(false);
        UnityEngine.Object.DontDestroyOnLoad(holder);
        Type api = AccessTools.TypeByName("EtgMultiplayer.CompatApi");
        for (int i = 0; i < 2; i++)
        {
            int k = instance.request.swapExternal && instance.role == "B" ? 1 - i : i;
            string key = externalKeys[k];
            Gun gun = UnityEngine.Object.Instantiate(original.gameObject, holder.transform, false).GetComponent<Gun>();
            gun.gameObject.name = key;
            gun.gameObject.AddComponent<ShadowMatrixGunTag>().stableKey = key;
            EncounterTrackable track = gun.GetComponent<EncounterTrackable>();
            if (track != null) track.EncounterGuid = key;
            int id = db.Objects.Count;
            gun.PickupObjectId = id;
            db.Objects.Add(gun);
            Require((bool)AccessTools.Method(api, "RegisterPickup").Invoke(null, new object[] { key, id }), "Registration refused: " + key);
            if (k == 0) Require((bool)AccessTools.Method(api, "RegisterShadowSafeGun").Invoke(null, new object[] { key, id }), "Safe declaration refused.");
            externalIds[k] = id;
        }
        // Available even if an old DLL refuses the peer before either enters the floor.
        File.WriteAllLines(Path.Combine(instance.root, instance.role + "-synthetic-layout.tsv"), new string[] {
            externalKeys[0] + "\t" + externalIds[0], externalKeys[1] + "\t" + externalIds[1] });
    }

    [Serializable]
    private sealed class ExternalObservation
    {
        public string sender, key;
        public int senderSlot, receiverSlot, wireTemplate, observedPose = -1, heldSlot = -1;
        public int safeInitializations, relayInitializations, nativeFireCalls;
        public bool heldCorrect, nativeEmpty, nativeVisible;
        public long tx, rx;
        public uint matchingVisibleShotId;
    }

    private IEnumerator RunExternalGuns()
    {
        Require(externalIds[0] >= 0 && externalIds[1] >= 0 && externalIds[0] != externalIds[1], "Missing synthetic catalog entries.");
        string other = role == "A" ? "B" : "A";
        string[] peerLayout = File.ReadAllLines(Path.Combine(root, other + "-synthetic-layout.tsv"));
        int[] peerIds = new int[2];
        for (int k = 0; k < 2; k++)
        {
            string[] row = peerLayout[k].Split('\t');
            Require(row[0] == externalKeys[k] && Int32.TryParse(row[1], out peerIds[k]) &&
                peerIds[k] == externalIds[request.swapExternal ? 1 - k : k], "Unexpected peer slot for " + externalKeys[k]);
            object[] lookup = { externalIds[k], null };
            Require((bool)InvokeStatic("EtgMultiplayer.CompatApi", "TryGetPickupKey", lookup) && (string)lookup[1] == externalKeys[k],
                "Installed catalog disagrees with registered key at " + externalIds[k]);
        }
        foreach (string sender in new string[] { "A", "B" })
        for (int k = 0; k < 2; k++)
        {
            bool shooting = role == sender;
            int gunId = externalIds[k], senderSeat = sender == "A" ? 0 : 1;
            string label = (k == 0 ? "safe-" : "relay-") + sender;
            phase = "synthetic-" + label;
            ExternalObservation seen = new ExternalObservation { sender = sender, key = externalKeys[k],
                senderSlot = shooting ? gunId : peerIds[k], receiverSlot = shooting ? peerIds[k] : gunId,
                wireTemplate = Convert.ToInt32(Invoke(mod, "ToWireGunId", gunId)) };
            int safeBefore = shadowInitializations[0], relayBefore = shadowInitializations[1];
            yield return Barrier(label + "-counter-ready");
            if (shooting)
            {
                EquipFreshTestGun(gunId);
                Require(player.CurrentGun.PickupObjectId == gunId && player.CurrentGun.GetComponent<ShadowMatrixGunTag>().stableKey == seen.key,
                    "Shooter is not holding the tagged gun: " + label);
                SetAim(7f, 0f);
            }
            yield return Barrier(label + "-equip");
            yield return Hold(0.7f);
            long txBefore = SafeReadLong("playerShotFramesSent"), rxBefore = SafeReadLong("playerShotSnapshotsReceived");
            Require(txBefore >= 0 && rxBefore >= 0, "Missing relay counters.");
            HashSet<uint> sentIds = new HashSet<uint>(), visibleIds = new HashSet<uint>();
            bool captured = false, unexpectedHeld = false;
            lastDriven = null;
            shadowFireCalls = 0;
            watchFire = !shooting;
            correctlyResolved.Clear();
            expectedRelayPrefab = !shooting && k == 1 ? PickupObjectDatabase.GetById(gunId) as Gun : null;
            yield return Barrier(label + "-fire");
            BeginFrameWindow(label, 2f);
            float end = Time.realtimeSinceStartup + 2f;
            if (shooting) SetTrigger(true);
            while (Time.realtimeSinceStartup < end)
            {
                if (shooting)
                {
                    Gun held = player.CurrentGun;
                    foreach (Projectile p in StaticReferenceManager.AllProjectiles)
                        if (p != null && p.Owner == player && p.PossibleSourceGun == held && held.PickupObjectId == gunId &&
                            p.sprite != null && p.sprite.renderer != null && p.sprite.renderer.enabled && p.sprite.renderer.isVisible) seen.nativeVisible = true;
                    foreach (DictionaryEntry e in (IDictionary)Read(mod, "localPlayerShots"))
                    {
                        Projectile p = e.Key as Projectile;
                        if (p == null || p.Owner != player || p.PossibleSourceGun != held || held.PickupObjectId != gunId) continue;
                        object frame = Read(e.Value, "frame");
                        if (Convert.ToInt32(Read(frame, "template")) == seen.wireTemplate) sentIds.Add(Convert.ToUInt32(Read(frame, "id")));
                    }
                }
                else
                {
                    object rig = ((IDictionary)Read(mod, "shadowPeers"))[senderSeat];
                    if (rig != null)
                    {
                        PlayerController actor = (PlayerController)Read(rig, "pc");
                        Gun held = (Gun)Read(rig, "activeGun");
                        seen.observedPose = Convert.ToInt32(Read(rig, "activeGunId"));
                        if (seen.observedPose == gunId && held == null && actor.CurrentGun == null) seen.nativeEmpty = true;
                        if (held != null || actor.CurrentGun != null)
                        {
                            if (k == 1) unexpectedHeld = true;
                            if (held != null) seen.heldSlot = held.PickupObjectId;
                            ShadowMatrixGunTag tag = held == null ? null : held.GetComponent<ShadowMatrixGunTag>();
                            if (seen.observedPose == gunId && held != null && held == actor.CurrentGun && held.CurrentOwner == actor &&
                                seen.heldSlot == gunId && tag != null && tag.stableKey == seen.key)
                            {
                                seen.heldCorrect = true;
                                foreach (Projectile p in (IEnumerable)ReadStatic(productType, "shadowProjectiles"))
                                    if (lastDriven == held && p != null && p.Owner == actor && p.PossibleSourceGun == held &&
                                        p.sprite != null && p.sprite.renderer != null && p.sprite.renderer.enabled && p.sprite.renderer.isVisible)
                                        seen.nativeVisible = true;
                            }
                        }
                    }
                    foreach (object shot in ((IDictionary)Read(mod, "teammateShots")).Values)
                    {
                        object f = Read(shot, "frame");
                        if (Convert.ToInt32(Read(f, "owner")) != senderSeat || Convert.ToInt32(Read(f, "template")) != seen.wireTemplate) continue;
                        tk2dSprite s = Read(shot, "visual") as tk2dSprite;
                        if (s != null && s.renderer != null && s.renderer.enabled && s.renderer.isVisible)
                            visibleIds.Add(Convert.ToUInt32(Read(f, "id")));
                    }
                }
                if (!captured && (seen.nativeVisible || visibleIds.Count > 0)) { CaptureShot("shot-" + label + "-" + role + ".png"); captured = true; }
                yield return null;
            }
            if (shooting) ReleaseFire();
            string txPath = Path.Combine(root, label + "-sent-ids.txt");
            if (shooting) File.WriteAllText(txPath, String.Join(",", new List<uint>(sentIds).ConvertAll(x => x.ToString()).ToArray()));
            yield return Barrier(label + "-observed");
            watchFire = false;
            expectedRelayPrefab = null;
            seen.tx = SafeReadLong("playerShotFramesSent") - txBefore;
            seen.rx = SafeReadLong("playerShotSnapshotsReceived") - rxBefore;
            seen.safeInitializations = shadowInitializations[0] - safeBefore;
            seen.relayInitializations = shadowInitializations[1] - relayBefore;
            seen.nativeFireCalls = shadowFireCalls;
            foreach (string val in ReadShared(txPath).Split(','))
            {
                uint id;
                if (UInt32.TryParse(val, out id) && visibleIds.Contains(id) && correctlyResolved.Contains(id)) { seen.matchingVisibleShotId = id; break; }
            }
            string evidence = JsonUtility.ToJson(seen);
            weaponReports.Add(evidence);
            Note("synthetic-evidence", evidence);
            if (shooting) Require(seen.nativeVisible && (k == 0 ? seen.tx == 0 : seen.tx > 0), "Shooter evidence failed: " + label);
            else Require(k == 0 ? seen.safeInitializations > 0 && seen.relayInitializations == 0 && seen.heldCorrect && seen.nativeFireCalls > 0 && seen.nativeVisible && seen.rx == 0
                : seen.safeInitializations == 0 && seen.relayInitializations == 0 && seen.nativeEmpty && !unexpectedHeld && seen.nativeFireCalls == 0 && seen.rx > 0 && seen.matchingVisibleShotId != 0,
                "Observer evidence failed: " + label);
            yield return Hold(1f);
        }
        yield return Barrier("synthetic-done");
    }
}
