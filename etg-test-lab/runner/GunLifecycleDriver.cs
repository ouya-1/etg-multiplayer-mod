using System;
using System.Collections;
using System.Linq;
using HarmonyLib;
using Dungeonator;
using UnityEngine;

// Opt-in diagnostic coroutine, NOT registered with the common driver. The caller supplies
// independent endpoint journals, room/target setup and genuine native/transport observers.
// The driver never infers a slash from Attack(), a wire from a template, or reward from time.
public sealed partial class EtgLabDriver
{
    // At most one operation per endpoint. These postfixes observe actual native entry,
    // rather than AttackResult, IsFiring, or an animation being played in isolation.
    static Gun lcNativeGun;
    static ArtfulDodgerRoomController lcNativeRoom;
    static Action<string, string> lcNativeRecord;

    static void LcSlashReturned(Gun __instance, IEnumerator __result, bool __runOriginal)
    {
        if (__runOriginal && __result != null && __instance == lcNativeGun && lcNativeRecord != null)
            lcNativeRecord("slash", ",\"source\":\"HandleSlash\",\"ms\":" + (int)(Time.time * 1000));
    }

    static void LcRewardReturned(ArtfulDodgerRoomController __instance, IEnumerator __result, bool __runOriginal)
    {
        if (__runOriginal && __result != null && __instance == lcNativeRoom && lcNativeRecord != null)
            lcNativeRecord("reward", ",\"controller\":" + __instance.GetInstanceID());
    }

    public interface ILifecycleObservation
    {
        // Return false until all case-specific probes, target geometry and both endpoints
        // are armed. Hook callbacks call record(kind, comma-prefixed evidence fields).
        bool Arm(string variant, bool owner, PlayerController p, Gun g, Action<string, string> record);
        // Return a JSON array of hooks which actually covered the entire window, not requested hooks.
        string Close(out bool observedTerminalWindow);
    }

    public static Gun LifecycleResource(bool minigame)
    {
        return PickupObjectDatabase.GetById(minigame ? 251 : 574) as Gun;
    }

    // Caller prepares a real active minigame (not just a spawned pistol), known spare,
    // full/nonfull player health, realistic targets and a matching observer-side remote gun.
    // The peer must pass the actor's room/session metadata, never its own Unity instance
    // IDs as actor IDs. Its remoteGun/emitter must identify the actually observed rig.
    public IEnumerable LifecycleOperation(PlayerController p, Gun g, Gun spare,
        string run, string caseId, string actor, int slot, int epoch, int op, string variant,
        string roomKey, int remoteGun, int emitter, ILifecycleObservation hooks, Action<string> journal)
    {
        bool owner = role == actor, last = variant == "last_round";
        var room = p == null ? null : p.CurrentRoom;
        int gunId = g == null ? 0 : g.GetInstanceID(), seq = 0;
        string common = "\"run\":" + Quote(run) + ",\"caseId\":" + Quote(caseId)
            + ",\"actor\":" + Quote(actor) + ",\"role\":" + Quote(role) + ",\"room\":" + Quote(roomKey)
            + ",\"slot\":" + slot + ",\"epoch\":" + epoch + ",\"operation\":" + op
            + ",\"variant\":" + Quote(variant) + (owner ? ",\"gun\":" + gunId : "");
        Action<string, string> record = (k, fields) => journal("{" + common
            + ",\"seq\":" + (++seq) + ",\"kind\":" + Quote(k) + fields + "}");
        var ctrl = owner && g != null ? g.GetComponent<ArtfulDodgerGunController>() : null;
        var nativeRoom = owner && last && room != null ? UnityEngine.Object.FindObjectsOfType<ArtfulDodgerRoomController>()
            .Where(c => c != null && c.isActiveAndEnabled && ((Vector2)c.transform.position).GetAbsoluteRoom() == room).ToArray() : null;
        var start = ctrl == null ? null : AccessTools.Field(typeof(ArtfulDodgerGunController), "m_startRoom");
        bool full = p != null && p.healthHaver != null && p.healthHaver.GetCurrentHealth() == p.healthHaver.GetMaxHealth();
        bool equipped = !owner || (g != null && p != null && g.CurrentOwner == p && p.CurrentGun == g);
        bool hasSpare = spare != null && spare != g && p != null && p.inventory.AllGuns.Contains(spare);
        if (room == null || SSRoomKey(room) != roomKey || !equipped
            || (owner && last && (!hasSpare || ctrl == null || !ctrl.isActiveAndEnabled || start == null
                || !object.ReferenceEquals(start.GetValue(ctrl), room) || nativeRoom.Length != 1 || g.CurrentAmmo != 1))
            || (owner && !last && (!g.IsHeroSword || !g.HeroSwordDoesntBlank || full != (variant != "nonfull")
                || (variant == "switch" && !hasSpare))))
        {
            record("prereq_missing", ",\"reason\":\"room, equipment, health or live controller mismatch\"");
            yield break;
        }
        string initial = owner ? (last ? ",\"mechanism\":\"ArtfulDodgerGunController\",\"ammo\":" + g.CurrentAmmo
            + ",\"controller\":" + nativeRoom[0].GetInstanceID() + ",\"backup\":" + spare.GetInstanceID()
            + ",\"backupResource\":" + spare.PickupObjectId : ",\"heroSword\":" + SynBool(g.IsHeroSword)
            + ",\"doesntBlank\":" + SynBool(g.HeroSwordDoesntBlank) + ",\"fullHealth\":" + SynBool(full))
            : ",\"remoteGun\":" + remoteGun;
        record("begin", initial + ",\"emitter\":" + emitter);
        if (hooks == null || !hooks.Arm(variant, owner, p, g, record))
        {
            record("unproven", ",\"reason\":\"observation adapters not bound\"");
            yield break;
        }
        Action<Projectile> birth = x => { if (x != null) record("birth", ",\"object\":" + x.GetInstanceID()); };
        // Zero/removal, damage and wire observers must come from the external adapters;
        // frame polling cannot prove intermediate state when destruction occurs within a frame.
        if (owner) g.PostProcessProjectile += birth;
        bool closed = false;
        Harmony native = null;
        System.Reflection.MethodInfo original = null, postfix = null;
        try
        {
            if (owner)
            {
                if (lcNativeRecord != null) throw new InvalidOperationException("overlapping lifecycle observer");
                original = last ? AccessTools.Method(typeof(ArtfulDodgerRoomController), "HandleReward")
                    : AccessTools.Method(typeof(Gun), "HandleSlash");
                postfix = AccessTools.Method(typeof(EtgLabDriver), last ? "LcRewardReturned" : "LcSlashReturned");
                if (original == null || postfix == null)
                {
                    record("unproven", ",\"reason\":\"native hook unavailable\"");
                    yield break;
                }
                native = new Harmony("etg.testlab.lifecycle.native");
                native.Patch(original, postfix: new HarmonyMethod(postfix));
                lcNativeRecord = record;
                lcNativeGun = g;
                lcNativeRoom = last ? nativeRoom[0] : null;
            }
            foreach (object t in NpcBarrier("lifecycle-arm-" + op, caseId)) yield return t;
            if (owner)
            {
                record("press", ",\"ms\":" + (int)(Time.time * 1000));
                g.Attack();
                yield return null;
                if (g != null) g.CeaseAttack();
                if (variant == "cooldown")
                {
                    float after = Time.time + .05f;
                    while (Time.time < after) yield return null;
                    record("repress", ",\"ms\":" + (int)(Time.time * 1000));
                    g.Attack();
                    yield return null;
                    if (g != null) g.CeaseAttack();
                }
                if (variant == "switch")
                {
                    p.inventory.ChangeGun(p.inventory.AllGuns.IndexOf(spare) - p.inventory.AllGuns.IndexOf(g));
                    Gun selected = p.CurrentGun;
                    if (selected != null) record("switched", ",\"current\":" + selected.GetInstanceID()
                        + ",\"resource\":" + selected.PickupObjectId);
                }
            }
            foreach (object t in NpcBarrier("lifecycle-fire-" + op, caseId)) yield return t;
            float finish = Time.time + (last ? 7f : 1f);
            while (Time.time < finish)
            {
                if (p.CurrentRoom != room) { record("room_left", ""); break; }
                yield return null;
            }
            foreach (object t in NpcBarrier("lifecycle-tail-" + op, caseId)) yield return t;
            bool terminal;
            string covered = hooks.Close(out terminal);
            closed = true;
            string extra = owner && last ? ",\"oldPresent\":" + SynBool(p.inventory.AllGuns.Any(x => x != null && x.GetInstanceID() == gunId))
                + ",\"sameRoom\":" + SynBool(p.CurrentRoom == room) + ",\"current\":"
                + (p.CurrentGun == null ? 0 : p.CurrentGun.GetInstanceID()) : "";
            ILifecycleRemoteTail tail = hooks as ILifecycleRemoteTail;
            if (!owner && last && terminal && tail != null) extra += ",\"visible\":" + SynBool(tail.OldWireVisible);
            record("end", extra + ",\"tailClosed\":" + SynBool(terminal) + ",\"coverage\":" + (covered ?? "[]"));
        }
        finally
        {
            if (native != null)
            {
                lcNativeRecord = null; lcNativeGun = null; lcNativeRoom = null;
                native.Unpatch(original, postfix);
            }
            if (owner && g != null) g.PostProcessProjectile -= birth;
            if (!closed) { bool ignored; hooks.Close(out ignored); }
        }
    }

    public interface ILifecycleRemoteTail { bool OldWireVisible { get; } }
}
