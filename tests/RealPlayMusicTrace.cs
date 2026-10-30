using System;
using System.Globalization;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

public sealed partial class RealPlayProbe
{
    private UnityEngine.Object musicTraceDungeon;
    private int musicTraceCount;
    private static readonly string[] MusicTraceMethods = {
        "NotifyEnteredNewRoom", "NotifyRoomSuddenlyHasEnemies",
        "NotifyCurrentRoomEnemiesCleared", "SwitchToBossMusic",
        "SwitchToDragunTwo", "EndBossMusic", "EndBossMusicNoVictory",
        "EndVictoryMusic", "SwitchToEndTimesMusic"
    };
    private static readonly FieldInfo[] MusicTraceFields = {
        AccessTools.Field(typeof(DungeonFloorMusicController), "m_currentState"),
        AccessTools.Field(typeof(DungeonFloorMusicController), "m_overrideMusic"),
        AccessTools.Field(typeof(DungeonFloorMusicController), "m_isVictoryState"),
        AccessTools.Field(typeof(DungeonFloorMusicController), "m_cooldownTimerRemaining")
    };

    private void InstallProbeMusicTrace(Harmony observation)
    {
        foreach (string name in MusicTraceMethods)
        {
            MethodInfo method = AccessTools.Method(typeof(DungeonFloorMusicController), name);
            if (method == null) throw new MissingMethodException(typeof(DungeonFloorMusicController).FullName, name);
            observation.Patch(method, finalizer: new HarmonyMethod(typeof(RealPlayProbe), "ObserveProbeMusic"));
        }
        Log("MUSIC-TRACE installed methods=" + MusicTraceMethods.Length
            + " limitPerDungeon=256 evidence=native-call-not-audio-output");
    }

    public static Exception ObserveProbeMusic(DungeonFloorMusicController __instance,
        MethodBase __originalMethod, object[] __args, Exception __exception)
    {
        RealPlayProbe p = instance;
        if (p == null) return __exception;
        // Observation must never replace an original exception or break gameplay.
        try
        {
            UnityEngine.Object dungeon = GameManager.HasInstance ? GameManager.Instance.Dungeon : null;
            if (!ReferenceEquals(p.musicTraceDungeon, dungeon))
            {
                p.musicTraceDungeon = dungeon;
                p.musicTraceCount = 0;
            }
            if (p.musicTraceCount > 256) return __exception;
            if (p.musicTraceCount++ == 256)
            {
                p.Log("MUSIC-TRACE truncated limitPerDungeon=256 furtherCallsUnobserved=true");
                return __exception;
            }
            string state = "";
            foreach (FieldInfo field in MusicTraceFields)
                state += " " + (field == null ? "missingField" : field.Name) + "="
                    + (field == null ? "unknown" : Convert.ToString(field.GetValue(__instance), CultureInfo.InvariantCulture));
            string eventName = __originalMethod.Name == "SwitchToBossMusic" && __args.Length > 0
                ? Convert.ToString(__args[0], CultureInfo.InvariantCulture) : "";
            // #318/g2-direct-audio: the native call above is observed on BOTH ends. Two ends calling the
            // same method prove nothing about the channel, so every line also carries the product's own
            // 0xCF state on this side: a client that never received the host's frame shows host=...
            // beside its own empty client=... even though its native method did run.
            p.Log("MUSIC-TRACE utc=" + DateTimeOffset.UtcNow.ToString("O", CultureInfo.InvariantCulture)
                + " frame=" + Time.frameCount + " role=" + (p.role ?? "-")
                + " method=" + __originalMethod.Name
                + " event=" + eventName + " outcome=" + (__exception == null ? "returned" : "threw")
                + " exception=" + (__exception == null ? "none" : __exception.GetType().FullName)
                + " " + BossMusicState(p) + state);
        }
        catch { }
        return __exception;
    }

    // The product's own channel state, read through the plugin's private fields (observation only).
    // No local functions: the probe compiles with -langversion:5.
    private static string BossMusicState(RealPlayProbe p)
    {
        EtgMultiplayer.EtgMultiplayerPlugin plugin = EtgMultiplayer.EtgMultiplayerPlugin.Instance;
        if (plugin == null) return "bossMusic=no-plugin";
        try
        {
            const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;
            Type type = typeof(EtgMultiplayer.EtgMultiplayerPlugin);
            return "bossMusic host[track=" + MusicField(plugin, type, Hidden, "bossMusicTrack")
                + " playing=" + MusicField(plugin, type, Hidden, "bossMusicPlaying")
                + " direct=" + MusicField(plugin, type, Hidden, "bossMusicDragunTwo")
                + " seq=" + MusicField(plugin, type, Hidden, "bossMusicSequence")
                + " starts=" + MusicField(plugin, type, Hidden, "bossMusicStarts") + "]"
                + " client[track=" + MusicField(plugin, type, Hidden, "clientBossMusicTrack")
                + " playing=" + MusicField(plugin, type, Hidden, "clientBossMusicPlaying")
                + " direct=" + MusicField(plugin, type, Hidden, "clientBossMusicDragunTwo")
                + " applied=" + MusicField(plugin, type, Hidden, "bossMusicClientApplies")
                + " appliedDirect=" + MusicField(plugin, type, Hidden, "bossMusicAppliedDragunTwo")
                + " hasApplied=" + MusicField(plugin, type, Hidden, "clientBossMusicHasApplied") + "]";
        }
        catch (Exception error) { return "bossMusic=err(" + error.GetType().Name + ")"; }
    }

    private static object MusicField(object plugin, Type type, BindingFlags flags, string name)
    {
        FieldInfo field = type.GetField(name, flags);
        return field == null ? "?" : field.GetValue(plugin);
    }
}
