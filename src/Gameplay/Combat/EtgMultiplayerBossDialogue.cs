using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        // #94：鼠王入场对白的客机重放。
        //
        // 原生文本**读不到**：`TextBoxManager` 把 `extantTextBoxMap` 存成私有
        // `Dictionary<Transform, GameObject>`（decompiled/TextBoxManager.cs:75），只有存在性
        // 可问（`:280 HasTextBox`），文本本身只在 `ShowTextBox` 的入参里。所以在
        // `ShowTextBox` 上加 prefix 截获**已经解析好的** plaintext，随包发给客机。
        //
        // 不传 stringKey：`SelectIntroString`（decompiled/ResourcefulRatIntroDoer.cs:30-75）
        // 按 GameStatsManager 标记选不同台词，客机自己选会与主机分叉。
        //
        // 只采鼠王：本通道只服务 #94 的入场对白。
        private const string BossDialogueAudioTag = "ratboss";
        private const float BossDialogueLingerSeconds = 0.5f;

        private sealed class BossDialogueState
        {
            public AIActor actor;
            public string text;
            public float showAt;
            public float nextSend;
            public string lastSent;
        }
        private sealed class BossDialoguesState
        {
            public readonly Dictionary<int, BossDialogueState> bossDialogues = new Dictionary<int, BossDialogueState>();
            public uint bossDialogueSequence;
            public bool bossDialogueHookInstalled;
            public long bossDialogueSent, bossDialogueRx, bossDialogueApplied, bossDialogueCleared;
            // 客机侧：本端最后一次画上去的文本，用来避免每 0.2s 重建一次框（会闪）。
            public readonly Dictionary<int, string> bossDialogueShown = new Dictionary<int, string>();
            public readonly Dictionary<int, uint> bossDialogueSequences = new Dictionary<int, uint>();
            public bool bossDialogueTimeInvariant;
            public float bossDialogueDiagAt;
        }

        private readonly BossDialoguesState bossDialoguesState = new BossDialoguesState();

        private void InstallBossDialogueHook(Harmony harmony)
        {
            if (bossDialoguesState.bossDialogueHookInstalled) return;
            MethodInfo method = AccessTools.Method(typeof(TextBoxManager), "ShowTextBox");
            if (method == null) return;
            harmony.Patch(method, prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "ObserveBossDialogueShow"));
            bossDialoguesState.bossDialogueHookInstalled = true;
        }

        // 参数名必须与原生逐字一致，Harmony 按名绑定。
        private static void ObserveBossDialogueShow(Transform parent, string text)
        {
            EtgMultiplayerPlugin inst = Instance;
            if (inst == null || !inst.hosting || parent == null || String.IsNullOrEmpty(text)) return;
            inst.RecordBossDialogueShow(parent, text);
        }

        private void RecordBossDialogueShow(Transform parent, string text)
        {
            if (parent.GetComponentInParent<ResourcefulRatIntroDoer>() == null) return;
            AIActor actor = parent.GetComponentInParent<AIActor>();
            if (actor == null) return;
            int id = BossDialogueWireId(actor);
            if (id < 0 || id > ushort.MaxValue) return;
            BossDialogueState state;
            if (!bossDialoguesState.bossDialogues.TryGetValue(id, out state))
            {
                state = new BossDialogueState();
                bossDialoguesState.bossDialogues[id] = state;
            }
            state.actor = actor;
            state.text = text;
            state.showAt = Time.unscaledTime;
            state.nextSend = 0f;
        }

        // `enemyStates` 的 key 是主机分配的 wire id（`src/EtgMultiplayerMod.cs:2615`），
        // 客机用同一个 id 建副本。**不能**用 `GetInstanceID()`——那是进程内 Unity 实例号，
        // 两端必然不同（首窗实测 sent=3/rx=3 但 applied=0 就是这个原因）。
        private int BossDialogueWireId(AIActor actor)
        {
            foreach (KeyValuePair<int, EnemyState> entry in enemyStates)
                if (entry.Value != null && ReferenceEquals(entry.Value.actor, actor)) return entry.Key;
            return -1;
        }
        private void TickBossDialogue()
        {
            if (bossDialoguesState.bossDialogueTimeInvariant && !clientBossIntro)
            {
                TextBoxManager.TIME_INVARIANT = false;
                bossDialoguesState.bossDialogueTimeInvariant = false;
            }
            if (Time.unscaledTime >= bossDialoguesState.bossDialogueDiagAt
                && (bossDialoguesState.bossDialogues.Count > 0 || bossDialoguesState.bossDialogueSent > 0 || bossDialoguesState.bossDialogueRx > 0 || bossDialoguesState.bossDialogueApplied > 0))
            {
                bossDialoguesState.bossDialogueDiagAt = Time.unscaledTime + 5f;
                LogBoth("BOSS-DIALOGUE tracks=" + bossDialoguesState.bossDialogues.Count + " sent=" + bossDialoguesState.bossDialogueSent
                    + " rx=" + bossDialoguesState.bossDialogueRx + " applied=" + bossDialoguesState.bossDialogueApplied
                    + " cleared=" + bossDialoguesState.bossDialogueCleared + " hook=" + (bossDialoguesState.bossDialogueHookInstalled ? 1 : 0));
            }
            if (bossDialoguesState.bossDialogues.Count == 0) return;
            List<int> drop = null;
            foreach (KeyValuePair<int, BossDialogueState> entry in bossDialoguesState.bossDialogues)
            {
                BossDialogueState state = entry.Value;
                if (state.actor == null || state.actor.gameObject == null)
                {
                    if (drop == null) drop = new List<int>();
                    drop.Add(entry.Key);
                    continue;
                }
                // 原生 `TalkRaw` 会一直挂着框直到玩家按继续；`HasTextBox` 一假就说明框没了。
                bool showing = TextBoxManager.HasTextBox(state.actor.transform)
                    || Time.unscaledTime - state.showAt < BossDialogueLingerSeconds;
                if (showing)
                {
                    if (Time.unscaledTime >= state.nextSend)
                    {
                        state.nextSend = Time.unscaledTime + BossDialogueWire.RefreshSeconds;
                        if (BroadcastBossDialogue(entry.Key, state, state.text, true)) state.lastSent = state.text;
                    }
                }
                else if (state.lastSent != null)
                {
                    state.lastSent = null;
                    BroadcastBossDialogue(entry.Key, state, "", false);
                }
            }
            if (drop != null)
                for (int i = 0; i < drop.Count; i++) bossDialoguesState.bossDialogues.Remove(drop[i]);
        }

        private bool BroadcastBossDialogue(int id, BossDialogueState state, string text, bool visible)
        {
            Vector3 at = state.actor != null
                ? state.actor.transform.position + new Vector3(2.25f, 7.5f, 0f) : Vector3.zero;
            BossDialogueWire.Frame frame = new BossDialogueWire.Frame
            {
                Sequence = ++bossDialoguesState.bossDialogueSequence,
                Enemy = (ushort)id,
                Flags = visible ? BossDialogueWire.FlagVisible : (byte)0,
                X = at.x, Y = at.y, Z = at.z,
                Seconds = 5f,
                Text = text,
            };
            byte[] packet = BossDialogueWire.Encode(frame, ProtocolRevision);
            if (packet == null || !BroadcastWorldPacket(packet)) return false;
            bossDialoguesState.bossDialogueSent++;
            return true;
        }

        private void HandleBossDialogue(byte[] packet)
        {
            BossDialogueWire.Frame frame;
            if (!BossDialogueWire.TryRead(packet, ProtocolRevision, out frame)) return;
            bossDialoguesState.bossDialogueRx++;
            uint sequence;
            if (bossDialoguesState.bossDialogueSequences.TryGetValue(frame.Enemy, out sequence)
                && (int)(frame.Sequence - sequence) <= 0) return;
            bossDialoguesState.bossDialogueSequences[frame.Enemy] = frame.Sequence;
            // 按**两端共享的 wire id** 找副本，不是 InstanceID。
            EnemyState found;
            if (!enemyStates.TryGetValue(frame.Enemy, out found) || found == null || found.actor == null) return;
            AIActor actor = found.actor;
            if ((frame.Flags & BossDialogueWire.FlagVisible) == 0)
            {
                TextBoxManager.ClearTextBox(actor.transform);
                bossDialoguesState.bossDialogueShown.Remove(frame.Enemy);
                bossDialoguesState.bossDialogueCleared++;
                if (bossDialoguesState.bossDialogueTimeInvariant && bossDialoguesState.bossDialogueShown.Count == 0)
                {
                    TextBoxManager.TIME_INVARIANT = false;
                    bossDialoguesState.bossDialogueTimeInvariant = false;
                }
                return;
            }
            if (clientBossIntro && !bossDialoguesState.bossDialogueTimeInvariant)
            {
                TextBoxManager.TIME_INVARIANT = true;
                bossDialoguesState.bossDialogueTimeInvariant = true;
            }
            string shown;
            if (bossDialoguesState.bossDialogueShown.TryGetValue(frame.Enemy, out shown) && shown == frame.Text
                && TextBoxManager.HasTextBox(actor.transform)) return;
            if (TextBoxManager.HasTextBox(actor.transform)) TextBoxManager.ClearTextBoxImmediate(actor.transform);
            TextBoxManager.ShowTextBox(new Vector3(frame.X, frame.Y, frame.Z), actor.transform,
                frame.Seconds, frame.Text, BossDialogueAudioTag, false);
            bossDialoguesState.bossDialogueShown[frame.Enemy] = frame.Text;
            bossDialoguesState.bossDialogueApplied++;
        }

        private void ClearBossDialogues()
        {
            if (bossDialoguesState.bossDialogueTimeInvariant)
            {
                TextBoxManager.TIME_INVARIANT = false;
                bossDialoguesState.bossDialogueTimeInvariant = false;
            }
            bossDialoguesState.bossDialogues.Clear();
            bossDialoguesState.bossDialogueShown.Clear();
            bossDialoguesState.bossDialogueSequences.Clear();
            bossDialoguesState.bossDialogueSequence = 0;
        }
    }
}
