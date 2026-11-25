using System;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        // #332/#236 shared boss music authority. Native selection happens only on the host
        // (GenericIntroDoer.TriggerSequence -> SwitchToBossMusic), so the client needs the chosen
        // event name, not a locally guessed one. Observed at the real native call sites:
        // SwitchToBossMusic (start), EndBossMusic / EndBossMusicNoVictory (stop).
        private static readonly FieldInfo BossMusicVictoryStateField = AccessTools.Field(
            typeof(DungeonFloorMusicController), "m_isVictoryState");
        // `SwitchToDragunTwo` 硬编码的事件名（decompiled/DungeonFloorMusicController.cs:170）。0xCF 的
        // 播放帧要求名字非空，客机也只把它当日志值用（真正执行的是原生方法本身）。
        private const string DragunTwoTrack = "Play_MUS_Boss_Theme_Dragun_02";
        private bool bossMusicHooksReady;
        private string bossMusicTrack = "";
        private bool bossMusicPlaying;
        private int bossMusicOwnerId;
        private int bossMusicRoomX, bossMusicRoomY;
        private uint bossMusicSequence;
        private float bossMusicNextSendAt;
        private uint bossMusicAppliedSequence;
        private string clientBossMusicTrack = "";
        private bool clientBossMusicPlaying;
        private bool bossMusicClientPending;
        private bool bossMusicApplying;
        private int bossMusicStarts, bossMusicStops, bossMusicClientApplies;
        // Owner id carried by the last received frame; the client needs it to place the emitter.
        private int clientBossMusicOwnerId;
        private int bossMusicSendLogCount;
        private bool bossMusicVictoryEnding;
        // #318/g2-direct-audio：这一帧"播放"是不是一次原生直接切曲（Dragun 二阶段），而不是普通曲目名。
        private bool bossMusicDragunTwo;
        private bool clientBossMusicVictoryEnding;
        private bool clientBossMusicDragunTwo;
        // 客机侧上一次应用的是不是直接切曲，与曲目名一起参与幂等判据。
        private bool bossMusicAppliedDragunTwo;
        private bool clientBossMusicAppliedPlaying;
        private string clientBossMusicAppliedTrack = "";
        private bool clientBossMusicAppliedVictoryEnding;
        private bool clientBossMusicHasApplied;

        private void InstallBossMusicHooks(Harmony harmony)
        {
            bossMusicHooksReady = false;
            try
            {
                Type hooks = typeof(EtgMultiplayerPlugin);
                harmony.Patch(AccessTools.Method(typeof(DungeonFloorMusicController), "SwitchToBossMusic",
                        new Type[] { typeof(string), typeof(GameObject) }),
                    postfix: new HarmonyMethod(hooks.GetMethod("BossMusicSwitchedPostfix")));
                harmony.Patch(AccessTools.Method(typeof(DungeonFloorMusicController), "EndBossMusic", new Type[0]),
                    postfix: new HarmonyMethod(hooks.GetMethod("BossMusicEndedPostfix")));
                harmony.Patch(AccessTools.Method(typeof(DungeonFloorMusicController), "EndBossMusicNoVictory", new Type[0]),
                    postfix: new HarmonyMethod(hooks.GetMethod("BossMusicEndedPostfix")));
                // #318/g2-direct-audio：Dragun 换阶段时原生绕开 SwitchToBossMusic 直接切曲
                //（decompiled/DraGunController.cs:440/503），没有这一处钩子，主机切了、客机还停在前一首。
                harmony.Patch(AccessTools.Method(typeof(DungeonFloorMusicController), "SwitchToDragunTwo", new Type[0]),
                    postfix: new HarmonyMethod(hooks.GetMethod("BossMusicDragunTwoPostfix")));
                bossMusicHooksReady = true;
                LogBoth("Boss music authority hooks installed (host selects, client mirrors current state).");
            }
            catch (Exception error) { LogBoth("Boss music hooks unavailable: " + error.Message); }
        }

        // Runs on BOTH ends for the native call itself. Only the host publishes; the client's own
        // mirror call would otherwise re-enter this postfix, so applying is explicitly guarded.
        public static void BossMusicSwitchedPostfix(string bossMusicString, GameObject source)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || plugin.bossMusicApplying || plugin.IsClient) return;
            if (string.IsNullOrEmpty(bossMusicString)) return;
            plugin.bossMusicTrack = bossMusicString;
            plugin.bossMusicPlaying = true;
            // A normal intro switch supersedes any earlier direct switch.
            plugin.bossMusicDragunTwo = false;
            plugin.bossMusicOwnerId = 0;
            plugin.bossMusicRoomX = plugin.bossMusicRoomY = 0;
            AIActor actor = source == null ? null : source.GetComponent<AIActor>();
            if (actor != null)
            {
                foreach (System.Collections.Generic.KeyValuePair<int, EnemyState> entry in plugin.enemyStates)
                    if (entry.Value != null && entry.Value.actor == actor) { plugin.bossMusicOwnerId = entry.Key; break; }
                if (actor.ParentRoom != null)
                {
                    plugin.bossMusicRoomX = actor.ParentRoom.area.basePosition.x;
                    plugin.bossMusicRoomY = actor.ParentRoom.area.basePosition.y;
                }
            }
            plugin.bossMusicStarts++;
            plugin.bossMusicNextSendAt = 0f;   // publish immediately on the next tick
            plugin.LogBoth("boss music host selected track=" + bossMusicString
                + " owner=" + plugin.bossMusicOwnerId + " starts=" + plugin.bossMusicStarts);
        }

        public static void BossMusicEndedPostfix(DungeonFloorMusicController __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || plugin.bossMusicApplying || plugin.IsClient) return;
            if (!plugin.bossMusicPlaying) return;
            // Native EndBossMusic sets m_isVictoryState; EndBossMusicNoVictory does not. Read the
            // native flag rather than adding a second hook, so both stop variants stay distinct.
            plugin.bossMusicVictoryEnding = __instance != null && (bool)BossMusicVictoryStateField
                .GetValue(__instance);
            plugin.bossMusicPlaying = false;
            plugin.bossMusicTrack = "";
            plugin.bossMusicStops++;
            plugin.bossMusicNextSendAt = 0f;
            plugin.LogBoth("boss music host ended stops=" + plugin.bossMusicStops);
        }

        // The native method posts a fixed track on GameManager's own object; the plugin only publishes
        // that fact. The flag (not the literal name) is on the wire so the two ends cannot drift if the
        // game ever changes which event this method posts.
        public static void BossMusicDragunTwoPostfix(DungeonFloorMusicController __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || plugin.bossMusicApplying || plugin.IsClient) return;
            plugin.bossMusicTrack = DragunTwoTrack;
            plugin.bossMusicPlaying = true;
            plugin.bossMusicDragunTwo = true;
            plugin.bossMusicStarts++;
            plugin.bossMusicNextSendAt = 0f;
            plugin.LogBoth("boss music host direct switch=DragunTwo track=" + DragunTwoTrack
                + " starts=" + plugin.bossMusicStarts);
        }

        private void TickBossMusic()
        {
            if (IsClient) { TickClientBossMusic(); return; }
            if (!bossMusicPlaying && bossMusicSequence == 0 && bossMusicStarts == 0) return;
            float now = Time.unscaledTime;
            if (now < bossMusicNextSendAt) return;
            // Current state, re-published: late joiners and dropped datagrams converge on the same
            // track without replaying old start events.
            bossMusicNextSendAt = now + (bossMusicPlaying ? 0.5f : 2f);
            if (++bossMusicSequence == 0) bossMusicSequence++;
            byte[] packet = BossMusicWire.Build(bossMusicPlaying ? BossMusicWire.Playing : BossMusicWire.Stopped,
                bossMusicSequence, (ushort)Math.Max(0, Math.Min(65535, bossMusicOwnerId)),
                bossMusicRoomX, bossMusicRoomY, bossMusicTrack, ProtocolRevision, bossMusicVictoryEnding,
                bossMusicPlaying && bossMusicDragunTwo);
            if (packet != null && BossMusicWire.Valid(packet, ProtocolRevision))
            {
                bool sent = BroadcastWorldPacket(packet);
                // R38/R39: the client only ever applied the stop. Log both sides instead of guessing
                // whether the start frame was never sent, dropped by a scope gate, or superseded.
                if (bossMusicPlaying || sent || bossMusicSendLogCount < 8)
                {
                    bossMusicSendLogCount++;
                    LogBoth("boss music host send state=" + (bossMusicPlaying ? "play" : "stop")
                        + " track=" + bossMusicTrack + " seq=" + bossMusicSequence
                        + " sent=" + sent + " floor=" + (IsClient ? myFloor : hostFloorCounter)
                        + " sessionStarted=" + sessionStarted);
                }
            }
            else LogBoth("boss music host send refused: packet invalid or name too long track=" + bossMusicTrack);
        }

        private void HandleBossMusic(byte[] packet)
        {
            if (!IsClient) return;
            uint sequence = BitConverter.ToUInt32(packet, 8);
            // Sequence only increases when the host publishes, so an out-of-order or replayed frame
            // must not roll the client back to an older track. Comparison is wrap-aware.
            if (bossMusicAppliedSequence != 0
                && (int)(sequence - bossMusicAppliedSequence) <= 0) return;
            bossMusicAppliedSequence = sequence;
            clientBossMusicTrack = BossMusicWire.ReadName(packet);
            clientBossMusicPlaying = packet[5] == BossMusicWire.Playing;
            clientBossMusicOwnerId = BitConverter.ToUInt16(packet, 12);
            clientBossMusicVictoryEnding = (packet[6] & BossMusicWire.FlagVictory) != 0;
            clientBossMusicDragunTwo = (packet[6] & BossMusicWire.FlagDragunTwo) != 0;
            bossMusicClientPending = true;
            LogBoth("boss music client frame state=" + (clientBossMusicPlaying ? "play" : "stop")
                + " track=" + clientBossMusicTrack + " seq=" + sequence + " owner=" + clientBossMusicOwnerId);
        }

        private void TickClientBossMusic()
        {
            if (!bossMusicClientPending || !sessionStarted) return;
            GameManager gm = GameManager.Instance;
            if (gm == null || gm.DungeonMusicController == null || gm.IsLoadingLevel) return;
            bossMusicClientPending = false;
            // Applying is idempotent. R38 replayed the stopped state every 2 s and called
            // EndBossMusicNoVictory each time, re-posting music the host never asked for. Only a real
            // state change may call into the native controller.
            bool unchanged = clientBossMusicPlaying == clientBossMusicAppliedPlaying
                && string.Equals(clientBossMusicTrack, clientBossMusicAppliedTrack, StringComparison.Ordinal)
                && clientBossMusicVictoryEnding == clientBossMusicAppliedVictoryEnding
                && clientBossMusicDragunTwo == bossMusicAppliedDragunTwo
                && clientBossMusicHasApplied;
            if (unchanged) return;
            bossMusicApplying = true;
            try
            {
                if (clientBossMusicPlaying && !string.IsNullOrEmpty(clientBossMusicTrack))
                {
                    AIActor emitter = null;
                    EnemyState state;
                    if (clientBossMusicOwnerId != 0 && enemyStates.TryGetValue(clientBossMusicOwnerId, out state))
                        emitter = state != null ? state.actor : null;
                    // Call the same native method the host used: it performs Stop_MUS_All, posts the
                    // track and sets m_overrideMusic so room music cannot immediately overwrite it.
                    // #318: a direct native switch posts on GameManager's own object and resets its
                    // cooldown; replaying it as SwitchToBossMusic would use a different emitter and
                    // leave the cooldown armed.
                    if (clientBossMusicDragunTwo) gm.DungeonMusicController.SwitchToDragunTwo();
                    else
                        gm.DungeonMusicController.SwitchToBossMusic(clientBossMusicTrack,
                            emitter != null ? emitter.gameObject : gameObject);
                    bossMusicClientApplies++;
                    // A 2D boss theme does not need a positional emitter, and the replica may not be
                    // registered yet when the first frame arrives. Record which emitter was used so a
                    // fallback is visible in the evidence instead of being mistaken for a lost frame.
                    LogBoth("boss music client apply track=" + clientBossMusicTrack
                        + " direct=" + clientBossMusicDragunTwo
                        + " applies=" + bossMusicClientApplies
                        + " emitter=" + (emitter != null ? emitter.gameObject.name : "plugin-fallback")
                        + " owner=" + clientBossMusicOwnerId);
                }
                else if (!clientBossMusicPlaying)
                {
                    if (clientBossMusicVictoryEnding) gm.DungeonMusicController.EndBossMusic();
                    else gm.DungeonMusicController.EndBossMusicNoVictory();
                    LogBoth("boss music client stopped by host state victory=" + clientBossMusicVictoryEnding);
                }
                clientBossMusicAppliedPlaying = clientBossMusicPlaying;
                clientBossMusicAppliedTrack = clientBossMusicTrack;
                clientBossMusicAppliedVictoryEnding = clientBossMusicVictoryEnding;
                bossMusicAppliedDragunTwo = clientBossMusicDragunTwo;
                clientBossMusicHasApplied = true;
            }
            catch (Exception error) { LogBoth("boss music client apply failed: " + error.Message); }
            finally
            {
                bossMusicApplying = false;
            }
        }

        private void ClearBossMusicState()
        {
            bossMusicTrack = "";
            bossMusicPlaying = false;
            bossMusicOwnerId = 0;
            bossMusicRoomX = bossMusicRoomY = 0;
            bossMusicSequence = 0;
            bossMusicNextSendAt = 0f;
            bossMusicStarts = bossMusicStops = 0;
            bossMusicVictoryEnding = false;
            bossMusicDragunTwo = false;
            clientBossMusicVictoryEnding = false;
            clientBossMusicDragunTwo = false;
            bossMusicAppliedDragunTwo = false;
            bossMusicAppliedSequence = 0;
            clientBossMusicTrack = "";
            clientBossMusicPlaying = false;
            clientBossMusicOwnerId = 0;
            clientBossMusicAppliedPlaying = false;
            clientBossMusicAppliedTrack = "";
            clientBossMusicAppliedVictoryEnding = false;
            clientBossMusicHasApplied = false;
            bossMusicClientPending = false;
        }
    }
}
