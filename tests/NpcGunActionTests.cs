using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using HarmonyLib;
using HutongGames.PlayMaker;
using HutongGames.PlayMaker.Actions;
using UnityEngine;

public class TalkDoerLite : Component { public PlayerController TalkingPlayer; }
namespace HutongGames.PlayMaker
{
    public class FsmEvent { public string Name; public FsmEvent(string name) { Name = name; } }
    public class FsmState { }
    public class Fsm
    {
        public bool Active = true;
        public FsmState ActiveState = new FsmState();
        public readonly List<FsmEvent> events = new List<FsmEvent>();
        public Action onEvent;
        public void Event(FsmEvent value) { events.Add(value); if (onEvent != null) onEvent(); }
    }
    public class FsmStateAction
    {
        public Fsm Fsm = new Fsm();
        public GameObject Owner;
        public int finishes;
        public virtual void OnEnter() { }
        public virtual void OnUpdate() { }
        [MethodImpl(MethodImplOptions.NoInlining)]
        public virtual void OnExit() { }
        public void Finish() { finishes++; }
    }
}
namespace HutongGames.PlayMaker.Actions
{
    public partial class MunchCurrentGun : FsmStateAction
    {
        public FsmEvent rewardGivenEvent = new FsmEvent("reward"), noRewardEvent = new FsmEvent("no-reward");
        private GunberMuncherController m_muncher;
    }
    public partial class TossCurrentGunInPot : FsmStateAction
    {
        public FsmEvent SuccessEvent = new FsmEvent("success");
        private WitchCauldronController m_cauldron;
    }
}
namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private Action actionPersistence;
        partial void FinishNpcContribution(NpcGunPayment payment, bool uncertain)
        { if (actionPersistence != null) actionPersistence(); }

        private static T GunAction<T>(PlayerController player, Component owner) where T : FsmStateAction, new()
        {
            TalkDoerLite talk = new TalkDoerLite { TalkingPlayer = player };
            talk.gameObject.components[typeof(TalkDoerLite)] = talk;
            talk.gameObject.components[typeof(GunberMuncherController)] = owner as GunberMuncherController;
            talk.transform.parent = new Transform();
            talk.transform.parent.gameObject.components[typeof(WitchCauldronController)] = owner as WitchCauldronController;
            return new T { Owner = talk.gameObject };
        }

        private static void TestNpcGunActions()
        {
            Fresh();
            PlayerController p = Player(new Gun(50), new Gun(50));
            Gun selected = p.CurrentGun, spare = p.inventory.AllGuns[0];
            GunberMuncherController m = new GunberMuncherController();
            MunchCurrentGun a = GunAction<MunchCurrentGun>(p, m);
            a.OnEnter(); a.OnUpdate();
            Check(selected.destroyed && !spare.destroyed && a.Fsm.events.Count == 0,
                "extracted Muncher caller debits exact gun and waits for native processing");
            m.IsProcessing = false; m.ShouldGiveReward = true; a.OnUpdate(); a.OnUpdate();
            Check(a.Fsm.events.Count == 1 && a.Fsm.events[0] == a.rewardGivenEvent,
                "confirmed Muncher emits native ready event exactly once");
            a.OnExit();
            Check(Instance.npcGunActions.Count == 0, "native base OnExit releases action entry");

            Fresh(); p = Player(new Gun(51));
            m = new GunberMuncherController { ShouldGiveReward = true };
            a = GunAction<MunchCurrentGun>(p, m); a.OnEnter(); a.OnUpdate();
            Check(p.inventory.AllGuns.Count == 1 && a.Fsm.events.Count == 1 && a.Fsm.events[0] == a.noRewardEvent,
                "rejected Muncher cannot borrow old ShouldGiveReward");
            Fresh(); p = Player(new Gun(52)); m = new GunberMuncherController { IsProcessing = true };
            a = GunAction<MunchCurrentGun>(p, m); a.OnEnter(); a.OnUpdate();
            Check(a.Fsm.events.Count == 1 && a.Fsm.events[0] == a.noRewardEvent,
                "rejected Muncher does not wait on unrelated processing");
            Fresh(); p = Player(new Gun(53)); Instance.blocked = true;
            a = GunAction<MunchCurrentGun>(p, new GunberMuncherController()); a.OnEnter(); a.OnUpdate();
            Check(p.inventory.AllGuns.Count == 1 && a.Fsm.events.Count == 1 && a.Fsm.events[0] == a.noRewardEvent,
                "local admission refusal follows native no-reward branch");

            Fresh(); p = Player(new Gun(54)); m = new GunberMuncherController();
            a = GunAction<MunchCurrentGun>(p, m);
            Exception fault = new Exception("native-debit-callback");
            p.stats.callback = delegate { throw fault; };
            Exception error = Invoke(a.OnEnter);
            m.IsProcessing = false; m.ShouldGiveReward = true; a.OnUpdate();
            Check(ReferenceEquals(error, fault) && a.Fsm.events.Count == 1 && a.Fsm.events[0] == a.noRewardEvent,
                "uncertain native debit preserves exception and cannot claim ready");
            Check(npcGunActionCall == null && npcGunPayment == null, "both exceptional caller and payment scopes unwind");

            Fresh(); p = Player(new Gun(55)); m = new GunberMuncherController();
            a = GunAction<MunchCurrentGun>(p, m);
            Instance.actionPersistence = delegate { throw new Exception("receipt-observation-fault"); };
            a.OnEnter(); m.IsProcessing = false; m.ShouldGiveReward = true; a.OnUpdate();
            Check(p.inventory.AllGuns.Count == 0 && a.Fsm.events.Count == 1 && a.Fsm.events[0] == a.noRewardEvent,
                "finalization fault cannot acknowledge Muncher success or refund debit");

            Fresh(); p = Player(new Gun(56)); WitchCauldronController w = new WitchCauldronController();
            TossCurrentGunInPot b = GunAction<TossCurrentGunInPot>(p, w);
            b.OnEnter();
            Check(p.inventory.AllGuns.Count == 0 && w.rewards == 1 && b.Fsm.events.Count == 1
                && b.Fsm.events[0] == b.SuccessEvent && b.finishes == 1,
                "extracted Witch caller retains confirmed success and Finish");
            Fresh(); p = Player(new Gun(57)); w = new WitchCauldronController { IsGunInPot = true };
            b = GunAction<TossCurrentGunInPot>(p, w); b.OnEnter();
            Check(p.inventory.AllGuns.Count == 1 && b.Fsm.events.Count == 0 && b.finishes == 1,
                "rejected Witch caller finishes without success");
            Fresh(); p = Player(new Gun(58)); w = new WitchCauldronController();
            b = GunAction<TossCurrentGunInPot>(p, w);
            Instance.actionPersistence = delegate { throw new Exception("finalization-fault"); }; b.OnEnter();
            Check(p.inventory.AllGuns.Count == 0 && w.rewards == 1 && b.Fsm.events.Count == 0 && b.finishes == 1,
                "Witch native true alone cannot acknowledge an unconfirmed finalizer");

            for (int kind = 0; kind < 7; kind++)
            {
                Fresh(); p = Player(new Gun(60 + kind)); m = new GunberMuncherController();
                a = GunAction<MunchCurrentGun>(p, m); a.OnEnter();
                m.IsProcessing = false; m.ShouldGiveReward = true;
                if (kind == 0) Instance.sessionEpoch++;
                if (kind == 1) Instance.myFloor++;
                if (kind == 2) GameManager.Instance.Dungeon = new object();
                if (kind == 3) a.Fsm.ActiveState = new FsmState();
                if (kind == 4) a.Fsm.Active = false;
                if (kind == 5) a.Fsm = new Fsm();
                if (kind == 6) { Instance.ResetNpcGunActions(); Instance.sessionStarted = false; }
                a.OnUpdate();
                Check(a.Fsm.events.Count == 0, "late Muncher continuation invalidated " + kind);
            }
            Fresh(); p = Player(new Gun(70)); m = new GunberMuncherController();
            a = GunAction<MunchCurrentGun>(p, m);
            m.tossing = delegate { a.OnExit(); };
            a.OnEnter(); m.IsProcessing = false; m.ShouldGiveReward = true; a.OnUpdate();
            Check(a.Fsm.events.Count == 0 && Instance.npcGunActions.Count == 0,
                "OnExit during native debit invalidates its later continuation");

            Fresh(); p = Player(new Gun(71), new Gun(72)); m = new GunberMuncherController();
            a = GunAction<MunchCurrentGun>(p, m);
            m.tossing = delegate { a.OnEnter(); };
            a.OnEnter(); m.IsProcessing = false; m.ShouldGiveReward = true; a.OnUpdate();
            Check(p.inventory.AllGuns.Count == 1 && a.Fsm.events.Count == 1,
                "nested same-action OnEnter cannot debit twice or replace outer evidence");
            Fresh(); p = Player(new Gun(73), new Gun(74)); m = new GunberMuncherController();
            a = GunAction<MunchCurrentGun>(p, m); a.OnEnter(); a.OnExit();
            m.IsProcessing = false; m.ShouldGiveReward = true;
            a.OnEnter(); a.OnUpdate();
            Check(p.inventory.AllGuns.Count == 1 && a.Fsm.events.Count == 1 && a.Fsm.events[0] == a.noRewardEvent,
                "same state and action re-entry gets fresh evidence not prior success");

            Fresh(); p = Player(new Gun(75)); m = new GunberMuncherController();
            a = GunAction<MunchCurrentGun>(p, m);
            m.tossing = delegate {
                Instance.ObserveNpcActionPayment(new NpcGunPayment { plugin = Instance,
                    owner = new GunberMuncherController(), player = p }, true);
            };
            a.OnEnter(); m.IsProcessing = false; m.ShouldGiveReward = true; a.OnUpdate();
            Check(a.Fsm.events.Count == 1 && a.Fsm.events[0] == a.rewardGivenEvent,
                "foreign controller observation cannot replace exact action debit");

            Fresh(); p = Player(new Gun(76)); m = new GunberMuncherController();
            a = GunAction<MunchCurrentGun>(p, m); a.OnEnter();
            Instance.ResetNpcGunActions(); Instance.sessionStarted = false;
            a.OnEnter(); m.IsProcessing = false; m.ShouldGiveReward = true; a.OnUpdate();
            Check(a.Fsm.events.Count == 1 && a.Fsm.events[0] == a.rewardGivenEvent,
                "a new offline OnEnter restores native caller behavior");
            Check(Instance.retiredNpcGunActions.Count == 0, "new offline activation consumes its weak tombstone");
            Fresh(); p = Player(new Gun(77)); Instance.sessionStarted = false;
            b = GunAction<TossCurrentGunInPot>(p, new WitchCauldronController()); b.OnEnter();
            Check(b.Fsm.events.Count == 1 && b.finishes == 1, "offline Witch retains native success and Finish");

            Fresh(); p = Player(new Gun(79)); m = new GunberMuncherController();
            a = GunAction<MunchCurrentGun>(p, m);
            NpcGunActionEnterPrefix(a); Instance.ResetNpcGunActions(); Instance.sessionStarted = false;
            NpcMuncherActionDebit(m, p, a);
            Check(p.inventory.AllGuns.Count == 1 && m.m_first == null,
                "old online Muncher wrapper cannot become an offline debit after reset");
            Fresh(); p = Player(new Gun(80)); w = new WitchCauldronController();
            b = GunAction<TossCurrentGunInPot>(p, w);
            NpcGunActionEnterPrefix(b); Instance.ResetNpcGunActions(); Instance.sessionStarted = false;
            Check(!NpcWitchActionDebit(w, p, b) && p.inventory.AllGuns.Count == 1,
                "old online Witch wrapper cannot become an offline debit after reset");

            Fresh(); p = Player(new Gun(78));
            a = GunAction<MunchCurrentGun>(p, new GunberMuncherController());
            for (int index = 0; index < 256; index++) Instance.npcGunActions.Add(new MunchCurrentGun(), new NpcGunAction {
                epoch = Instance.sessionEpoch, floor = Instance.myFloor, dungeon = GameManager.Instance.Dungeon });
            a.OnEnter();
            Check(p.inventory.AllGuns.Count == 1 && Instance.errors == 1, "bounded live action capacity refuses before debit");

            for (int kind = 0; kind < 5; kind++)
            {
                Fresh(); p = Player(new Gun(81)); m = new GunberMuncherController();
                a = GunAction<MunchCurrentGun>(p, m); a.OnEnter();
                NpcGunAction held = Instance.npcGunActions[a];
                if (kind == 0) { m.IsProcessing = false; a.OnUpdate(); }
                if (kind == 1) Instance.sessionEpoch++;
                if (kind == 2) Instance.myFloor++;
                if (kind == 3) GameManager.Instance.Dungeon = new object();
                if (kind == 4) Instance.ResetNpcGunActions();
                Instance.PruneNpcGunActions();
                Check(Instance.npcGunActions.Count == 0 && held.closed && held.dungeon == null
                    && held.owner == null && held.player == null && held.payment == null,
                    "pruning releases closed or stale action references " + kind);
            }
            Fresh(); p = Player(new Gun(82)); m = new GunberMuncherController();
            a = GunAction<MunchCurrentGun>(p, m); a.OnEnter();
            Instance.PruneNpcGunActions();
            Check(Instance.npcGunActions.Count == 1 && !Instance.npcGunActions[a].closed,
                "pruning preserves the current pending action");
            Fresh();
            for (int index = 0; index < 300; index++)
            {
                p = Player(new Gun(83));
                m = new GunberMuncherController();
                a = GunAction<MunchCurrentGun>(p, m);
                a.OnEnter(); m.IsProcessing = false; a.OnUpdate();
            }
            Check(Instance.errors == 0 && Instance.npcGunActions.Count == 1,
                "closed actions never exhaust the next enqueue capacity");

            Fresh();
            WeakReference[] retired = RetireCollectibleNpcGunAction();
            GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
            bool released = true;
            for (int index = 0; index < retired.Length; index++) released &= !retired[index].IsAlive;
            Check(released, "retired tombstones do not strongly retain action dungeon owner player or entry");
            Instance.PruneNpcGunActions();
            Check(Instance.retiredNpcGunActions.Count == 0 && Instance.npcGunActionPruneScratch.Count == 0,
                "pruning removes collected weak tombstones and releases scratch keys");

            MethodInfo enter = AccessTools.Method(typeof(MunchCurrentGun), "OnEnter");
            MethodInfo toss = AccessTools.Method(typeof(GunberMuncherController), "TossPlayerEquippedGun");
            Check(Invoke(delegate { NpcGunActionDebitTranspiler(new CodeInstruction[0], enter); }) is InvalidOperationException,
                "missing native caller debit refuses patch");
            Check(Invoke(delegate { NpcGunActionDebitTranspiler(new[] { new CodeInstruction(OpCodes.Callvirt, toss),
                new CodeInstruction(OpCodes.Callvirt, toss) }, enter); }) is InvalidOperationException,
                "ambiguous native caller debit refuses patch");
            CodeInstruction instruction = new CodeInstruction(OpCodes.Callvirt, toss);
            instruction.labels.Add(new DynamicMethod("actionLabel", typeof(void), Type.EmptyTypes).GetILGenerator().DefineLabel());
            instruction.blocks.Add(new ExceptionBlock(ExceptionBlockType.BeginExceptionBlock));
            instruction.blocks.Add(new ExceptionBlock(ExceptionBlockType.EndExceptionBlock));
            List<CodeInstruction> il = new List<CodeInstruction>(NpcGunActionDebitTranspiler(new[] { instruction }, enter));
            Check(il.Count == 2 && il[0].opcode == OpCodes.Ldarg_0 && il[0].labels.Count == 1
                && il[0].blocks[0].blockType == ExceptionBlockType.BeginExceptionBlock
                && il[1].blocks[0].blockType == ExceptionBlockType.EndExceptionBlock
                && instruction.labels.Count == 1 && instruction.blocks.Count == 2,
                "caller replacement preserves branch and exception boundaries without mutating input");
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static WeakReference[] RetireCollectibleNpcGunAction()
        {
            var action = new MunchCurrentGun();
            var dungeon = new object();
            var owner = new GunberMuncherController();
            var player = new PlayerController();
            var entry = new NpcGunAction { plugin = Instance, action = action, fsm = action.Fsm,
                state = action.Fsm.ActiveState, dungeon = dungeon, owner = owner, player = player,
                epoch = Instance.sessionEpoch, floor = Instance.myFloor };
            Instance.npcGunActions.Add(action, entry);
            Instance.ResetNpcGunActions();
            return new[] { new WeakReference(action), new WeakReference(dungeon), new WeakReference(owner),
                new WeakReference(player), new WeakReference(entry) };
        }
    }
}
