// Compiled only in the ExternalGuns scenario. These are two controlled AK-47 clones,
// not third-party mod code. Registration and gameplay use the public/product paths.
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using HarmonyLib;
using UnityEngine;

public sealed partial class ShadowMatrixProbe
{
    private static readonly int[] externalIds = { -1, -1 };
    private static readonly int[] shadowInitializations = new int[2];

    // Count actual assignment to the native shadow actor, including instances removed between frames.
    private static void ObserveMatrixGunOwner(Gun __instance, GameActor __0)
    {
        if (__0 == null || __instance == null || externalIds[1] < 0) return;
        int k = Array.IndexOf(externalIds, __instance.PickupObjectId);
        if (k >= 0 && (bool)InvokeStatic("EtgMultiplayer.EtgMultiplayerPlugin", "IsShadowPlayer", __0)) shadowInitializations[k]++;
    }

    // Prefix observes content loading; it neither replaces the fingerprint nor alters a result.
    private static void RegisterMatrixGuns()
    {
        if (externalIds[1] >= 0) return;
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
            string key = i == 0 ? "matrix:safe" : "matrix:relay";
            Gun gun = UnityEngine.Object.Instantiate(original.gameObject, holder.transform, false).GetComponent<Gun>();
            gun.gameObject.name = key;
            // The clone must not claim the original journal GUID in discovery.
            EncounterTrackable track = gun.GetComponent<EncounterTrackable>();
            if (track != null) track.EncounterGuid = key;
            int id = db.Objects.Count;
            gun.PickupObjectId = id;
            db.Objects.Add(gun);
            Require((bool)AccessTools.Method(api, "RegisterPickup").Invoke(null, new object[] { key, id }), "Registration refused: " + key);
            if (i == 0) Require((bool)AccessTools.Method(api, "RegisterShadowSafeGun").Invoke(null, new object[] { key, id }), "Safe declaration refused.");
            externalIds[i] = id;
        }
    }

    private IEnumerator RunExternalGuns()
    {
        Require(externalIds[0] >= 0 && externalIds[1] > externalIds[0], "Missing synthetic catalog entries before first snapshot.");
        string list = externalIds[0] + "," + externalIds[1];
        File.WriteAllText(Path.Combine(root, role + "-synthetic-layout.txt"), list);
        yield return Barrier("synthetic-catalog");
        Require(ReadShared(Path.Combine(root, "A-synthetic-layout.txt")) == ReadShared(Path.Combine(root, "B-synthetic-layout.txt")), "Synthetic layouts differ; no cross-layout admission test.");
        foreach (string sender in new string[] { "A", "B" })
        for (int k = 0; k < 2; k++)
        {
            int gunId = externalIds[k];
            string label = (k == 0 ? "safe-" : "relay-") + sender;
            phase = "synthetic-" + label;
            int initBefore = shadowInitializations[k];
            yield return Barrier(label + "-counter-ready");
            if (role == sender) { EquipFreshTestGun(gunId); SetAim(7f, 0f); }
            yield return Barrier(label + "-equip");
            yield return Hold(0.7f);
            yield return Barrier(label + "-fire");
            long txBefore = SafeReadLong("playerShotFramesSent"), rxBefore = SafeReadLong("playerShotSnapshotsReceived");
            Require(txBefore >= 0 && rxBefore >= 0, "Missing relay counters.");
            HashSet<uint> sentIds = new HashSet<uint>();
            uint capturedRelayId = 0;
            bool rigObserved = false, nativeVisible = false, captured = false;
            float end = Time.realtimeSinceStartup + 2f;
            if (role == sender) SetTrigger(true);
            while (Time.realtimeSinceStartup < end)
            {
                if (role == sender)
                {
                    foreach (Projectile p in StaticReferenceManager.AllProjectiles)
                        if (p != null && p.Owner == player && p.PossibleSourceGun != null && p.PossibleSourceGun.PickupObjectId == gunId &&
                            p.sprite != null && p.sprite.renderer != null && p.sprite.renderer.enabled && p.sprite.renderer.isVisible) nativeVisible = true;
                    foreach (DictionaryEntry e in (IDictionary)Read(mod, "localPlayerShots"))
                    {
                        Projectile p = e.Key as Projectile;
                        if (p != null && p.PossibleSourceGun != null && p.PossibleSourceGun.PickupObjectId == gunId)
                            sentIds.Add(Convert.ToUInt32(Read(Read(e.Value, "frame"), "id")));
                    }
                }
                else
                {
                    foreach (object rig in ((IDictionary)Read(mod, "shadowPeers")).Values)
                    {
                        Gun g = Read(rig, "activeGun") as Gun;
                        if (g != null && g.PickupObjectId == gunId) rigObserved = true;
                    }
                    foreach (Projectile p in (IEnumerable)ReadStatic(productType, "shadowProjectiles"))
                        if (p != null && p.PossibleSourceGun != null && p.PossibleSourceGun.PickupObjectId == gunId &&
                            p.sprite != null && p.sprite.renderer != null && p.sprite.renderer.enabled && p.sprite.renderer.isVisible) nativeVisible = true;
                    foreach (object shot in ((IDictionary)Read(mod, "teammateShots")).Values)
                    {
                        object f = Read(shot, "frame");
                        if (Convert.ToInt32(Read(f, "owner")) != (sender == "A" ? 0 : 1)) continue;
                        tk2dSprite s = Read(shot, "visual") as tk2dSprite;
                        if (capturedRelayId == 0 && s != null && s.renderer != null && s.renderer.enabled && s.renderer.isVisible)
                            capturedRelayId = Convert.ToUInt32(Read(f, "id"));
                    }
                }
                if (!captured && (nativeVisible || capturedRelayId != 0)) { CaptureShot("shot-" + label + "-" + role + ".png"); captured = true; }
                yield return null;
            }
            if (role == sender) ReleaseFire();
            long tx = SafeReadLong("playerShotFramesSent") - txBefore, rx = SafeReadLong("playerShotSnapshotsReceived") - rxBefore;
            string txPath = Path.Combine(root, label + "-sent-ids.txt");
            if (role == sender) File.WriteAllText(txPath, String.Join(",", new List<uint>(sentIds).ConvertAll(x => x.ToString()).ToArray()));
            yield return Barrier(label + "-observed");
            uint sameId = 0;
            foreach (string val in ReadShared(txPath).Split(',')) { uint id; if (UInt32.TryParse(val, out id) && id == capturedRelayId) { sameId = id; break; } }
            int initialized = shadowInitializations[k] - initBefore;
            Note("synthetic-evidence", "case=" + label + " gun=" + gunId + " claimedSafe=" + (k == 0) + " shadowInitializations=" + initialized + " receiverRigHeld=" + rigObserved + " nativeVisible=" + nativeVisible + " tx=" + tx + " rx=" + rx + " matchingVisibleShotId=" + sameId);
            if (role == sender) Require(nativeVisible && (k == 0 ? tx == 0 : tx > 0), "Shooter evidence failed: " + label);
            else Require(k == 0 ? initialized > 0 && rigObserved && nativeVisible && rx == 0 : initialized == 0 && !rigObserved && rx > 0 && sameId != 0, "Observer evidence failed: " + label);
            yield return Hold(1f);
        }
        yield return Barrier("synthetic-done");
    }
}
