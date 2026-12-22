using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using Dungeonator;
using EtgMultiplayer;
using HarmonyLib;
using UnityEngine;

public sealed partial class EtgLabDriver
{
    // Driver and probe are distinct plugins. Read the existing observer without
    // linking the runner against the probe DLL or recreating presentation state.
    static MethodInfo p4Capture;
    static object P4Read(object o, string field)
    {
        if (o == null) return null;
        var f = AccessTools.Field(o.GetType(), field);
        return f == null ? null : f.GetValue(o);
    }

    void P4PeerHeld(EtgMultiplayerPlugin mod, string fields, int slot, int resource)
    {
        if (p4Capture == null)
        {
            var probe = AccessTools.TypeByName("RuntimeDiffProbe");
            var witness = probe == null ? null : probe.Assembly.GetType("GunNoSpriteWitness");
            p4Capture = witness == null ? null : witness.GetMethod("Capture", BindingFlags.Static | BindingFlags.NonPublic);
            if (p4Capture == null) return;
        }
        var lookup = AccessTools.Method(mod.GetType(), "WeaponOwnerForSlot", new[] { typeof(int) });
        var peer = lookup == null ? null : lookup.Invoke(mod, new object[] { slot });
        var state = StateOwner(mod, "weaponsState");
        if (peer == null || state == null) return;
        var w = p4Capture.Invoke(null, new object[] { slot, peer, state, null, null }) as IDictionary;
        if (w == null || !object.Equals(w["effectiveGun"], (ushort)resource)
            || !object.Equals(w["handGun"], (ushort)resource) || !object.Equals(w["handActive"], true)
            || !object.Equals(w["drawReady"], true) || !(w["operationId"] is ushort)
            || (ushort)w["operationId"] == 0 || !object.Equals(w["handOperation"], w["operationId"])) return;
        var visuals = P4Read(state, "remoteGunVisuals") as IDictionary;
        var visual = visuals == null ? null : visuals[slot];
        var hand = P4Read(visual, "go") as GameObject;
        var sprite = P4Read(visual, "sprite") as tk2dBaseSprite;
        if (hand == null || sprite == null || !object.Equals(w["handId"], hand.GetInstanceID())
            || !sprite.gameObject.activeInHierarchy || sprite.renderer == null || !sprite.renderer.enabled
            || (sprite.gameObject != hand && !sprite.transform.IsChildOf(hand.transform))) return;
        var animator = sprite.GetComponent<tk2dSpriteAnimator>();
        var clip = animator == null ? null : animator.CurrentClip;
        int fr = clip == null || clip.frames == null || !animator.Playing ? -1 : animator.CurrentFrame;
        if (fr < 0 || fr >= clip.frames.Length) return;
        var actual = clip.frames[fr];
        if (actual == null || actual.spriteCollection != sprite.Collection || actual.spriteId != sprite.spriteId) return;
        PickupProbe("P4HeldSwing", clip.name, fr, (int)(ushort)w["operationId"]);
        // A rendered clip is evidence, not proof that this was the released tier's
        // actual swing, that audio posted, or that a VFX/borrow lifetime closed.
        EmitEvent("p4_held_sample", fields + ",\"stage\":\"peer_render\",\"side\":\"peer\",\"hand\":\"main\""
            + ",\"handInstance\":" + hand.GetInstanceID() + ",\"effectiveGun\":" + resource
            + ",\"operationId\":" + (ushort)w["operationId"] + ",\"observedFrame\":" + Time.frameCount
            + ",\"clip\":" + Quote(clip.name) + ",\"clipFrame\":" + fr + ",\"drawing\":true}");
    }

    string P4MechanismPrerequisite(PlayerController p, Gun g)
    {
        var room = p.CurrentRoom;
        var spare = p.inventory.AllGuns.FirstOrDefault(x => x != null && x != g && x.CurrentOwner == p);
        if (spare == null) return "no independently owned spare gun";
        var ctrl = g.GetComponent<ArtfulDodgerGunController>();
        if (ctrl != null)
        {
            if (!ctrl.isActiveAndEnabled || !object.ReferenceEquals(P4Read(ctrl, "m_startRoom"), room))
                return "actual pistol controller is not active in its native start room";
            int n = UnityEngine.Object.FindObjectsOfType<ArtfulDodgerRoomController>().Count(c =>
                c != null && c.isActiveAndEnabled && ((Vector2)c.transform.position).GetAbsoluteRoom() == room);
            if (n != 1) return "native minigame requires one active room controller; observed " + n;
            if (g.CurrentAmmo != 1) return "equipped minigame pistol does not have exactly one round";
            return "same-frame zero/removal, receiver wire retirement and bound audio emitter not armed";
        }
        if (!g.IsHeroSword || !g.HeroSwordDoesntBlank) return "equipped fixture lacks a native lifecycle mechanism";
        if (p.healthHaver == null) return "actor health not available";
        var enemies = room.GetActiveEnemies(RoomHandler.ActiveEnemyType.All);
        int targets = enemies == null ? 0 : enemies.Where(e => e != null && e.healthHaver != null
            && !e.healthHaver.IsDead).Select(e => e.healthHaver.GetInstanceID()).Distinct().Count();
        if (targets < 3) return "three independently live target health handles required; observed " + targets;
        return "arc/occlusion target placement, per-target damage, remote rig/emitter and full-window hooks not armed";
    }
}
