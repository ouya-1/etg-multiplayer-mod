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
        // 原生绕过 SwitchToBossMusic 直接 PostEvent 的枪巫阶段/过渡曲与时间幕帘曲。
        private const string LichTransitionTrack = "Play_MUS_Lich_Transition_01";
        private const string LichPhaseTwoTrack = "Play_MUS_lich_phase_02";
        private const string LichTransitionTwoTrack = "Play_MUS_Lich_Transition_02";
        private const string LichPhaseThreeTrack = "Play_MUS_Lich_Phase_03";
        private const string EndTimesTrack = "Play_MUS_Space_Intro_01";
        private static FieldInfo bossMusicDoubleLichField;
        private static PropertyInfo bossMusicIsDoubleFinalDeathProp;
        private sealed class BossMusicState
        {
            public bool bossMusicHooksReady;
            public uint bossMusicAppliedSequence;
            public bool bossMusicClientPending;
            // Owner id carried by the last received frame; the client needs it to place the emitter.
            public int clientBossMusicOwnerId;
            public int bossMusicSendLogCount;
            public bool clientBossMusicVictoryEnding;
            public bool clientBossMusicAppliedPlaying;
            public string clientBossMusicAppliedTrack = "";
            public bool clientBossMusicAppliedVictoryEnding;
            public int clientBossMusicAppliedOwnerId;
            public GameObject clientBossMusicAppliedEmitter;
            public int clientBossMusicSilentRetries;
            public int clientBossMusicRoomX, clientBossMusicRoomY;
            public IntVector2 clientBossMusicLastRoomBase;
            public bool clientBossMusicHasLastRoom;
            // #20261210-r2 #09: tracks when client boss music mirror yielded DungeonMusicController
            // ownership to an active local parallel Punchout match so neither play nor stop branches
            // interfere with Punchout's own phase music or Teardown.
            public bool clientBossMusicYieldedToPunchout;
            public GameObject bossMusicFallbackEmitter;
        }

        private readonly BossMusicState bossMusicState = new BossMusicState();
        private string bossMusicTrack = "";
        private bool bossMusicPlaying;
        private int bossMusicOwnerId;
        private int bossMusicRoomX, bossMusicRoomY;
        private uint bossMusicSequence;
        private float bossMusicNextSendAt;
        private string clientBossMusicTrack = "";
        private bool clientBossMusicPlaying;
        private bool bossMusicApplying;
        private int bossMusicStarts, bossMusicStops, bossMusicClientApplies;
        private bool bossMusicVictoryEnding;
        // #318/g2-direct-audio：这一帧"播放"是不是一次原生直接切曲（Dragun 二阶段），而不是普通曲目名。
        private bool bossMusicDragunTwo;
        private bool clientBossMusicDragunTwo;
        // 客机侧上一次应用的是不是直接切曲，与曲目名一起参与幂等判据。
        private bool bossMusicAppliedDragunTwo;
        private bool clientBossMusicHasApplied;
        private bool hostLocalBossMusicActive;
        private int hostLocalBossMusicRoomX, hostLocalBossMusicRoomY;
        private int hostLocalBossMusicOwnerId;
        private string hostLocalBossMusicTrack = "";

        internal enum ParallelPunchoutMusicAction
        {
            Normal,
            YieldControl,
            ResumeActiveTrack,
            AbsorbStoppedAfterYield
        }

        internal static ParallelPunchoutMusicAction EvaluateParallelPunchoutMusicControl(
            bool parallelPunchoutActive, bool previouslyYielded, bool hostReportsPlaying)
        {
            if (parallelPunchoutActive) return ParallelPunchoutMusicAction.YieldControl;
            if (!previouslyYielded) return ParallelPunchoutMusicAction.Normal;
            return hostReportsPlaying
                ? ParallelPunchoutMusicAction.ResumeActiveTrack
                : ParallelPunchoutMusicAction.AbsorbStoppedAfterYield;
        }

        private void InstallBossMusicHooks(Harmony harmony)
        {
            bossMusicState.bossMusicHooksReady = false;
            try
            {
                Type hooks = typeof(EtgMultiplayerPlugin);
                harmony.Patch(AccessTools.Method(typeof(DungeonFloorMusicController), "SwitchToBossMusic",
                        new Type[] { typeof(string), typeof(GameObject) }),
                    prefix: new HarmonyMethod(hooks.GetMethod("BossMusicSwitchPrefix")),
                    postfix: new HarmonyMethod(hooks.GetMethod("BossMusicSwitchedPostfix")));
                harmony.Patch(AccessTools.Method(typeof(DungeonFloorMusicController), "EndBossMusic", new Type[0]),
                    prefix: new HarmonyMethod(hooks.GetMethod("BossMusicEndPrefix")),
                    postfix: new HarmonyMethod(hooks.GetMethod("BossMusicEndedPostfix")));
                harmony.Patch(AccessTools.Method(typeof(DungeonFloorMusicController), "EndBossMusicNoVictory", new Type[0]),
                    prefix: new HarmonyMethod(hooks.GetMethod("BossMusicEndPrefix")),
                    postfix: new HarmonyMethod(hooks.GetMethod("BossMusicEndedPostfix")));
                // #318/g2-direct-audio：Dragun 换阶段时原生绕开 SwitchToBossMusic 直接切曲
                //（decompiled/DraGunController.cs:440/503），没有这一处钩子，主机切了、客机还停在前一首。
                harmony.Patch(AccessTools.Method(typeof(DungeonFloorMusicController), "SwitchToDragunTwo", new Type[0]),
                    postfix: new HarmonyMethod(hooks.GetMethod("BossMusicDragunTwoPostfix")));
                MethodInfo endTimes = AccessTools.Method(typeof(DungeonFloorMusicController), "SwitchToEndTimesMusic", new Type[0]);
                if (endTimes != null)
                    harmony.Patch(endTimes, postfix: new HarmonyMethod(hooks.GetMethod("BossMusicEndTimesPostfix")));
                // 枪巫三阶段原生直接 AkSoundEngine.PostEvent 绕开 SwitchToBossMusic：统一收口到 0xCF，
                // 避免客机漏播过渡曲、或一阶段旧发声体死亡后重放一阶段曲目掐掉二/三阶段 BGM。
                PatchOptionalBossMusicHook(harmony, "LichDeathController", "OnBossDeath", "BossMusicLichTransitionPostfix");
                PatchOptionalBossMusicHook(harmony, "MegalichIntroDoer", "EndIntro", "BossMusicMegalichPostfix");
                PatchOptionalBossMusicHook(harmony, "MegalichDeathController", "OnBossDeath", "BossMusicMegalichTransitionPostfix");
                PatchOptionalBossMusicHook(harmony, "InfinilichIntroDoer", "EndIntro", "BossMusicInfinilichPostfix");
                Type lichIntroType = AccessTools.TypeByName("LichIntroDoer");
                if (lichIntroType != null) bossMusicDoubleLichField = AccessTools.Field(lichIntroType, "DoubleLich");
                Type lichDeathType = AccessTools.TypeByName("LichDeathController");
                if (lichDeathType != null) bossMusicIsDoubleFinalDeathProp = AccessTools.Property(lichDeathType, "IsDoubleFinalDeath");
                bossMusicState.bossMusicHooksReady = true;
                LogBoth("Boss music authority hooks installed (host selects, client mirrors current state).");
            }
            catch (Exception error) { LogBoth("Boss music hooks unavailable: " + error.Message); }
        }

        private static void PatchOptionalBossMusicHook(Harmony harmony, string typeName, string methodName, string postfixName)
        {
            Type targetType = AccessTools.TypeByName(typeName);
            if (targetType == null) return;
            MethodInfo target = AccessTools.Method(targetType, methodName);
            MethodInfo postfix = typeof(EtgMultiplayerPlugin).GetMethod(postfixName);
            if (target != null && postfix != null)
                harmony.Patch(target, postfix: new HarmonyMethod(postfix));
        }

        private void PublishHostBossMusic(string bossMusicString, GameObject source)
        {
            if (!sessionStarted || bossMusicApplying || IsClient) return;
            if (IsParallelPunchoutActive()) return;
            if (string.IsNullOrEmpty(bossMusicString)) return;
            bossMusicTrack = bossMusicString;
            bossMusicPlaying = true;
            // A normal intro switch supersedes any earlier direct switch.
            bossMusicDragunTwo = false;
            bossMusicOwnerId = 0;
            bossMusicRoomX = bossMusicRoomY = 0;
            AIActor actor = source == null ? null : source.GetComponent<AIActor>();
            if (actor != null)
            {
                foreach (System.Collections.Generic.KeyValuePair<int, EnemyState> entry in enemyStates)
                    if (entry.Value != null && entry.Value.actor == actor) { bossMusicOwnerId = entry.Key; break; }
                if (actor.ParentRoom != null)
                {
                    bossMusicRoomX = actor.ParentRoom.area.basePosition.x;
                    bossMusicRoomY = actor.ParentRoom.area.basePosition.y;
                }
            }
            bossMusicStarts++;
            bossMusicNextSendAt = 0f;   // publish immediately on the next tick
            LogBoth("boss music host selected track=" + bossMusicString
                + " owner=" + bossMusicOwnerId + " starts=" + bossMusicStarts);
        }

        // Runs on BOTH ends for the native call itself. Only the host publishes; the client's own
        // mirror call would otherwise re-enter this postfix, so applying is explicitly guarded.
        public static bool BossMusicSwitchPrefix(string bossMusicString, GameObject source)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || plugin.bossMusicApplying || plugin.IsClient || !plugin.hosting)
                return true;
            if (plugin.IsParallelPunchoutActive()) return true;
            if (plugin.headlessIntroDepth > 0)
            {
                plugin.PublishHostBossMusic(bossMusicString, source);
                return false;
            }
            AIActor actor = source != null ? (source.GetComponent<AIActor>() ?? source.GetComponentInParent<AIActor>()) : null;
            if (actor != null && actor.ParentRoom != null && !plugin.IsHostPhysicallyInRoom(actor.ParentRoom))
            {
                plugin.PublishHostBossMusic(bossMusicString, source);
                return false;
            }
            return true;
        }

        public static bool BossMusicEndPrefix(DungeonFloorMusicController __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || plugin.bossMusicApplying || plugin.IsClient || !plugin.hosting)
                return true;
            if (plugin.IsParallelPunchoutActive()) return true;
            if (!plugin.hostLocalBossMusicActive && plugin.bossMusicPlaying)
            {
                // Host never played this boss track locally (silent remote boss); publish stop without
                // disrupting host's own floor music.
                plugin.bossMusicVictoryEnding = false;
                plugin.bossMusicPlaying = false;
                plugin.bossMusicTrack = "";
                plugin.bossMusicStops++;
                plugin.bossMusicNextSendAt = 0f;
                plugin.LogBoth("boss music host silent-ended stops=" + plugin.bossMusicStops);
                return false;
            }
            return true;
        }

        private void PublishHostBossMusicSilent(GenericIntroDoer intro, Dungeonator.RoomHandler room)
        {
            if (!sessionStarted || IsClient || !hosting || intro == null) return;
            string track = !string.IsNullOrEmpty(intro.BossMusicEvent) ? intro.BossMusicEvent : "Play_MUS_Boss_Theme_01";
            GameObject source = intro.aiActor != null ? intro.aiActor.gameObject : intro.gameObject;
            PublishHostBossMusic(track, source);
            if (room != null && room.area != null && bossMusicRoomX == 0 && bossMusicRoomY == 0)
            {
                bossMusicRoomX = room.area.basePosition.x;
                bossMusicRoomY = room.area.basePosition.y;
            }
        }

        public static void BossMusicSwitchedPostfix(string bossMusicString, GameObject source)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null) return;
            plugin.PublishHostBossMusic(bossMusicString, source);
            if (plugin.hosting && !plugin.IsClient && plugin.sessionStarted && !plugin.bossMusicApplying
                && !plugin.IsParallelPunchoutActive())
            {
                plugin.hostLocalBossMusicActive = true;
                plugin.hostLocalBossMusicRoomX = plugin.bossMusicRoomX;
                plugin.hostLocalBossMusicRoomY = plugin.bossMusicRoomY;
                plugin.hostLocalBossMusicOwnerId = plugin.bossMusicOwnerId;
                plugin.hostLocalBossMusicTrack = plugin.bossMusicTrack;
            }
        }

        public static void BossMusicLichTransitionPostfix(object __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || plugin.bossMusicApplying || plugin.IsClient) return;
            try
            {
                bool doubleLich = bossMusicDoubleLichField != null && (bool)bossMusicDoubleLichField.GetValue(null);
                if (doubleLich && __instance != null && bossMusicIsDoubleFinalDeathProp != null
                    && !(bool)bossMusicIsDoubleFinalDeathProp.GetValue(__instance, null))
                    return;
            }
            catch { }
            plugin.PublishHostBossMusic(LichTransitionTrack, null);
        }

        public static void BossMusicMegalichPostfix(MonoBehaviour __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null)
                plugin.PublishHostBossMusic(LichPhaseTwoTrack, __instance != null ? __instance.gameObject : null);
        }

        public static void BossMusicMegalichTransitionPostfix()
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null) plugin.PublishHostBossMusic(LichTransitionTwoTrack, null);
        }

        public static void BossMusicInfinilichPostfix(MonoBehaviour __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null)
                plugin.PublishHostBossMusic(LichPhaseThreeTrack, __instance != null ? __instance.gameObject : null);
        }

        public static void BossMusicEndTimesPostfix(DungeonFloorMusicController __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null) plugin.PublishHostBossMusic(EndTimesTrack, null);
        }

        public static void BossMusicEndedPostfix(DungeonFloorMusicController __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || plugin.bossMusicApplying || plugin.IsClient) return;
            if (plugin.IsParallelPunchoutActive()) return;
            if (!plugin.bossMusicPlaying) return;
            // Native EndBossMusic sets m_isVictoryState; EndBossMusicNoVictory does not. Read the
            // native flag rather than adding a second hook, so both stop variants stay distinct.
            plugin.bossMusicVictoryEnding = __instance != null && (bool)BossMusicVictoryStateField
                .GetValue(__instance);
            plugin.bossMusicPlaying = false;
            plugin.bossMusicTrack = "";
            plugin.hostLocalBossMusicActive = false;
            plugin.hostLocalBossMusicTrack = "";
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
            if (plugin == null || !plugin.sessionStarted || plugin.bossMusicApplying || plugin.IsClient) return;
            if (plugin.IsParallelPunchoutActive()) return;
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
                if (verboseLogs && (bossMusicPlaying || sent || bossMusicState.bossMusicSendLogCount < 8))
                {
                    bossMusicState.bossMusicSendLogCount++;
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
            if (bossMusicState.bossMusicAppliedSequence != 0
                && (int)(sequence - bossMusicState.bossMusicAppliedSequence) <= 0) return;
            bossMusicState.bossMusicAppliedSequence = sequence;
            clientBossMusicTrack = BossMusicWire.ReadName(packet);
            clientBossMusicPlaying = packet[5] == BossMusicWire.Playing;
            bossMusicState.clientBossMusicOwnerId = BitConverter.ToUInt16(packet, 12);
            bossMusicState.clientBossMusicRoomX = BitConverter.ToInt32(packet, 16);
            bossMusicState.clientBossMusicRoomY = BitConverter.ToInt32(packet, 20);
            bossMusicState.clientBossMusicVictoryEnding = (packet[6] & BossMusicWire.FlagVictory) != 0;
            clientBossMusicDragunTwo = (packet[6] & BossMusicWire.FlagDragunTwo) != 0;
            bossMusicState.bossMusicClientPending = true;
            if (verboseLogs)
                LogBoth("boss music client frame state=" + (clientBossMusicPlaying ? "play" : "stop")
                    + " track=" + clientBossMusicTrack + " seq=" + sequence + " owner=" + bossMusicState.clientBossMusicOwnerId);
        }

        private bool IsClientEligibleForBossMusic(GameManager gm)
        {
            if (!clientBossMusicPlaying) return false;
            if (clientBossMusicDragunTwo) return true;
            if (string.Equals(clientBossMusicTrack, EndTimesTrack, StringComparison.Ordinal)) return true;
            if (bossMusicState.clientBossMusicRoomX == 0 && bossMusicState.clientBossMusicRoomY == 0) return true;
            PlayerController local = gm != null ? gm.PrimaryPlayer : null;
            Dungeonator.RoomHandler curRoom = local != null ? local.CurrentRoom : null;
            if (curRoom == null || curRoom.area == null) return false;
            return curRoom.area.basePosition.x == bossMusicState.clientBossMusicRoomX
                && curRoom.area.basePosition.y == bossMusicState.clientBossMusicRoomY;
        }

        private void TickClientBossMusic()
        {
            if (!sessionStarted) return;
            GameManager gm = GameManager.Instance;
            if (gm == null || gm.DungeonMusicController == null || gm.IsLoadingLevel) return;
            ParallelPunchoutMusicAction punchoutAction = EvaluateParallelPunchoutMusicControl(
                IsParallelPunchoutActive(), bossMusicState.clientBossMusicYieldedToPunchout, clientBossMusicPlaying);
            if (punchoutAction == ParallelPunchoutMusicAction.YieldControl)
            {
                // Local parallel Punchout owns DungeonMusicController exclusively: yield without
                // entering either the play or stop (EndBossMusic/EndBossMusicNoVictory) branch.
                if (!bossMusicState.clientBossMusicYieldedToPunchout)
                {
                    if (bossMusicState.clientBossMusicAppliedEmitter != null && bossMusicState.clientBossMusicAppliedEmitter != gm.gameObject)
                        StopBossMusicEmitter(bossMusicState.clientBossMusicAppliedEmitter);
                    bossMusicState.clientBossMusicYieldedToPunchout = true;
                    bossMusicState.clientBossMusicAppliedPlaying = false;
                    bossMusicState.clientBossMusicAppliedTrack = "";
                    bossMusicState.clientBossMusicAppliedVictoryEnding = false;
                    bossMusicAppliedDragunTwo = false;
                    bossMusicState.clientBossMusicAppliedOwnerId = 0;
                    bossMusicState.clientBossMusicAppliedEmitter = null;
                    bossMusicState.clientBossMusicSilentRetries = 0;
                }
                return;
            }
            if (punchoutAction == ParallelPunchoutMusicAction.ResumeActiveTrack)
            {
                bossMusicState.clientBossMusicYieldedToPunchout = false;
                bossMusicState.bossMusicClientPending = true;
            }
            else if (punchoutAction == ParallelPunchoutMusicAction.AbsorbStoppedAfterYield)
            {
                bossMusicState.clientBossMusicYieldedToPunchout = false;
                bossMusicState.clientBossMusicAppliedPlaying = false;
                bossMusicState.clientBossMusicAppliedTrack = "";
                bossMusicState.clientBossMusicAppliedVictoryEnding = !clientBossMusicPlaying && bossMusicState.clientBossMusicVictoryEnding;
                clientBossMusicHasApplied = true;
                bossMusicState.bossMusicClientPending = false;
            }
            PlayerController localPlayer = gm.PrimaryPlayer;
            Dungeonator.RoomHandler curRoom = localPlayer != null ? localPlayer.CurrentRoom : null;
            if (curRoom != null && curRoom.area != null)
            {
                IntVector2 curBase = curRoom.area.basePosition;
                if (!bossMusicState.clientBossMusicHasLastRoom || curBase != bossMusicState.clientBossMusicLastRoomBase)
                {
                    bossMusicState.clientBossMusicHasLastRoom = true;
                    bossMusicState.clientBossMusicLastRoomBase = curBase;
                    if (clientBossMusicPlaying || bossMusicState.clientBossMusicAppliedPlaying)
                        bossMusicState.bossMusicClientPending = true;
                }
            }
            if (!bossMusicState.bossMusicClientPending) return;
            bossMusicState.bossMusicClientPending = false;
            bool effectivePlaying = IsClientEligibleForBossMusic(gm);
            // Applying is idempotent. R38 replayed the stopped state every 2 s and called
            // EndBossMusicNoVictory each time, re-posting music the host never asked for. Only a real
            // state change (or boss emitter replacement/destruction such as Advanced Dragun ConvertToGold
            // replacing old DraGun with a new replica carrying the same track name) may call into the
            // native controller.
            bool isEndTimes = effectivePlaying && !clientBossMusicDragunTwo
                && string.Equals(clientBossMusicTrack, EndTimesTrack, StringComparison.Ordinal);
            bool directSwitch = effectivePlaying && (clientBossMusicDragunTwo || isEndTimes);
            bool ownerChanged = effectivePlaying && !directSwitch
                && bossMusicState.clientBossMusicOwnerId != bossMusicState.clientBossMusicAppliedOwnerId;
            bool emitterDead = effectivePlaying && !directSwitch
                && bossMusicState.clientBossMusicAppliedEmitter == null;
            bool stateChanged = effectivePlaying != bossMusicState.clientBossMusicAppliedPlaying
                || (effectivePlaying && !string.Equals(clientBossMusicTrack, bossMusicState.clientBossMusicAppliedTrack, StringComparison.Ordinal))
                || (!effectivePlaying && bossMusicState.clientBossMusicVictoryEnding != bossMusicState.clientBossMusicAppliedVictoryEnding)
                || (effectivePlaying && clientBossMusicDragunTwo != bossMusicAppliedDragunTwo)
                || ownerChanged
                || emitterDead
                || !clientBossMusicHasApplied;
            // Wwise Stop_MUS_All fades out Dragun_01 over ~1.0s while Limit-Instances=1 discards
            // overlapping same-track starts; allow up to 6 heartbeat retries (~3.0s) so playback
            // recovers as soon as the fade-out completes. Also covers DragunTwo on GameManager.
            GameObject silentCheckTarget = directSwitch
                ? gm.gameObject
                : bossMusicState.clientBossMusicAppliedEmitter;
            bool emitterSilent = !stateChanged && effectivePlaying
                && bossMusicState.clientBossMusicSilentRetries < 6
                && IsBossMusicEmitterSilent(silentCheckTarget);
            if (!stateChanged && !emitterSilent) return;
            bossMusicApplying = true;
            try
            {
                GameObject previousEmitter = bossMusicState.clientBossMusicAppliedEmitter;
                GameObject appliedEmitter = null;
                int appliedOwnerId = 0;
                if (effectivePlaying && !string.IsNullOrEmpty(clientBossMusicTrack))
                {
                    string emitterName;
                    if (clientBossMusicDragunTwo)
                    {
                        // The native direct switch posts both events on GameManager, not the owner replica.
                        if (previousEmitter != null) StopBossMusicEmitter(previousEmitter);
                        gm.DungeonMusicController.SwitchToDragunTwo();
                        appliedEmitter = gm.gameObject;
                        emitterName = "GameManager";
                    }
                    else if (isEndTimes)
                    {
                        if (previousEmitter != null) StopBossMusicEmitter(previousEmitter);
                        gm.DungeonMusicController.SwitchToEndTimesMusic();
                        appliedEmitter = gm.gameObject;
                        emitterName = "GameManager";
                    }
                    else
                    {
                        AIActor emitter = null;
                        EnemyState state;
                        if (!emitterSilent && bossMusicState.clientBossMusicOwnerId != 0
                            && enemyStates.TryGetValue(bossMusicState.clientBossMusicOwnerId, out state))
                            emitter = state != null ? state.actor : null;
                        GameObject target = emitterSilent
                            ? gm.gameObject
                            : (emitter != null ? emitter.gameObject : EnsureBossMusicFallbackEmitter());
                        // When a multi-phase boss replaces its body in the same frame (e.g. Advanced Dragun
                        // ConvertToGold), stop the previous emitter immediately so Wwise does not discard
                        // the new same-track instance while the old emitter is still fading out / awaiting Destroy.
                        // If a replica emitter still drops Wwise playback to silent (count=0), retry on
                        // GameManager.gameObject (native floor/Dragun2 music emitter).
                        if (previousEmitter != null && previousEmitter != target)
                            StopBossMusicEmitter(previousEmitter);
                        gm.DungeonMusicController.SwitchToBossMusic(clientBossMusicTrack, target);
                        appliedEmitter = target;
                        appliedOwnerId = bossMusicState.clientBossMusicOwnerId;
                        emitterName = emitterSilent
                            ? "GameManager-fallback"
                            : (emitter != null ? emitter.gameObject.name : "plugin-fallback");
                    }
                    bossMusicClientApplies++;
                    LogBoth("boss music client apply track=" + clientBossMusicTrack
                        + " direct=" + clientBossMusicDragunTwo
                        + " applies=" + bossMusicClientApplies
                        + " emitter=" + emitterName
                        + " owner=" + bossMusicState.clientBossMusicOwnerId
                        + (emitterSilent ? " silentRetry=" + (bossMusicState.clientBossMusicSilentRetries + 1) : ""));
                }
                else if (!effectivePlaying)
                {
                    if (previousEmitter != null) StopBossMusicEmitter(previousEmitter);
                    bool victory = !clientBossMusicPlaying && bossMusicState.clientBossMusicVictoryEnding
                        && !clientEndingAnthemPlayed && !TimeTubeCreditsController.IsTimeTubing;
                    if (victory)
                        gm.DungeonMusicController.EndBossMusic();
                    else if (bossMusicState.clientBossMusicAppliedPlaying || !clientBossMusicHasApplied)
                        gm.DungeonMusicController.EndBossMusicNoVictory();
                    LogBoth("boss music client stopped effective=0 hostPlaying=" + (clientBossMusicPlaying ? 1 : 0)
                        + " victory=" + victory);
                }
                bossMusicState.clientBossMusicAppliedPlaying = effectivePlaying;
                bossMusicState.clientBossMusicAppliedTrack = effectivePlaying ? clientBossMusicTrack : "";
                bossMusicState.clientBossMusicAppliedVictoryEnding = !effectivePlaying && !clientBossMusicPlaying && bossMusicState.clientBossMusicVictoryEnding;
                bossMusicAppliedDragunTwo = effectivePlaying && clientBossMusicDragunTwo;
                bossMusicState.clientBossMusicAppliedOwnerId = appliedOwnerId;
                bossMusicState.clientBossMusicAppliedEmitter = appliedEmitter;
                bossMusicState.clientBossMusicSilentRetries = emitterSilent ? bossMusicState.clientBossMusicSilentRetries + 1 : 0;
                clientBossMusicHasApplied = true;
            }
            catch (Exception error) { LogBoth("boss music client apply failed: " + error.Message); }
            finally
            {
                bossMusicApplying = false;
            }
        }

        private static void StopBossMusicEmitter(GameObject emitter)
        {
            if (emitter == null) return;
            try
            {
                if (!AkSoundEngine.IsInitialized()) return;
                if (GameManager.HasInstance && GameManager.Instance != null
                    && emitter == GameManager.Instance.gameObject)
                {
                    AkSoundEngine.PostEvent("Stop_MUS_All", emitter);
                    return;
                }
                AkSoundEngine.StopAll(emitter);
            }
            catch { }
        }
        private static readonly uint[] bossMusicPlayingIdScratch = new uint[8];

        private GameObject EnsureBossMusicFallbackEmitter()
        {
            if (bossMusicState.bossMusicFallbackEmitter == null)
            {
                bossMusicState.bossMusicFallbackEmitter = new GameObject("EtgmBossMusicEmitter");
                bossMusicState.bossMusicFallbackEmitter.transform.SetParent(transform, false);
            }
            return bossMusicState.bossMusicFallbackEmitter;
        }

        private static bool IsBossMusicEmitterSilent(GameObject emitter)
        {
            if (emitter == null) return true;
            try
            {
                if (!AkSoundEngine.IsInitialized()) return false;
                uint count = (uint)bossMusicPlayingIdScratch.Length;
                AKRESULT res = AkSoundEngine.GetPlayingIDsFromGameObject(emitter, ref count, bossMusicPlayingIdScratch);
                return res == AKRESULT.AK_Success && count == 0;
            }
            catch { return false; }
        }

        private void ClearBossMusicState()
        {
            bool punchoutActive = IsParallelPunchoutActive();
            if (bossMusicState.clientBossMusicAppliedEmitter != null)
            {
                bool isGameManagerEmitter = GameManager.HasInstance && GameManager.Instance != null
                    && bossMusicState.clientBossMusicAppliedEmitter == GameManager.Instance.gameObject;
                if (!punchoutActive || !isGameManagerEmitter)
                    StopBossMusicEmitter(bossMusicState.clientBossMusicAppliedEmitter);
            }
            if ((bossMusicState.clientBossMusicAppliedPlaying || bossMusicPlaying)
                && !punchoutActive
                && GameManager.HasInstance && GameManager.Instance != null
                && GameManager.Instance.DungeonMusicController != null)
            {
                bossMusicApplying = true;
                try { GameManager.Instance.DungeonMusicController.EndBossMusicNoVictory(); }
                catch { }
                finally { bossMusicApplying = false; }
            }
            bossMusicState.clientBossMusicYieldedToPunchout = false;
            bossMusicTrack = "";
            bossMusicPlaying = false;
            bossMusicOwnerId = 0;
            bossMusicRoomX = bossMusicRoomY = 0;
            bossMusicSequence = 0;
            bossMusicNextSendAt = 0f;
            bossMusicStarts = bossMusicStops = 0;
            bossMusicVictoryEnding = false;
            bossMusicDragunTwo = false;
            bossMusicState.clientBossMusicVictoryEnding = false;
            clientBossMusicDragunTwo = false;
            bossMusicAppliedDragunTwo = false;
            bossMusicState.bossMusicAppliedSequence = 0;
            clientBossMusicTrack = "";
            clientBossMusicPlaying = false;
            bossMusicState.clientBossMusicOwnerId = 0;
            bossMusicState.clientBossMusicAppliedPlaying = false;
            bossMusicState.clientBossMusicAppliedTrack = "";
            bossMusicState.clientBossMusicAppliedVictoryEnding = false;
            bossMusicState.clientBossMusicAppliedOwnerId = 0;
            bossMusicState.clientBossMusicAppliedEmitter = null;
            bossMusicState.clientBossMusicSilentRetries = 0;
            clientBossMusicHasApplied = false;
            bossMusicState.clientBossMusicRoomX = bossMusicState.clientBossMusicRoomY = 0;
            bossMusicState.clientBossMusicHasLastRoom = false;
            hostLocalBossMusicActive = false;
            hostLocalBossMusicRoomX = hostLocalBossMusicRoomY = 0;
            hostLocalBossMusicOwnerId = 0;
            hostLocalBossMusicTrack = "";
            bossMusicState.bossMusicClientPending = false;
        }
    }
}
