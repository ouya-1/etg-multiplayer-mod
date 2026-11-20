using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using EtgMultiplayer;

namespace HarmonyLib
{
    public static class AccessTools
    {
        public static FieldInfo Field(Type owner, string name)
        {
            return owner.GetField(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        }
    }
}

public sealed class BehaviorSpeculator
{
    public IList OverrideBehaviors = new ArrayList(), TargetBehaviors = new ArrayList();
    public IList MovementBehaviors = new ArrayList(), AttackBehaviors = new ArrayList(), OtherBehaviors = new ArrayList();
}

public sealed class AttackBehaviorGroup
{
    public sealed class AttackGroupItem { public object Behavior; }
    public IList AttackBehaviors = new ArrayList();
}

public sealed class BloodbulonController { public int m_state; public bool m_isTransitioning; }
public sealed class TBulonController { public int m_state; }
public sealed class ShelletonRespawnController { public int m_state; }
public sealed class GripMasterController { public bool m_isEnemy; }
public sealed class TransformBehavior { public int m_state; }
public sealed class KeybulletFleeBehavior { public int m_state; }
public sealed class SpecRigidbody { public bool CollideWithOthers = true; }

public sealed partial class AIActor
{
    public UnityEngine.GameObject gameObject = new UnityEngine.GameObject();
    public BehaviorSpeculator behaviorSpeculator = new BehaviorSpeculator();
    public SpecRigidbody specRigidbody = new SpecRigidbody();
    public bool IsGone;
    public int GuidReads;
    public string EnemyGuid { get { GuidReads++; return "fixture-keybullet"; } }
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        public static EtgMultiplayerPlugin Instance;
        private bool hosting, sessionStarted = true;
        private bool IsClient { get { return !hosting; } }
        private const byte ProtocolRevision = 255;
        private readonly List<byte[]> packets = new List<byte[]>();

        private bool BroadcastWorldPacket(byte[] data) { packets.Add(data); return true; }

        private static EnemyFormWire.Record FormRecord(ushort id, byte sequence, byte state, byte flags)
        {
            return new EnemyFormWire.Record { id = id, seq = sequence, adapter = EnemyFormWire.AdapterKeybullet,
                state = state, flags = flags };
        }

        private void Deliver(params EnemyFormWire.Record[] records)
        {
            HandleEnemyForm(EnemyFormWire.Build(ProtocolRevision, records, 0, records.Length));
        }

        private void CaseStaleFade()
        {
            AIActor actor = Actor(1, "OriginalShader", 0.3f);
            Register(actor);
            actor.spriteAnimator.clipTime = 15f;
            EnemyFormWire.Record disappearing = FormRecord(1, 12, 3, 6);
            Deliver(disappearing);
            Check(Near(actor.sprite.color.a, 0.375f), "new disappearance reaches real fade implementation");
            int reads = actor.sprite.renderer.MaterialReads;
            Deliver(FormRecord(1, 11, 2, 0));
            Check(actor.IsGone && !actor.specRigidbody.CollideWithOthers, "stale form cannot restore visibility or collision");
            Check(actor.sprite.renderer.material.shader.name == KeybulletBlendShader, "stale form cannot restore the pre-fade shader");
            Check(Near(actor.sprite.color.a, 0.375f) && Near(actor.ShadowObject.Sprite.color.a, 0.375f), "stale form cannot restore body or shadow alpha");
            Check(Near(actor.sprite.HeightOffGround, 1f) && keybulletFades[1].applied, "stale form cannot cancel raised fading state");
            Check(enemyFormApplied == 1 && enemyFormReceived == 2, "stale form is received but not applied");
            Check(actor.sprite.renderer.MaterialReads == reads + 1, "stale form never enters material application");
            Deliver(FormRecord(1, 13, 2, 0));
            Check(!actor.IsGone && actor.specRigidbody.CollideWithOthers, "newer retreat restores visibility and collision");
            Check(actor.sprite.renderer.material.shader.name == "OriginalShader" && Near(actor.sprite.color.a, 1f), "newer retreat still restores original material and alpha");
        }

        private void CaseSameSequenceRefresh()
        {
            AIActor actor = Actor(2, "OriginalShader", 0.3f);
            Register(actor);
            actor.spriteAnimator.clipTime = 10f;
            EnemyFormWire.Record record = FormRecord(2, 1, 3, 6);
            Deliver(record);
            actor.IsGone = false;
            actor.specRigidbody.CollideWithOthers = true;
            actor.sprite.renderer.material.shader = new UnityEngine.Shader("DriftShader");
            actor.sprite.color = new UnityEngine.Color(1f);
            actor.ShadowObject.Sprite.color = new UnityEngine.Color(1f);
            actor.sprite.HeightOffGround = 0.3f;
            actor.spriteAnimator.clipTime = 15f;
            Deliver(record);
            Check(enemyFormApplied == 2, "same sequence remains a usable periodic refresh");
            Check(actor.IsGone && !actor.specRigidbody.CollideWithOthers, "same sequence repairs visibility and collision drift");
            Check(actor.sprite.renderer.material.shader.name == KeybulletBlendShader && Near(actor.sprite.HeightOffGround, 1f), "same sequence repairs shader and height drift");
            Check(Near(actor.sprite.color.a, 0.375f) && Near(actor.ShadowObject.Sprite.color.a, 0.375f), "same sequence repairs body and shadow at current clip phase");
        }

        private void CaseBeforeActor()
        {
            Deliver(FormRecord(3, 100, 3, 6));
            enemyStates[4] = null;
            Deliver(FormRecord(4, 100, 3, 6));
            enemyStates[5] = new EnemyState();
            Deliver(FormRecord(5, 100, 3, 6));
            for (ushort entity = 3; entity <= 5; entity++)
            {
                AIActor actor = Actor(entity, "OriginalShader", 0.3f);
                Register(actor);
                Deliver(FormRecord(entity, 99, 3, 6));
                Check(actor.IsGone && Near(actor.sprite.HeightOffGround, 1f), "unbound record did not consume sequence for entity " + entity);
            }
            Check(enemyFormUnknown == 3 && enemyFormApplied == 3, "missing and null actor rows retain existing counters");
            Deliver(FormRecord(6, 7, 3, 6));
            AIActor late = Actor(6, "OriginalShader", 0.3f);
            Register(late);
            Deliver(FormRecord(6, 7, 3, 6));
            Check(late.IsGone && keybulletFades[6].applied, "entity binding accepts same-sequence retransmission");
        }

        private void CasePerEntityAndBatchOrder()
        {
            AIActor first = Actor(7, "FirstShader", 0.3f);
            AIActor second = Actor(8, "SecondShader", 0.3f);
            Register(first);
            Register(second);
            Deliver(FormRecord(7, 100, 3, 6), FormRecord(8, 1, 3, 6), FormRecord(7, 99, 2, 0));
            Check(first.IsGone && second.IsGone, "entities use separate sequence watermarks within a batch");
            Check(enemyFormApplied == 2, "out-of-order row in the same batch is rejected");
            Deliver(FormRecord(7, 101, 2, 0), FormRecord(8, 2, 2, 0));
            Check(!first.IsGone && !second.IsGone && enemyFormApplied == 4, "both entities accept their next state independently");
        }

        private void CaseWrapAndClear()
        {
            AIActor actor = Actor(9, "OriginalShader", 0.3f);
            Register(actor);
            Deliver(FormRecord(9, 254, 2, 0));
            Deliver(FormRecord(9, 255, 2, 0));
            Deliver(FormRecord(9, 1, 3, 6));
            Check(actor.IsGone && enemyFormApplied == 3, "255 to 1 sequence wrap advances");
            Deliver(FormRecord(9, 255, 2, 0));
            Check(actor.IsGone && enemyFormApplied == 3, "pre-wrap late packet cannot undo post-wrap state");
            Deliver(FormRecord(9, 100, 3, 6));
            ClearEnemyForm();
            ClearKeybulletFades();
            enemyStates.Clear();
            AIActor replacement = Actor(9, "ReplacementShader", 0.6f);
            Register(replacement);
            Deliver(FormRecord(9, 1, 3, 6));
            Check(replacement.IsGone && keybulletFades[9].applied, "floor clear permits restarted sequence and entity id");
        }

        private void CaseUnknownState()
        {
            AIActor actor = Actor(10, "OriginalShader", 0.3f);
            Register(actor);
            Deliver(FormRecord(10, 100, 4, 6));
            Deliver(FormRecord(10, 99, 3, 6));
            Check(actor.IsGone && enemyFormUnknown == 1 && enemyFormApplied == 1, "unknown form state does not consume watermark");
        }

        private void CaseTraceBudget(bool host)
        {
            hosting = host;
            AIActor actor = Actor(11, "OriginalShader", 0.3f);
            actor.behaviorSpeculator.MovementBehaviors.Add(new KeybulletFleeBehavior { m_state = 3 });
            Register(actor);
            enemyFormTraceMode = 0;
            enemyFormTraceLines = 511;
            UnityEngine.Time.unscaledTime = 10f;
            if (host) TickEnemyForm(); else Deliver(FormRecord(11, 1, 3, 6));
            Check(logs.Count == 1 && actor.GuidReads > 0 && enemyFormTraceLines == 512, "last default trace is still emitted: host=" + host);
            actor.GuidReads = 0;
            UnityEngine.Time.unscaledTime = 11f;
            if (host) TickEnemyForm(); else Deliver(FormRecord(11, 1, 3, 6));
            Check(actor.GuidReads == 0 && logs.Count == 1, "exhausted trace budget skips formatting: host=" + host);
            Check(host ? packets.Count == 2 : enemyFormApplied == 2, "exhausted trace budget preserves form traffic: host=" + host);
            enemyFormTraceMode = 1;
            UnityEngine.Time.unscaledTime = 12f;
            if (host) TickEnemyForm(); else Deliver(FormRecord(11, 1, 3, 6));
            Check(actor.GuidReads > 0 && logs.Count == 2 && enemyFormTraceLines == 513, "explicit trace bypasses budget: host=" + host);
            enemyFormTraceMode = 0;
        }

        public static int RunFormReceiveTests()
        {
            enemyFormTraceMode = 0;
            var stale = new EtgMultiplayerPlugin(); stale.Run("stale fade", stale.CaseStaleFade);
            var refresh = new EtgMultiplayerPlugin(); refresh.Run("same sequence", refresh.CaseSameSequenceRefresh);
            var missing = new EtgMultiplayerPlugin(); missing.Run("before actor", missing.CaseBeforeActor);
            var batch = new EtgMultiplayerPlugin(); batch.Run("per entity batch", batch.CasePerEntityAndBatchOrder);
            var wrap = new EtgMultiplayerPlugin(); wrap.Run("wrap and clear", wrap.CaseWrapAndClear);
            var unknown = new EtgMultiplayerPlugin(); unknown.Run("unknown state", unknown.CaseUnknownState);
            var tx = new EtgMultiplayerPlugin(); tx.Run("tx trace budget", delegate { tx.CaseTraceBudget(true); });
            var rx = new EtgMultiplayerPlugin(); rx.Run("rx trace budget", delegate { rx.CaseTraceBudget(false); });
            Console.WriteLine("Enemy form receive: " + checks + " checks, " + failures + " failures.");
            return failures == 0 ? 0 : 1;
        }
    }
}

public static class EnemyFormReceiveTestsRunner
{
    public static int Main() { return EtgMultiplayerPlugin.RunFormReceiveTests(); }
}
