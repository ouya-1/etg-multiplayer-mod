using System;
using System.Collections.Generic;
using UnityEngine;

public partial class tk2dSpriteAnimator
{
    public Action<tk2dSpriteAnimator, tk2dSpriteAnimationClip> OnPlayAnimationCalled;
    private float clipFps, clipTime;
    private int previousFrame;
    public int starts;
    public float Phase { get { return clipTime; } }
    public bool IsPlaying(tk2dSpriteAnimationClip clip) { return Playing && ReferenceEquals(CurrentClip, clip); }
    private void WarpClipToLocalTime(tk2dSpriteAnimationClip clip, float phase, bool skipEvents) { starts++; }
    private void OnAnimationCompleted() { }
    public void AdvancePhase(float phase) { clipTime = phase; }
}

namespace EtgMultiplayer
{
    public static class BulletScriptDeathRunner
    {
        public static int Main() { return EtgMultiplayerPlugin.RunBulletScriptDeath(); }
    }

    public partial class EtgMultiplayerPlugin
    {
        private static AIActor ShotgunActor(string name, bool selected, bool completed)
        {
            AIActor actor = Actor();
            actor.EnemyGuid = name;
            actor.healthHaver.IsDead = true;
            actor.healthHaver.spawnBulletScript = true;
            actor.healthHaver.chanceToSpawnBulletScript = name == "West" || name == "SawedOff" ? 1f
                : name == "Executioner" || name == "Blue" ? .5f : .3f;
            actor.healthHaver.overrideDeathAnimBulletScript = "burst";
            actor.spriteAnimator.clips["burst"] = new tk2dSpriteAnimationClip { name = "burst" };
            actor.spriteAnimator.clips["die"] = new tk2dSpriteAnimationClip { name = "die" };
            actor.spriteAnimator.Play(actor.spriteAnimator.clips[selected ? "burst" : "die"]);
            actor.spriteAnimator.Playing = !completed;
            if (selected) actor.CorpseObject = null;
            return actor;
        }

        private void SelectedDeath(string name, bool selected, bool completed)
        {
            AIActor hostActor = ShotgunActor(name, selected, completed);
            enemyStates[7] = new EnemyState { actor = hostActor, wireId = 7, guid = name };
            hostDeathAngles[hostActor.gameObject.GetInstanceID()] = 64;
            if (completed)
            {
                HealthHaverFinalizeDeathPostfix(hostActor.healthHaver);
                Check(finalizedHostDeaths.Count == 1, name + " completed clip captured before destroyed body leaves registry");
            }
            BroadcastEnemySnap();
            var client = new EtgMultiplayerPlugin { hosting = false, IsClient = true };
            foreach (byte[] packet in sentPackets)
                if (packet[4] == MsgEnemyDeath)
                {
                    Check(packet.Length == 8 + 14 + 4, name + " death record remains fourteen bytes");
                    client.ParseDeathRecords(packet);
                }
            EnemyDeathDescriptor descriptor;
            Check(client.pendingDeathDescriptors.TryGetValue(7, out descriptor), name + " real wire descriptor reaches client");
            Check(((descriptor.flags & 64) != 0) == selected,
                name + " descriptor carries actual chosen burst selected=" + selected + " completed=" + completed);
            Check(descriptor.corpsePolicy == (selected ? EnemyDeathProfiles.CorpseNone : EnemyDeathProfiles.CorpseAuthoritative),
                name + " selected no-corpse result stays independent from animation flag");
            AIActor replica = ShotgunActor(name, false, false);
            replica.healthHaver.chanceToSpawnBulletScript = selected ? 0f : 1f;
            replica.spriteAnimator.CurrentClip = null;
            replica.spriteAnimator.plays = 0;
            replica.spriteAnimator.starts = 0;
            bool played, directional;
            string path;
            tk2dSpriteAnimationClip clip = ResolveForDescriptor(replica, replica.healthHaver, replica.spriteAnimator,
                descriptor, out played, out directional, out path);
            Check(ReferenceEquals(clip, replica.spriteAnimator.clips[selected ? "burst" : "die"]),
                name + " playback resolves authoritative choice despite opposite local probability selected=" + selected + " completed=" + completed);
            Check(!selected || played && replica.spriteAnimator.plays == 2 && replica.spriteAnimator.starts == 1,
                name + " Resolve and DeathFx both call native Play without restarting burst");
            Check(hostActor.spriteAnimator.plays == 1,
                name + " capture never restarts host selected clip");
        }

        private void ExcludedDeath(string mode)
        {
            AIActor actor = ShotgunActor("West", true, false);
            if (mode == "disabled") actor.healthHaver.spawnBulletScript = false;
            if (mode == "no-override") actor.healthHaver.overrideDeathAnimBulletScript = "";
            if (mode == "foreign-clip") actor.spriteAnimator.CurrentClip = new tk2dSpriteAnimationClip { name = "burst" };
            if (mode == "missing-clip") actor.spriteAnimator.CurrentClip = null;
            if (mode == "frozen") actor.nativeDeathVariant = EnemyDeathProfiles.VariantFreeze;
            if (mode == "shatter") actor.nativeDeathVariant = EnemyDeathProfiles.VariantShatter;
            EnemyDeathDescriptor descriptor = Describe(actor, mode == "erased");
            Check((descriptor.flags & 64) == 0, "capture excludes " + mode);
            Check(mode != "erased" || descriptor.variant == EnemyDeathProfiles.VariantDissolve,
                "erase keeps dissolve selection " + mode);
        }

        private static void OrdinaryOverride()
        {
            AIActor actor = ShotgunActor("ordinary", false, false);
            actor.healthHaver.overrideDeathAnimation = "custom";
            actor.spriteAnimator.clips["custom"] = new tk2dSpriteAnimationClip { name = "custom" };
            bool played, directional;
            string path;
            tk2dSpriteAnimationClip clip = ResolveForDescriptor(actor, actor.healthHaver, actor.spriteAnimator,
                new EnemyDeathDescriptor { angle = 64 }, out played, out directional, out path);
            Check(ReferenceEquals(clip, actor.spriteAnimator.clips["custom"]) && played && path == "override",
                "ordinary non-burst override retains priority");
        }

        private void FallingSelection(bool selectedBeforeFalling)
        {
            AIActor actor = ShotgunActor("Regular", selectedBeforeFalling, false);
            actor.IsFalling = true;
            EnemyDeathDescriptor descriptor = Describe(actor);
            Check(((descriptor.flags & 64) != 0) == selectedBeforeFalling,
                "falling preserves actual selected clip instead of adding a speculative gate " + selectedBeforeFalling);
            Check(descriptor.corpsePolicy == EnemyDeathProfiles.CorpseNone,
                "falling corpse policy remains independent " + selectedBeforeFalling);
        }

        private static void NativeRepeatedPlay()
        {
            AIActor actor = ShotgunActor("Regular", true, false);
            actor.spriteAnimator.AdvancePhase(7f);
            int starts = actor.spriteAnimator.starts;
            actor.spriteAnimator.Play(actor.spriteAnimator.CurrentClip);
            Check(actor.spriteAnimator.Phase == 7f && actor.spriteAnimator.starts == starts,
                "actual native Play early return preserves progressed clip phase");
        }

        public static int RunBulletScriptDeath()
        {
            foreach (string name in new[] { "West", "SawedOff", "Pirate", "Regular", "Blue", "Executioner" })
                foreach (bool selected in new[] { false, true })
                    foreach (bool completed in new[] { false, true })
                    {
                        Instance = new EtgMultiplayerPlugin();
                        Instance.SelectedDeath(name, selected, completed);
                    }
            foreach (string mode in new[] { "disabled", "no-override", "foreign-clip", "missing-clip", "erased", "frozen", "shatter" })
            {
                Instance = new EtgMultiplayerPlugin();
                Instance.ExcludedDeath(mode);
            }
            OrdinaryOverride();
            Instance = new EtgMultiplayerPlugin(); Instance.FallingSelection(false);
            Instance = new EtgMultiplayerPlugin(); Instance.FallingSelection(true);
            NativeRepeatedPlay();
            Console.WriteLine("BULLET-SCRIPT-DEATH checks={0} failures={1}", checks, failures);
            return failures == 0 ? 0 : 1;
        }
    }
}
