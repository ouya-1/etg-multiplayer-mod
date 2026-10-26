// #80 compliant named Boss fixture: the real floor-1 GatlingGullRoom05 room entry.
// Read-only observation of the boss's own native entrance and retirement objects. This driver never
// triggers the intro, never spawns or moves an actor, never damages the boss and never sets PASS: it
// publishes bounded samples into the shared observation (N1..N5) so a native window carries real
// numbers instead of the template stub. The shared fixture owns elevator, gathering, original
// character combat, native damage and the HealthHaver lifecycle; none of those paths are replaced.
//
// The Unity-free half of this file (GullRoomSample / GullRoomAccumulator / GullRoomFacts /
// GullRoomObservationComposer) is extracted verbatim by tests/fixtures/boss-presentation-gull-room/
// observation-gate.ps1 and driven offline with synthetic frame sequences, so every field has a
// minimum synthetic case plus negative controls before any native window is opened.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Dungeonator;
using UnityEngine;

public sealed partial class RealPlayProbe
{
    private const string GullRoomTestId = "boss-presentation-gull-room";
    // Bounded by the fixture's own observationSeconds (240 s). The loop also stops once the boss has
    // retired and the native outro burst was seen on this end, so a window never hangs on a sample.
    // #316/minos 必修：观察窗阈值**只从夹具自身配置来**（gull = 240 s；别的夹具如 bulletking 是 120 s），
    // 绝不在 windowFull 里硬编码 —— 否则换夹具就会把早退窗口误判成满窗（或反之）。
    private static float GullRoomBudgetSeconds { get { return GatlingGullIdentity.observationSeconds; } }
    private static readonly BossPresentationFixtureObservation GatlingGullObservation = new BossPresentationFixtureObservation();

    // ================= pure-observer:begin (extracted by observation-gate.ps1) =================
    // Rules for this block: no UnityEngine / Dungeonator types, no I/O, no statics with state. Every
    // field text is either a measured value or an explicit "phase-absent" marker. The marker
    // "not-implemented" is forbidden here and asserted absent by the gate.
    internal struct GullRoomSample
    {
        public bool bossPresent;        // false = the boss object is gone on this end
        // Client only: the replica outlives the host's death (product keeps it Normal/IsGone=false), so a
        // non-empty 0xB7 crow table is the retirement evidence instead of a missing actor.
        public bool bossRetiredByOutro;
        public int phase;               // -1 = not readable this frame
        public bool running;            // GatlingGullIntroDoer.m_isRunning
        public bool phaseComplete;      // GatlingGullIntroDoer.m_phaseComplete
        public int feathersExpected;    // -1 = not readable
        public int animatorCount;       // -1 = not readable
        public int introHeight;         // -1 = not readable (intro sprite pixel height)
        public int replicaTableCount;   // -1 = product replica sprite table not readable
        // #316: 替身表字段级读数（全部来自产品只读快照；-1 = 不可读，0 = 真读到 0）
        public int replicaHit;          // 0/1 目标 boss id 是否在表里
        public int replicaFields;       // 4 位掩码 count|ids|sprite|renderer（0..15）
        public int replicaPhase;        // -1 = 未被产品跟踪（不得用 flags 反推）
        public int replicaHeight;       // -1 = 不可读
        public int replicaAnimatorEnabled; // -1 不可读 / 0 / 1
        public int replicaGunActive;    // -1 不可读 / 0 / 1
        public string replicaMissing;   // "" = 无；否则 MISSING 的具体原因（访问器绑定给出）
        public string replicaAccessor;  // bound | missing（GO 收据必打 gaugeAccessor=）
        public bool gullAnimatorEnabled;
        public bool shadowEnabled;      // the native ShadowObject renderer was ON at some sample
        public bool shadowReadable;     // that renderer was actually readable at some sample
        public bool gunActive;
        public bool outroPresent;
        public int crowCount;           // -1 = outro/crow list not readable
        public string featherVfx;
        public string featherDebris;
        public string gullClip;
        public string crowVfx;
        public string shadowDiagnostic;   // #80 g43: which actor the gauge looked at, and both actors' shadow state
    }

    internal struct GullRoomFacts
    {
        public int samples;
        public int phaseMin;
        public int phaseMax;
        public int runFrames;
        public bool runningSeen;
        public bool endedSeen;
        public int feathersExpected;
        public int animatorCount;
        public int introHeight;
        public int replicaTableCount;
        // #316: 三档判据 + 封闭枚举。clientSide=true 时五字段必须来自替身表，否则显式 unobserved。
        public bool clientSide;
        public int replicaTier;         // -1 未采样 / 0 MISSING / 1 doer / 2 replicaTable
        public int replicaTable;        // -1 不可达 / >=0 条目数
        public int replicaHit;          // 0/1
        public int replicaFields;       // 各样本掩码的 OR（哪些字段真取到过）；-1 未采样
        public int replicaPhaseMin;     // -1 = 未跟踪
        public int replicaPhaseMax;
        public int replicaHeight;       // -1 = 不可读
        public bool replicaAnimatorEnabled;
        public bool replicaGunActive;
        public string replicaMissing;   // MISSING 的具体原因（"" = 无 / 不适用）
        public string replicaAccessor;  // bound | missing
        public bool gullAnimatorEnabled;
        public bool shadowEnabled;
        public bool shadowReadable;
        public bool gunActive;
        public bool outroSeen;
        public bool bossRetired;
        public int crowMax;
        public int phaseRegressions;
        public string featherVfx;
        public string featherDebris;
        public string gullClip;
        public string crowVfx;
    }

    internal sealed class GullRoomAccumulator
    {
        internal int Samples;
        internal int PhaseMin = -1;
        internal int PhaseMax = -1;
        internal int RunFrames;
        internal bool RunningSeen;
        internal bool EndedSeen;
        internal int FeathersExpected = -1;
        internal int AnimatorCount = -1;
        internal int IntroHeight = -1;
        internal int ReplicaTableCount = -1;
        // #316: 档位/掩码/替身表五字段的累计（clientSide 由驱动在开窗前写入）
        internal bool ClientSide;
        internal int ReplicaTier = -1;
        internal int ReplicaTable = -1;
        internal int ReplicaHit;
        internal int ReplicaFields = -1;
        internal int ReplicaPhaseMin = -1;
        internal int ReplicaPhaseMax = -1;
        internal int ReplicaHeight = -1;
        internal bool ReplicaAnimatorEnabled;
        internal bool ReplicaGunActive;
        internal string ReplicaMissing = "";
        internal string ReplicaAccessor = "missing";
        internal bool GullAnimatorEnabled;
        internal bool ShadowEnabled;
        internal bool ShadowReadable;
        internal bool GunActive;
        internal bool OutroSeen;
        internal bool BossRetired;
        internal int CrowMax = -1;
        internal int PhaseRegressions;
        internal string FeatherVfx = "-";
        internal string FeatherDebris = "-";
        internal string GullClip = "-";
        internal string CrowVfx = "-";
        private readonly List<string> problems = new List<string>();

        internal IList<string> Problems { get { return problems; } }

        internal void Accept(GullRoomSample sample)
        {
            if (!sample.bossPresent)
            {
                if (Samples == 0) { problems.Add("sample-without-boss"); return; }
                BossRetired = true;
                // #80: the native crow outro runs on the corpse, after the boss actor is gone. Returning
                // here discarded the one window where TriggerSequence's 100 crows exist, so N4/N5 kept
                // reading crowMax=-1 even though the product had replicated all 102 parts.
                AcceptOutro(sample);
                return;
            }
            // Only a real post-retirement body sample is a problem. On the client the replica stays alive
            // by design (the product keeps it Normal/IsGone=false), so its live samples keep arriving after
            // the outro evidence retired it - counting those would flag a correct window.
            if (BossRetired && !OutroSeen) problems.Add("sample-after-retire");
            Samples++;
            if (sample.phase >= 0)
            {
                if (PhaseMin < 0 || sample.phase < PhaseMin) PhaseMin = sample.phase;
                if (sample.phase > PhaseMax) PhaseMax = sample.phase;
                if (sample.phase < PhaseMax - 1 && !sample.running) PhaseRegressions++;
            }
            if (sample.running)
            {
                RunFrames++;
                RunningSeen = true;
            }
            else if (RunningSeen && sample.phaseComplete && RunFrames > 5)
            {
                EndedSeen = true;
            }
            if (sample.feathersExpected >= 0 && FeathersExpected < 0) FeathersExpected = sample.feathersExpected;
            if (sample.animatorCount >= 0 && sample.animatorCount > AnimatorCount) AnimatorCount = sample.animatorCount;
            if (sample.introHeight > IntroHeight) IntroHeight = sample.introHeight;
            if (sample.replicaTableCount >= 0 && sample.replicaTableCount > ReplicaTableCount) ReplicaTableCount = sample.replicaTableCount;
            // #316: 档位只按**本样本已读到的字段**推导（GullRoomGauge.Tier），驱动不得运行时自升。
            int replicaTier = GullRoomGauge.Tier(sample.replicaTableCount, sample.replicaHit, sample.replicaFields);
            if (replicaTier > ReplicaTier)
            {
                ReplicaTier = replicaTier;
                ReplicaTable = sample.replicaTableCount;
                ReplicaHit = sample.replicaHit;
                ReplicaMissing = (replicaTier == GullRoomGauge.TierMissing && sample.replicaMissing != null)
                    ? sample.replicaMissing : "";
                ReplicaAccessor = string.IsNullOrEmpty(sample.replicaAccessor) ? "missing" : sample.replicaAccessor;
            }
            if (sample.replicaTableCount > ReplicaTable) ReplicaTable = sample.replicaTableCount;
            if (sample.replicaFields >= 0) ReplicaFields = ReplicaFields < 0 ? sample.replicaFields : (ReplicaFields | sample.replicaFields);
            if (sample.replicaPhase >= 0)
            {
                if (ReplicaPhaseMin < 0 || sample.replicaPhase < ReplicaPhaseMin) ReplicaPhaseMin = sample.replicaPhase;
                if (sample.replicaPhase > ReplicaPhaseMax) ReplicaPhaseMax = sample.replicaPhase;
            }
            if (sample.replicaHeight > ReplicaHeight) ReplicaHeight = sample.replicaHeight;
            if (sample.replicaAnimatorEnabled == 1) ReplicaAnimatorEnabled = true;
            if (sample.replicaGunActive == 1) ReplicaGunActive = true;
            if (sample.gullAnimatorEnabled) GullAnimatorEnabled = true;
            // #80: "readable and off" and "not readable" must never collapse into the same 0.
            if (sample.shadowReadable) { ShadowReadable = true; if (sample.shadowEnabled) ShadowEnabled = true; }
            if (sample.gunActive) GunActive = true;
            if (!GullRoomText.IsDash(sample.featherVfx)) FeatherVfx = sample.featherVfx;
            if (!GullRoomText.IsDash(sample.featherDebris)) FeatherDebris = sample.featherDebris;
            if (!GullRoomText.IsDash(sample.gullClip)) GullClip = sample.gullClip;
            AcceptOutro(sample);
        }

        // Outro evidence is recorded from live samples and from corpse-side samples alike: the native
        // sequence only allocates m_extantCrows inside TriggerSequence, which BossKillCam.EndSequence runs
        // after the actor is already retired.
        private void AcceptOutro(GullRoomSample sample)
        {
            // The client keeps its replica alive (the product flags it Normal/IsGone=false), so the live
            // path is the one that carries its outro evidence. Retirement follows that evidence, otherwise
            // N4 says "not reached" while N5 reports crowMax=100 on the same receipt.
            // The corpse branch sets BossRetired before calling here, so this only adds the client case.
            if (!sample.outroPresent && sample.crowCount < 0) return;
            if (!sample.bossPresent || sample.bossRetiredByOutro) BossRetired = true;
            OutroSeen = true;
            if (!GullRoomText.IsDash(sample.crowVfx)) CrowVfx = sample.crowVfx;
            if (sample.crowCount > CrowMax) CrowMax = sample.crowCount;
        }

        internal void Retire()
        {
            if (Samples > 0) BossRetired = true;
        }

        internal GullRoomFacts Snapshot()
        {
            GullRoomFacts facts = new GullRoomFacts();
            facts.samples = Samples;
            facts.phaseMin = PhaseMin;
            facts.phaseMax = PhaseMax;
            facts.runFrames = RunFrames;
            facts.runningSeen = RunningSeen;
            facts.endedSeen = EndedSeen;
            facts.feathersExpected = FeathersExpected;
            facts.animatorCount = AnimatorCount;
            facts.introHeight = IntroHeight;
            facts.replicaTableCount = ReplicaTableCount;
            facts.clientSide = ClientSide;
            facts.replicaTier = ReplicaTier;
            facts.replicaTable = ReplicaTable;
            facts.replicaHit = ReplicaHit;
            facts.replicaFields = ReplicaFields;
            facts.replicaPhaseMin = ReplicaPhaseMin;
            facts.replicaPhaseMax = ReplicaPhaseMax;
            facts.replicaHeight = ReplicaHeight;
            facts.replicaAnimatorEnabled = ReplicaAnimatorEnabled;
            facts.replicaGunActive = ReplicaGunActive;
            facts.replicaMissing = ReplicaMissing;
            facts.replicaAccessor = ReplicaAccessor;
            facts.gullAnimatorEnabled = GullAnimatorEnabled;
            facts.shadowEnabled = ShadowEnabled;
            facts.shadowReadable = ShadowReadable;
            facts.gunActive = GunActive;
            facts.outroSeen = OutroSeen;
            facts.bossRetired = BossRetired;
            facts.crowMax = CrowMax;
            facts.phaseRegressions = PhaseRegressions;
            facts.featherVfx = FeatherVfx;
            facts.featherDebris = FeatherDebris;
            facts.gullClip = GullClip;
            facts.crowVfx = CrowVfx;
            return facts;
        }
    }

    // #316: 档位判据与封闭枚举。纯函数、无状态；驱动只喂读数，**不得运行时自升档**。
    internal static class GullRoomGauge
    {
        internal const int FieldCount = 1;
        internal const int FieldIds = 2;
        internal const int FieldSprite = 4;
        internal const int FieldRenderer = 8;
        internal const int AllFields = 15;
        internal const int TierMissing = 0;
        internal const int TierDoer = 1;
        internal const int TierReplicaTable = 2;
        internal const string InvalidField = "INVALID(field:unknown)";

        internal static int Tier(int table, int hit, int fields)
        {
            if (table < 0) return TierMissing;
            if (hit >= 1 && (fields & (FieldSprite | FieldRenderer)) == (FieldSprite | FieldRenderer)) return TierReplicaTable;
            return TierDoer;
        }

        internal static string TargetName(int tier)
        {
            return TargetName(tier, "");
        }

        // #316/minos 必修：MISSING 必须带具体原因（accessor-not-found / instance-null / accessor-fault /
        // table-read-failed），否则「产品 API 变了」与「表不可达」会塌成同一个读数。
        internal static string TargetName(int tier, string reason)
        {
            if (tier == TierReplicaTable) return "replicaTable";
            if (tier == TierMissing)
                return string.IsNullOrEmpty(reason) ? "MISSING" : ("MISSING(" + reason + ")");
            return "doer";
        }

        internal static bool MaskName(int mask, out string name)
        {
            name = null;
            if (mask < 0 || mask > AllFields) return false;
            string text = "";
            if ((mask & FieldCount) != 0) text = AppendName(text, "count");
            if ((mask & FieldIds) != 0) text = AppendName(text, "ids");
            if ((mask & FieldSprite) != 0) text = AppendName(text, "sprite");
            if ((mask & FieldRenderer) != 0) text = AppendName(text, "renderer");
            name = text.Length == 0 ? "none" : text;
            return true;
        }

        private static string AppendName(string text, string part)
        {
            return text.Length == 0 ? part : text + "|" + part;
        }

        // 掩码与枚举名必须自洽；域外或自相矛盾一律 INVALID，且由本方法**真抛**（不是断言里手写的常量）。
        internal static string FieldsText(int table, int hit, int mask)
        {
            string name;
            if (!MaskName(mask, out name)) return InvalidField;
            if (((mask & FieldCount) != 0) != (table >= 0)) return InvalidField;
            if ((mask & FieldIds) != 0 && (mask & FieldCount) == 0) return InvalidField;
            if ((mask & (FieldSprite | FieldRenderer)) != 0 && hit < 1) return InvalidField;
            return mask + " (" + name + ")";
        }
    }

    // #316/minos：身高派生口径。两端必须用**同一派生方式**（sprite bounds size.y * 16）量同一个量；
    // 口径标签相同才可判；口径不同 ⇒ unobserved(gauge-method-mismatch:introHeight)，不得判 mismatch；
    // 任一端读不到 ⇒ MISSING(introHeight)（不可达，不伪装成 0）。
    internal static class GullRoomHeight
    {
        // minos 口径：两端都用 sprite bounds 的 size.y * 16，但成员不同（主机 gullAnimator / 客机替身表）
        // ⇒ 标签统一成 <gullAnimator|replicaTable>.GetBounds；**派生方式**（结尾 .GetBounds）相同才可判，
        // 任一端出现非 GetBounds 来源（例如 doer 成员字段）⇒ gauge-method-mismatch。
        internal const string GullAnimatorBounds = "gullAnimator.GetBounds";
        internal const string ReplicaTableBounds = "replicaTable.GetBounds";
        internal const string BoundsSuffix = ".GetBounds";
        internal const string Missing = "MISSING(introHeight)";
        internal const string MethodMismatch = "unobserved(gauge-method-mismatch:introHeight)";

        internal static string Source(bool clientSide, int height)
        {
            if (height < 0) return Missing;
            return clientSide ? ReplicaTableBounds : GullAnimatorBounds;
        }

        internal static bool IsSpriteBounds(string source)
        {
            return !string.IsNullOrEmpty(source) && source.EndsWith(BoundsSuffix, StringComparison.Ordinal);
        }

        internal static string Verdict(bool aMeasured, string aSource, bool bMeasured, string bSource)
        {
            if (!aMeasured || !bMeasured) return "incomplete";
            if (!IsSpriteBounds(aSource) || !IsSpriteBounds(bSource)) return MethodMismatch;
            return "same-source";
        }
    }

    internal static class GullRoomText
    {
        internal const string NoSamples = "unobserved(phase-absent:no-samples)";
        internal const string NoRetirement = "unobserved(phase-absent:retirement-not-reached)";
        internal const string NoCrowData = "unobserved(phase-absent:no-crow-data)";
        internal const string ShadowMissing = "unobserved(shadow-missing:shadowRenderer)";

        internal static bool IsDash(string value)
        {
            return string.IsNullOrEmpty(value) || value == "-";
        }

        internal static string Bit(bool value)
        {
            return value ? "1" : "0";
        }

        internal static string PhaseText(GullRoomFacts facts)
        {
            return facts.phaseMin < 0 ? "unknown" : (facts.phaseMin + ".." + facts.phaseMax);
        }

        // #316: 客机相位只认产品跟踪到的值（bossIntroPhaseSeen 的拷贝），未跟踪写 unknown。
        internal static string ReplicaPhaseText(GullRoomFacts facts)
        {
            return facts.replicaPhaseMin < 0 ? "unknown" : (facts.replicaPhaseMin + ".." + facts.replicaPhaseMax);
        }
    }

    internal static class GullRoomObservationComposer
    {
        // One entry per ticket column N1..N5, in order. Each value is either measured or an explicit
        // phase-absent marker; nothing here may report "not-implemented".
        internal static string[] Rows(GullRoomFacts f)
        {
            string[] rows = new string[5];
            if (f.samples == 0)
            {
                rows[0] = GullRoomText.NoSamples;
                rows[1] = GullRoomText.NoSamples;
                rows[2] = GullRoomText.NoSamples;
                rows[3] = GullRoomText.NoSamples;
                rows[4] = GullRoomText.NoSamples;
                return rows;
            }
            string phase = f.clientSide ? GullRoomText.ReplicaPhaseText(f) : GullRoomText.PhaseText(f);
            string target = GullRoomGauge.TargetName(f.replicaTier, f.replicaMissing);
            string fields = GullRoomGauge.FieldsText(f.replicaTable, f.replicaHit, f.replicaFields < 0 ? 0 : f.replicaFields);
            string accessor = string.IsNullOrEmpty(f.replicaAccessor) ? "missing" : f.replicaAccessor;
            string gauge = "gaugeTarget=" + target + " (from fields)"
                + " gaugeAccessor=" + accessor
                + " replicaTable=" + f.replicaTable + " (count)"
                + " replicaTableHit=" + f.replicaHit + " (hit)"
                + " replicaTableFields=" + fields;
            bool replicaGauge = f.replicaTier == GullRoomGauge.TierReplicaTable;
            // 客机：替身表没到 replicaTable 档 ⇒ 复刻 doer 未被产品驱动，五字段一律显式不可达；
            // 不得把 doer 读数当成替身表读数（PREREG §11.12-E / §11.12-F）。
            bool gaugeMissing = f.clientSide && !replicaGauge;
            string animatorEnabled = gaugeMissing ? "unobserved(gauge-missing:animatorEnabled)"
                : GullRoomText.Bit(f.clientSide ? f.replicaAnimatorEnabled : f.gullAnimatorEnabled);
            string gunActive = gaugeMissing ? "unobserved(gauge-missing:gunActive)"
                : GullRoomText.Bit(f.clientSide ? f.replicaGunActive : f.gunActive);
            // #80: an unread ShadowObject renderer is not "the shadow is off".
            string shadow = f.shadowReadable ? GullRoomText.Bit(f.shadowEnabled)
                : GullRoomText.ShadowMissing;
            string phaseSource = f.clientSide
                ? (f.replicaPhaseMin >= 0 ? "bossIntroPhaseSeen" : "MISSING(phase)")
                : "gullDoer.m_currentPhase";
            if (gaugeMissing)
            {
                // 客机读不到替身表：身高也必须显式不可达（-1 + MISSING(introHeight)），不得写 0。
                rows[0] = "unobserved(gauge-missing:intro) " + gauge + " phaseSource=" + phaseSource
                    + " introHeight=-1 heightSource=" + GullRoomHeight.Missing;
            }
            else
            {
                int animators = f.clientSide ? f.replicaTable : f.animatorCount;
                string animatorsSource = f.clientSide ? "replicaTable" : "gullDoer.m_animators";
                // #316/minos：两端必须**同一派生方式**（sprite bounds size.y * 16）量同一个量，
                // 所以 heightSource 只写派生口径 spriteBounds；口径不同由 wrapper 判 method-mismatch。
                int introHeight = f.clientSide ? f.replicaHeight : f.introHeight;
                string heightSource = GullRoomHeight.Source(f.clientSide, introHeight);
                rows[0] = "sampled(intro): phases=" + phase
                    + " runFrames=" + f.runFrames
                    + " running=" + GullRoomText.Bit(f.runningSeen)
                    + " ended=" + GullRoomText.Bit(f.endedSeen)
                    + " feathersExpected=" + f.feathersExpected
                    + " vfx=" + f.featherVfx
                    + " debris=" + f.featherDebris
                    + " clip=" + f.gullClip
                    + " animators=" + animators + " (animatorsSource=" + animatorsSource + ")"
                    + " introHeight=" + introHeight
                    + " heightSource=" + heightSource
                    + " phaseSource=" + phaseSource
                    + " " + gauge
                    + " animatorEnabled=" + animatorEnabled
                    + " shadowEnabled=" + shadow
                    + " gunActive=" + gunActive;
            }
            rows[1] = "sampled(combat): samples=" + f.samples
                + " phases=" + phase
                + " gunActive=" + gunActive
                + " animatorEnabled=" + animatorEnabled
                + " shadowEnabled=" + shadow
                + " damage=shared-harness";
            rows[2] = "sampled(transition): phases=" + phase
                + " native=none(GatlingGullIntroDoer has no phase transition; ticket cell N/A)";
            rows[3] = f.bossRetired
                ? "sampled(death): bossRetired=1 outroSeen=" + GullRoomText.Bit(f.outroSeen) + " crowMax=" + f.crowMax
                : GullRoomText.NoRetirement;
            rows[4] = f.crowMax >= 0
                ? "sampled(retirement): crowMax=" + f.crowMax + " crowVfx=" + f.crowVfx
                    + " outroSeen=" + GullRoomText.Bit(f.outroSeen) + " bossRetired=" + GullRoomText.Bit(f.bossRetired)
                : GullRoomText.NoCrowData;
            return rows;
        }
    }
    // Structured, greppable evidence lines. The gate asserts these formats offline, so a native window
    // can never again produce zero lines: attach fires before the first sample (distinguishing
    // "attached but no phase yet" from "never attached"), one line per phase change, and the exit line
    // carries observedSeconds + exitReason so a cut-short window is explicit instead of silent.
    internal static class GullRoomLog
    {
        internal static string Attach(string role, int phase, int samples)
        {
            return "GULL-OBSERVER attach role=" + role + " phase=" + phase + " samples=" + samples;
        }

        internal static string Phase(int phase, int previous, int frame)
        {
            return "GULL-PHASE name=p" + phase + " phase=" + phase + " from=" + previous + " frame=" + frame;
        }

        internal static string Sample(int samples, GullRoomSample sample)
        {
            return "GULL-SAMPLE n=" + samples + " phase=" + sample.phase
                + " boss=" + GullRoomText.Bit(sample.bossPresent)
                + " running=" + GullRoomText.Bit(sample.running)
                + " feathers=" + sample.feathersExpected
                + " gun=" + GullRoomText.Bit(sample.gunActive)
                + " shadow=" + (sample.shadowReadable ? GullRoomText.Bit(sample.shadowEnabled) : "?")
                + " actors=" + (sample.shadowDiagnostic == null ? "-" : sample.shadowDiagnostic);
        }

        internal static string Heartbeat(int observedSeconds, int samples, int phase)
        {
            return "GULL-ALIVE observedSeconds=" + observedSeconds + " samples=" + samples + " phase=" + phase;
        }

        internal static string Summary(GullRoomFacts facts, int observedSeconds, string exitReason, int budgetSeconds)
        {
            return "GULL-SUMMARY samples=" + facts.samples
                + " phases=" + GullRoomText.PhaseText(facts)
                + " runFrames=" + facts.runFrames
                + " retired=" + GullRoomText.Bit(facts.bossRetired)
                + " outroSeen=" + GullRoomText.Bit(facts.outroSeen)
                + " crowMax=" + facts.crowMax
                + " observedSeconds=" + observedSeconds
                + " exitReason=" + exitReason
                + " windowFull=" + WindowFull(observedSeconds, exitReason, budgetSeconds)
                + " gaugeTarget=" + GullRoomGauge.TargetName(facts.replicaTier, facts.replicaMissing)
                + " gaugeAccessor=" + (string.IsNullOrEmpty(facts.replicaAccessor) ? "missing" : facts.replicaAccessor)
                + " replicaTable=" + facts.replicaTable
                + " replicaTableHit=" + facts.replicaHit
                + " replicaTableFields=" + GullRoomGauge.FieldsText(facts.replicaTable, facts.replicaHit, facts.replicaFields < 0 ? 0 : facts.replicaFields);
        }

        // #316: windowFull **两个条件都要** —— 观察满**该夹具自身阈值**（本夹具 240 s，来自 GatlingGullIdentity）且
        // 结束原因是到点；death-chain/disposed 早退不算满窗。阈值一律由调用方传入，本函数不硬编码任何秒数。
        internal static int WindowFull(int observedSeconds, string exitReason, int budgetSeconds)
        {
            return observedSeconds >= budgetSeconds && exitReason == "deadline" ? 1 : 0;
        }

        internal static string Exit(int observedSeconds, string exitReason, int samples)
        {
            return "GULL-OBSERVER exit observedSeconds=" + observedSeconds + " exitReason=" + exitReason + " samples=" + samples;
        }
    }
    // ================= pure-observer:end =================

    private GullRoomAccumulator gullRoomAccumulator = new GullRoomAccumulator();
    private AIActor gullRoomBoss;
    // #80 g43: the actor the product actually draws on the client. `BossFixtureFindBoss` reads the room's
    // enemy table, which is not where the product keeps its replica; refreshing this at the same 0.5 s
    // cadence as the replica poll keeps the per-sample path free of dictionary/reflection work.
    private AIActor gullRoomReplicaActor;
    private float gullCorpseOutroNextAt;
    private bool gullRoomClientReplicaSeen;
    private bool gullRoomErrorLogged;

    // #316：夹具身份只构造一次 —— 注册与「观察窗阈值」共用同一个 observationSeconds，
    // 避免 windowFull 阈值变成驱动里的第二个魔数（bulletking 夹具是 120 s，gull 是 240 s）。
    private static readonly BossPresentationFixtureIdentity GatlingGullIdentity = new BossPresentationFixtureIdentity {
        testId = "boss-presentation-gull-room", issue = 80, bossGuid = "ec6b674e0acd4553b47ee94493d66422",
        targetFloor = 1, expectedRoom = "GatlingGullRoom02",
        observationSeconds = 240f
    };

    private static void RegisterBossFixtureObserver()
    {
        RegisterBossPresentationFixture(GatlingGullIdentity,
        delegate(RealPlayProbe probe, RoomHandler room) {
            return probe.ObserveGatlingGullPresentation(room);
        },
        GatlingGullObservation);
        GatlingGullObservation.status = "INCOMPLETE(read-only-sample-only)";
        GatlingGullObservation.notes = "read-only bounded sample; N1..N5 carry measured values or phase-absent markers, never PASS";
    }

    private IEnumerator ObserveGatlingGullPresentation(RoomHandler room)
    {
        BossFixtureLogBoth(GullRoomTestId + " observer start role=" + role
            + " readOnly=1 boundedSeconds=" + GullRoomBudgetSeconds.ToString("0"));
        float started = Time.realtimeSinceStartup;
        float deadline = started + GullRoomBudgetSeconds;
        float nextReplicaPoll = 0f;
        float nextPublish = started;
        float nextHeartbeat = started + 5f;
        int lastPhase = -1;
        string exitReason = "deadline";
        bool loopCompleted = false;
        bool summaryEmitted = false;
        // #316: 五字段来源按端区分（客机 = 产品替身表；主机 = 原生驱动中的 doer）。
        gullRoomAccumulator.ClientSide = role != "A";
        if (gullRoomBoss == null) gullRoomBoss = BossFixtureFindBoss(room);
        // Attach evidence fires before the first sample and carries the phase already in flight, so a
        // window that only catches the tail of the entrance is still distinguishable from no attach.
        BossFixtureLogBoth(GullRoomLog.Attach(role, SampleGullRoomFrame(room, gullRoomBoss).phase, 0));
        // Publish once immediately: N1..N5 in the receipt must never be empty just because the window
        // ends before the loop's own summary line (the #85 CloseStages trap).
        SummarizeGatlingGullRoomObservation(0, "running", false);
        // #316: 收尾放进 finally —— 协程被 StopCoroutine/场景切换 Dispose 时，循环之后的代码永不执行，
        // 旧实现就是这样把整份 GULL-SUMMARY / N1..N5 / exit 行丢掉的。
        try
        {
            while (Time.realtimeSinceStartup < deadline)
            {
                try
                {
                    if (gullRoomBoss == null) gullRoomBoss = BossFixtureFindBoss(room);
                    GullRoomSample sample = SampleGullRoomFrame(room, gullRoomBoss);
                    gullRoomAccumulator.Accept(sample);
                    if (gullRoomAccumulator.Samples == 1)
                    {
                        BossFixtureLogBoth(GullRoomLog.Sample(1, sample));
                    }
                    if (sample.phase >= 0 && sample.phase != lastPhase)
                    {
                        BossFixtureLogBoth(GullRoomLog.Phase(sample.phase, lastPhase, Time.frameCount));
                        lastPhase = sample.phase;
                    }
                    if (role != "A" && Time.realtimeSinceStartup >= nextReplicaPoll)
                    {
                        nextReplicaPoll = Time.realtimeSinceStartup + 0.5f;
                        gullRoomReplicaActor = BossFixtureFindReplicaBoss();
                        if (gullRoomReplicaActor != null) gullRoomClientReplicaSeen = true;
                    }
                    if (Time.realtimeSinceStartup >= nextPublish)
                    {
                        nextPublish = Time.realtimeSinceStartup + 0.25f;
                        SummarizeGatlingGullRoomObservation((int)(Time.realtimeSinceStartup - started), "running", false);
                    }
                    if (Time.realtimeSinceStartup >= nextHeartbeat)
                    {
                        nextHeartbeat = Time.realtimeSinceStartup + 5f;
                        BossFixtureLogBoth(GullRoomLog.Heartbeat((int)(Time.realtimeSinceStartup - started),
                            gullRoomAccumulator.Samples, lastPhase));
                    }
                    // The only early exits are the death chain and the deadline; a completed flow never
                    // shortens the observation by itself.
                    if (gullRoomAccumulator.BossRetired && gullRoomAccumulator.OutroSeen && role == "A")
                    {
                        exitReason = "death-chain";
                        break;
                    }
                    if (gullRoomAccumulator.BossRetired && role != "A" && gullRoomClientReplicaSeen)
                    {
                        exitReason = "death-chain";
                        break;
                    }
                }
                catch (Exception error)
                {
                    if (!gullRoomErrorLogged)
                    {
                        gullRoomErrorLogged = true;
                        BossFixtureLogBoth(GullRoomTestId + " sample failed once: "
                            + error.GetType().Name + " " + error.Message);
                    }
                }
                yield return null;
            }
            loopCompleted = true;
        }
        finally
        {
            if (!summaryEmitted)
            {
                summaryEmitted = true;
                if (!loopCompleted) exitReason = "disposed";
                SummarizeGatlingGullRoomObservation((int)(Time.realtimeSinceStartup - started), exitReason, true);
            }
        }
    }

    // #316: 产品侧替身表只读快照的反射绑定。**只读**：绝不写、绝不缓存 Dictionary/sprite 引用，
    // 只解析方法/字段句柄 + 产品 Instance（static field），读数全部是值拷贝。
    // 旧实现的两个缺陷（本票更正，PREREG §11.12-H）：
    //   1) 它找的类型名在产品里不存在（产品 partial 类**全部**是 EtgMultiplayerPlugin）；
    //   2) 它按 property 取 Instance，而 Instance 是 src/EtgMultiplayerMod.cs:916 的 public static **field**。
    //   ⇒ 旧实现恒返回 -1；历史 replicaTable=-1 是 MISSING(replicaTable)（不可达），不是表空(0)。
    private struct GullReplicaReading
    {
        public int table;              // -1 = 不可达
        public int hit;                // 0/1
        public int fields;             // 4 位掩码 count|ids|sprite|renderer
        public int phase;              // -1 = 未被产品跟踪
        public int height;             // -1 = 不可读
        public int animatorEnabled;    // -1 不可读 / 0 / 1
        public int gunActive;          // -1 不可读 / 0 / 1
        public int clientCrows;        // -1 不可读 / >=0 产品 0xB7 群鸦副本数
        public string accessor;        // bound | missing（产品访问器绑定状态）
        public string missing;         // "" = 无；否则 MISSING 的具体原因
    }

    private sealed class GullReplicaBinding
    {
        internal bool reachable;
        internal string missingReason;   // reachable=false 时的具体原因（accessor-not-found / instance-null / accessor-fault）
        internal object plugin;
        internal MethodInfo countMethod;
        internal MethodInfo tableMethod;
        internal MethodInfo spriteMethod;
        internal MethodInfo gunMethod;
        internal FieldInfo tableCount;
        internal FieldInfo tableIds;
        internal FieldInfo found;
        internal FieldInfo id;
        internal FieldInfo spriteId;
        internal FieldInfo rendererReadable;
        internal FieldInfo rendererEnabled;
        internal FieldInfo phase;
        internal FieldInfo phaseTracked;
        internal FieldInfo height;
        // #80: the product table is keyed by enemy id, so the gauge can address the replica even when
        // the room-enemy lookup returns null (B's body was invisible until the intro material began, so
        // BossFixtureFindBoss found nothing and every sample read hit=0).
        internal MethodInfo spriteByIdMethod;
        // #80: the gun table needs the same id-addressed path - on B the actor-addressed lookup never
        // resolves the replica, so an actor-only read would report "no gun" for a gun that is in the table.
        internal MethodInfo gunByIdMethod;
        // #80: the client's crow replicas live in the product's own 0xB7 table, never in the native
        // GatlingGullOutroDoer list (the product deliberately leaves that list null on the client).
        internal MethodInfo crowSnapshotMethod;
        internal FieldInfo crowCount;
        internal FieldInfo crowVisible;
        internal FieldInfo crowFound;
    }

    private static GullReplicaBinding gullReplicaBinding;
    private static float gullReplicaNextIdsSample;
    private static bool gullReplicaIdsReadable;

    private static void EnsureGullReplicaBinding()
    {
        if (gullReplicaBinding != null) return;
        GullReplicaBinding binding = new GullReplicaBinding();
        gullReplicaBinding = binding;   // 失败也缓存：避免每帧全程序集扫描
        try
        {
            Type type = null;
            Assembly[] assemblies = AppDomain.CurrentDomain.GetAssemblies();
            for (int a = 0; a < assemblies.Length && type == null; a++)
            {
                Type[] types;
                try { types = assemblies[a].GetTypes(); }
                catch (Exception) { continue; }
                for (int i = 0; i < types.Length; i++)
                {
                    if (types[i] != null && types[i].Name == "EtgMultiplayerPlugin") { type = types[i]; break; }
                }
            }
            if (type == null) { binding.missingReason = "accessor-not-found"; return; }
            FieldInfo instance = type.GetField("Instance", BindingFlags.Static | BindingFlags.Public);
            if (instance == null) { binding.missingReason = "accessor-not-found"; return; }
            binding.plugin = instance.GetValue(null);
            if (binding.plugin == null) { binding.missingReason = "instance-null"; return; }
            const BindingFlags ix = BindingFlags.Instance | BindingFlags.NonPublic;
            binding.countMethod = type.GetMethod("SnapshotBossIntroCount", ix);
            binding.tableMethod = type.GetMethod("SnapshotBossIntroTable", ix);
            binding.spriteMethod = type.GetMethod("SnapshotBossIntroSpriteForActor", ix);
            binding.gunMethod = type.GetMethod("SnapshotBossIntroGunForActor", ix);
            if (binding.countMethod == null || binding.tableMethod == null
                || binding.spriteMethod == null || binding.gunMethod == null)
            { binding.missingReason = "accessor-not-found"; return; }
            Type snapshot = binding.spriteMethod.ReturnType;
            binding.found = snapshot.GetField("found");
            binding.id = snapshot.GetField("id");
            binding.spriteId = snapshot.GetField("spriteId");
            binding.rendererReadable = snapshot.GetField("rendererReadable");
            binding.rendererEnabled = snapshot.GetField("rendererEnabled");
            binding.phase = snapshot.GetField("phase");
            binding.phaseTracked = snapshot.GetField("phaseTracked");
            binding.height = snapshot.GetField("height");
            Type table = binding.tableMethod.ReturnType;
            binding.tableCount = table.GetField("count");
            binding.tableIds = table.GetField("ids");
            if (binding.found == null || binding.id == null || binding.spriteId == null || binding.rendererReadable == null
                || binding.rendererEnabled == null || binding.phase == null || binding.phaseTracked == null
                || binding.height == null || binding.tableCount == null || binding.tableIds == null)
            { binding.missingReason = "accessor-not-found"; return; }
            // Optional: id-addressed accessor. Only the sprite table has one; the gun table is
            // addressed by actor, so a null actor leaves gunActive=-1 (explicitly unreadable).
            binding.spriteByIdMethod = type.GetMethod("SnapshotBossIntroSprite", ix);
            binding.gunByIdMethod = type.GetMethod("SnapshotBossIntroGun", ix);
            binding.crowSnapshotMethod = type.GetMethod("SnapshotGullOutroCrowForActor", ix);
            if (binding.crowSnapshotMethod != null)
            {
                Type crow = binding.crowSnapshotMethod.ReturnType;
                binding.crowFound = crow.GetField("found");
                binding.crowCount = crow.GetField("crows");
                binding.crowVisible = crow.GetField("visible");
                if (binding.crowFound == null || binding.crowCount == null || binding.crowVisible == null)
                    binding.crowSnapshotMethod = null;
            }
            binding.reachable = true;
            binding.missingReason = "";
        }
        catch (Exception) { binding.reachable = false; binding.missingReason = "accessor-fault"; }
    }

    private static GullReplicaReading ReadGullReplica(AIActor boss, bool clientSide)
    {
        GullReplicaReading reading = new GullReplicaReading();
        reading.table = -1;
        reading.phase = -1;
        reading.height = -1;
        reading.animatorEnabled = -1;
        reading.gunActive = -1;
        reading.clientCrows = -1;
        reading.accessor = "missing";
        reading.missing = "";
        EnsureGullReplicaBinding();
        GullReplicaBinding binding = gullReplicaBinding;
        if (binding == null || !binding.reachable)
        {
            // #316/minos 必修：产品访问器缺失/实例为空/反射故障必须**显式**读数，
            // 不得和「表不可达/空表」塌成同一个 -1（否则 GO 上「产品 API 变了」永远看不出来）。
            reading.table = -1;
            reading.accessor = "missing";
            reading.missing = binding == null ? "accessor-fault" : binding.missingReason;
            if (string.IsNullOrEmpty(reading.missing)) reading.missing = "accessor-not-found";
            return reading;
        }
        reading.accessor = "bound";
        try
        {
            object count = binding.countMethod.Invoke(binding.plugin, null);
            if (count == null)
            {
                reading.table = -1;
                reading.missing = "table-read-failed";
                return reading;
            }
            reading.table = Convert.ToInt32(count);
            if (reading.table >= 0) reading.fields |= GullRoomGauge.FieldCount;
            // ids 数组只按 ≤1 Hz 取（PREREG §11.12-B）；每帧只走 Count。
            if (Time.realtimeSinceStartup >= gullReplicaNextIdsSample)
            {
                gullReplicaNextIdsSample = Time.realtimeSinceStartup + 1f;
                object table = binding.tableMethod.Invoke(binding.plugin, null);
                gullReplicaIdsReadable = table != null && (binding.tableIds.GetValue(table) as int[]) != null;
            }
            if (gullReplicaIdsReadable) reading.fields |= GullRoomGauge.FieldIds;
            // Client crow replicas come from the product's 0xB7 table, not from the native doer list.
            // Only the client has them, so this stays silent on the host.
            if (clientSide && binding.crowSnapshotMethod != null)
            {
                object crow = binding.crowSnapshotMethod.Invoke(binding.plugin, new object[] { boss });
                if (crow != null && (bool)binding.crowFound.GetValue(crow))
                    reading.clientCrows = (int)binding.crowCount.GetValue(crow);
            }
            // #80: address the table by id when the actor overload cannot resolve the replica. B's body
            // renderer is off until the intro material starts, so the room-enemy scan returned null and
            // the actor-addressed read reported hit=0 for the whole window even though the table held
            // the entry. The id comes from the table itself, so this never asserts which id the product
            // picked - it only asks "is there an entry at all, and what does it contain".
            object sprite = null;
            if (boss != null) sprite = binding.spriteMethod.Invoke(binding.plugin, new object[] { boss });
            bool actorResolved = sprite != null && (bool)binding.found.GetValue(sprite);
            if (!actorResolved && binding.spriteByIdMethod != null && reading.table > 0)
            {
                object tableIds = binding.tableMethod.Invoke(binding.plugin, null);
                int[] ids = tableIds == null ? null : binding.tableIds.GetValue(tableIds) as int[];
                if (ids != null)
                    for (int i = 0; i < ids.Length && !actorResolved; i++)
                    {
                        object byId = binding.spriteByIdMethod.Invoke(binding.plugin, new object[] { ids[i] });
                        if (byId != null && (bool)binding.found.GetValue(byId)) { sprite = byId; actorResolved = true; }
                    }
            }
            if (!actorResolved) return reading;
            if (sprite != null && (bool)binding.found.GetValue(sprite))
            {
                reading.hit = 1;
                int spriteId = (int)binding.spriteId.GetValue(sprite);
                if (spriteId >= 0) reading.fields |= GullRoomGauge.FieldSprite;
                if ((bool)binding.rendererReadable.GetValue(sprite))
                {
                    reading.fields |= GullRoomGauge.FieldRenderer;
                    reading.animatorEnabled = (bool)binding.rendererEnabled.GetValue(sprite) ? 1 : 0;
                }
                if ((bool)binding.phaseTracked.GetValue(sprite)) reading.phase = (int)binding.phase.GetValue(sprite);
                reading.height = (int)binding.height.GetValue(sprite);
            }
            // #80: read the gun off the same row id the sprite came from. The actor-addressed overload
            // returns MISSING whenever `SnapshotBossIntroIdForActor` fails (the client replica case), and an
            // unread gun must stay -1 rather than being reported as "the client has no gun".
            int rowId = (int)binding.id.GetValue(sprite);
            object gun = null;
            if (rowId >= 0 && binding.gunByIdMethod != null)
                gun = binding.gunByIdMethod.Invoke(binding.plugin, new object[] { rowId });
            if ((gun == null || !(bool)binding.found.GetValue(gun)) && boss != null)
                gun = binding.gunMethod.Invoke(binding.plugin, new object[] { boss });
            if (gun != null && (bool)binding.found.GetValue(gun) && (bool)binding.rendererReadable.GetValue(gun))
                reading.gunActive = (bool)binding.rendererEnabled.GetValue(gun) ? 1 : 0;
        }
        catch (Exception)
        {
            reading.table = -1;
            reading.accessor = "bound";
            reading.missing = "table-read-failed";
            return reading;
        }
        return reading;
    }

    // Reads only native component state; never mutates the boss, room, camera or UI.
    private GullRoomSample SampleGullRoomFrame(RoomHandler room, AIActor boss)
    {
        GullRoomSample sample = new GullRoomSample();
        sample.phase = -1;
        sample.feathersExpected = -1;
        sample.animatorCount = -1;
        sample.introHeight = -1;
        sample.replicaTableCount = -1;
        sample.replicaHit = 0;
        sample.replicaFields = 0;
        sample.replicaPhase = -1;
        sample.replicaHeight = -1;
        sample.replicaAnimatorEnabled = -1;
        sample.replicaGunActive = -1;
        sample.replicaMissing = "";
        sample.replicaAccessor = "missing";
        sample.crowCount = -1;
        sample.featherVfx = "-";
        sample.featherDebris = "-";
        sample.gullClip = "-";
        sample.crowVfx = "-";
        if (boss == null)
        {
            // #80：原生群鸦退场挂在**尸体**上（GatlingGullOutroDoer.TriggerSequence 由 BossKillCam.EndSequence
            // 调用），Boss actor 一旦退休，`BossFixtureFindBoss` 就返回 null。旧实现这里直接 return，
            // 于是 N4/N5 永远只有 retired=1、crowMax=-1、outroSeen=0 —— 不是产品没回放，是观测面停在活体上。
            // 这里只在活体缺失时补读尸体侧 doer，不驱动、不生成、不改任何原生状态。
            FillGullCorpseOutro(ref sample);
            return sample;
        }
        sample.bossPresent = true;
        // #316: 替身表字段级读数（产品只读快照）。table=-1 即**不可达**（MISSING），不是 0。
        GullReplicaReading replica = ReadGullReplica(boss, !string.Equals(role, "A", StringComparison.Ordinal));
        sample.replicaTableCount = replica.table;
        sample.replicaHit = replica.hit;
        sample.replicaFields = replica.fields;
        sample.replicaPhase = replica.phase;
        sample.replicaHeight = replica.height;
        sample.replicaAnimatorEnabled = replica.animatorEnabled;
        sample.replicaGunActive = replica.gunActive;
        sample.replicaMissing = replica.missing;
        sample.replicaAccessor = replica.accessor;
        // #80: on the client the crow evidence is the product's 0xB7 replica table, not the native list.
        if (replica.clientCrows > 0)
        {
            sample.outroPresent = true;
            sample.bossRetiredByOutro = true;
            if (sample.crowCount < 0 || replica.clientCrows > sample.crowCount) sample.crowCount = replica.clientCrows;
        }
        GatlingGullIntroDoer intro = boss.GetComponent<GatlingGullIntroDoer>();
        if (intro != null)
        {
            sample.phase = GullRoomInt(BossFixtureMemberValue(intro, "m_currentPhase"), -1);
            sample.running = GullRoomBool(BossFixtureMemberValue(intro, "m_isRunning"), false);
            sample.phaseComplete = GullRoomBool(BossFixtureMemberValue(intro, "m_phaseComplete"), true);
            if (intro.numFeathersToSpawn > 0) sample.feathersExpected = intro.numFeathersToSpawn;
            if (intro.feathersVFX != null) sample.featherVfx = intro.feathersVFX.name;
            if (intro.feathersDebris != null) sample.featherDebris = intro.feathersDebris.name;
            IList animators = BossFixtureMemberValue(intro, "m_animators") as IList;
            if (animators != null) sample.animatorCount = animators.Count;
            // #80: the client's visible intro is drawn from the product's replica sprite table, while this
            // doer stays undriven there.  Height is read off the intro sprite so both endpoints report one
            // comparable number instead of a boolean.
            try
            {
                if (intro.gullAnimator != null && intro.gullAnimator.Sprite != null)
                    sample.introHeight = (int)Math.Round(intro.gullAnimator.Sprite.GetBounds().size.y * 16f);
            }
            catch (Exception) { sample.introHeight = -1; }
            if (intro.gullAnimator != null)
            {
                sample.gullAnimatorEnabled = intro.gullAnimator.enabled;
                if (intro.gullAnimator.CurrentClip != null) sample.gullClip = intro.gullAnimator.CurrentClip.name;
            }
            GameObject gun = BossFixtureMemberValue(intro, "gunObject") as GameObject;
            if (gun != null) sample.gunActive = gun.activeSelf;
        }
        // #80：影子两端必须量**同一个量**。主机原来读 `GatlingGullIntroDoer.m_shadowAnimator.enabled`
        // （组件是否启用），客机读 `ShadowObject` 的 renderer —— 那不是同一件事，A=1/B=0 可以由读法本身造出来。
        // 量什么由原生自己定：`GameActor.ToggleShadowVisiblity`（decompiled/GameActor.cs:1065）写的是
        // `ShadowObject.GetComponent<Renderer>().enabled`，产品发/收 bit6 读写的也是那一句。
        // 所以这里直接读 `Renderer`，不先要求它是 `tk2dSprite` —— g42 的 B 端就是栽在这一步：
        // 影子对象在（产品 `replica silhouette ... shadow=1`），但拿不到 tk2dSprite 就整窗记成不可读。
        // g43 证伪了上面那条「对象字典里有影子」的假设：B 端产品日志里 `replica silhouette id=37 ... shadow=1`，
        // 而这里的 `boss.ShadowObject` 仍是 null。`BossFixtureFindBoss` 走的是 `room.GetActiveEnemies`，
        // 客机复刻体并不在房敌人表里（产品把它登记在自己的 `enemyStates`）；gull 观测器从头到尾拿到的是
        // **另一个** Gull 对象。把两侧一起打出来，下一次窗口就能直接分辨「没影子」与「看错对象」。
        AIActor shadowActor = boss;
        if (role != "A" && gullRoomReplicaActor != null) shadowActor = gullRoomReplicaActor;
        GameObject shadowObject = shadowActor.ShadowObject;
        sample.shadowReadable = shadowObject != null;
        Renderer shadowRenderer = shadowObject != null ? shadowObject.GetComponent<Renderer>() : null;
        if (shadowRenderer != null) sample.shadowEnabled = shadowRenderer.enabled;
        AIActor replicaBoss = role == "A" ? null : gullRoomReplicaActor;
        sample.shadowDiagnostic = "read=" + (shadowActor == boss ? "room" : "replica")
            + " boss=" + (boss == null ? "null" : ("id=" + boss.GetInstanceID()
                + ",guid=" + (boss.EnemyGuid == null ? "-" : boss.EnemyGuid.Substring(0, 8))
                + ",shadow=" + (shadowObject == null ? "n" : "y")
                + ",on=" + (shadowRenderer == null ? "n" : (shadowRenderer.enabled ? "1" : "0"))))
            + " replica=" + (replicaBoss == null ? "null" : ("id=" + replicaBoss.GetInstanceID()
                + ",guid=" + (replicaBoss.EnemyGuid == null ? "-" : replicaBoss.EnemyGuid.Substring(0, 8))
                + ",shadow=" + (replicaBoss.ShadowObject == null ? "n" : "y")
                + ",on=" + (replicaBoss.ShadowObject == null || replicaBoss.ShadowObject.GetComponent<Renderer>() == null
                    ? "n" : (replicaBoss.ShadowObject.GetComponent<Renderer>().enabled ? "1" : "0"))));
        GatlingGullOutroDoer outro = boss.GetComponent<GatlingGullOutroDoer>();
        if (outro != null)
        {
            sample.outroPresent = true;
            if (outro.CrowVFX != null) sample.crowVfx = outro.CrowVFX.name;
            IList crows = BossFixtureMemberValue(outro, "m_extantCrows") as IList;
            if (crows != null) sample.crowCount = crows.Count;
        }
        // Not every frame: Resources.FindObjectsOfTypeAll over a full floor at 60 Hz is a measurable cost
        // in a window that also reports frame times. The client never takes the corpse branch either -
        // the product keeps its replica flagged Normal/IsGone=false, so BossFixtureFindBoss keeps
        // returning it and `boss == null` never becomes true on that end. Polling at the same 0.5 s
        // cadence the replica scan already uses covers both ends without touching per-frame cost.
        if (Time.realtimeSinceStartup >= gullCorpseOutroNextAt)
        {
            gullCorpseOutroNextAt = Time.realtimeSinceStartup + 0.5f;
            FillGullCorpseOutro(ref sample);
        }
        return sample;
    }

    // #80：只读尸体侧读数。读的是本端场景里真实存在的 GatlingGullOutroDoer（主机是从原生
    // BossKillCam 结束后触发的那个对象；客机是产品副本自建的 outro 复制体），不触发 TriggerSequence。
    // `ref`, not by value: GullRoomSample is a struct, so the by-value overload silently wrote every
    // crow reading into a copy. Diagnostics proved it (withCrows=1 in the scan while CrowMax stayed -1).
    private void FillGullCorpseOutro(ref GullRoomSample sample)
    {
        // The client's crow replicas live in the product's 0xB7 table, and that table only becomes
        // non-empty once the boss is dead - exactly when BossFixtureFindBoss (which filters on
        // healthHaver.IsAlive) stops returning the replica and ReadGullReplica stops being called on
        // the live path. Reading it here, with a null actor, is the only place the client can see the
        // 100 crows at all; SnapshotGullOutroCrowForActor falls back to the single live replica key.
        try
        {
            GullReplicaReading crowReplica = ReadGullReplica(null, !string.Equals(role, "A", StringComparison.Ordinal));
            // A registered replica with an empty bird table is "outro not started yet", not "0 crows".
            // Only a non-zero count proves the 0xB7 burst arrived; treating 0 as evidence retired the
            // client on the registration frame and then froze CrowMax at 0 for the whole window (g37).
            if (crowReplica.clientCrows > 0)
            {
                sample.outroPresent = true;
                // The client never takes the `!bossPresent` retire branch: the product keeps its replica
                // flagged Normal/IsGone=false so the room scan keeps returning it. A non-empty 0xB7 crow
                // table is the client's own proof that the host died and the outro burst arrived, so this
                // sample must also carry the retirement it implies (its bossPresent stays true).
                sample.bossRetiredByOutro = true;
                if (sample.crowCount < 0 || crowReplica.clientCrows > sample.crowCount)
                    sample.crowCount = crowReplica.clientCrows;
            }
        }
        catch (Exception) { }
        try
        {
            // Resources.FindObjectsOfTypeAll, not FindObjectsOfType: the corpse carrier is routinely
            // inactive by the time the native outro starts, and FindObjectsOfType skips inactive objects
            // (the same trap FourPlayerProgressionScenario.cs:554 documents for FSM components).
            UnityEngine.Object[] found = Resources.FindObjectsOfTypeAll(typeof(GatlingGullOutroDoer));
            for (int i = 0; found != null && i < found.Length; i++)
            {
                GatlingGullOutroDoer doer = found[i] as GatlingGullOutroDoer;
                if (doer == null) continue;
                IList crows = BossFixtureMemberValue(doer, "m_extantCrows") as IList;
                // `m_extantCrows` is null until TriggerSequence allocates it, so a readable list is the
                // only evidence that the native outro actually started. Reporting outroPresent from bare
                // object existence would mark every corpse as "outro seen" before a single crow flew.
                if (crows == null) continue;
                sample.outroPresent = true;
                if (doer.CrowVFX != null && GullRoomText.IsDash(sample.crowVfx)) sample.crowVfx = doer.CrowVFX.name;
                if (sample.crowCount < 0 || crows.Count > sample.crowCount) sample.crowCount = crows.Count;
            }
        }
        catch (Exception) { }
    }

    // Called every 0.25 s while sampling (emitRows=false: publish only) and once at exit
    // (emitRows=true: publish + the N1..N5 / GULL-SUMMARY / GULL-OBSERVER exit lines).
    private void SummarizeGatlingGullRoomObservation(int observedSeconds, string exitReason, bool emitRows)
    {
        GullRoomFacts facts = gullRoomAccumulator.Snapshot();
        string[] rows = GullRoomObservationComposer.Rows(facts);
        GatlingGullObservation.N1 = rows[0];
        GatlingGullObservation.N2 = rows[1];
        GatlingGullObservation.N3 = rows[2];
        GatlingGullObservation.N4 = rows[3];
        GatlingGullObservation.N5 = rows[4];
        GatlingGullObservation.status = "INCOMPLETE(read-only-sample-only)";
        string summary = "role=" + role + " samples=" + facts.samples
            + " phases=" + GullRoomText.PhaseText(facts)
            + " runFrames=" + facts.runFrames
            + " retired=" + GullRoomText.Bit(facts.bossRetired)
            + " outroSeen=" + GullRoomText.Bit(facts.outroSeen)
            + " crowMax=" + facts.crowMax
            + " clientReplica=" + GullRoomText.Bit(gullRoomClientReplicaSeen)
            + " problems=" + gullRoomAccumulator.Problems.Count
            + " regressions=" + facts.phaseRegressions
            + " observedSeconds=" + observedSeconds
            + " exitReason=" + exitReason
            + " verdict=INCOMPLETE(sample-only;no-PASS)";
        if (emitRows)
        {
            BossFixtureLogBoth(GullRoomTestId + " N1 " + rows[0]);
            BossFixtureLogBoth(GullRoomTestId + " N2 " + rows[1]);
            BossFixtureLogBoth(GullRoomTestId + " N3 " + rows[2]);
            BossFixtureLogBoth(GullRoomTestId + " N4 " + rows[3]);
            BossFixtureLogBoth(GullRoomTestId + " N5 " + rows[4]);
            BossFixtureLogBoth(GullRoomTestId + " " + GullRoomLog.Summary(facts, observedSeconds, exitReason, (int)GullRoomBudgetSeconds));
            BossFixtureLogBoth(GullRoomTestId + " " + GullRoomLog.Exit(observedSeconds, exitReason, facts.samples));
        }
        GatlingGullObservation.notes = "read-only bounded sample (no PASS): " + summary
            + "; observedSeconds=" + observedSeconds
            + " exitReason=" + exitReason
            + " windowFull=" + GullRoomLog.WindowFull(observedSeconds, exitReason, (int)GullRoomBudgetSeconds)
            + " gaugeTarget=" + GullRoomGauge.TargetName(facts.replicaTier, facts.replicaMissing)
            + " replicaTable=" + facts.replicaTable
            + " replicaTableHit=" + facts.replicaHit
            + "; per-field criteria: PREREG section 11.12";
    }

    private static bool GullRoomIsDash(string value)
    {
        return GullRoomText.IsDash(value);
    }

    private static int GullRoomInt(object value, int fallback)
    {
        if (value == null) return fallback;
        try { return Convert.ToInt32(value); } catch (Exception) { return fallback; }
    }

    private static bool GullRoomBool(object value, bool fallback)
    {
        if (value == null) return fallback;
        try { return Convert.ToBoolean(value); } catch (Exception) { return fallback; }
    }
}
