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
public sealed class WizardSpinShootBehavior
{
    private enum SpinShootState { None, Spawn, Prefire, Fire }
    private SpinShootState m_state;
    private bool m_isCharmed;
}
public sealed class PixelCollider { public bool Enabled; }
public sealed class SpecRigidbody
{
    public bool CollideWithOthers = true;
    public List<PixelCollider> PixelColliders = new List<PixelCollider> {
        new PixelCollider { Enabled = true }, new PixelCollider { Enabled = true }, new PixelCollider() };
}
public sealed class DisplacedImageController { }

public sealed partial class AIActor
{
    public BehaviorSpeculator behaviorSpeculator = new BehaviorSpeculator();
    public SpecRigidbody specRigidbody = new SpecRigidbody();
    public bool IsGone;
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        public static EtgMultiplayerPlugin Instance;
        private bool hosting, sessionStarted = true;
        private bool verboseLogs = false;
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
            verboseLogs = true;
            AIActor actor = Actor(11, "OriginalShader", 0.3f);
            actor.behaviorSpeculator.MovementBehaviors.Add(new KeybulletFleeBehavior { m_state = 3 });
            Register(actor);
            enemyFormTraceMode = 0;
            enemyFormTraceLines = 511;
            UnityEngine.Time.unscaledTime = 10f;
            if (host) TickEnemyForm(); else Deliver(FormRecord(11, 1, 3, 6));
            Check(logs.Count == 1 && actor.GuidReads > 0 && enemyFormTraceLines == 512, "last verbose trace is still emitted: host=" + host);
            actor.GuidReads = 0;
            UnityEngine.Time.unscaledTime = 11f;
            if (host) TickEnemyForm(); else Deliver(FormRecord(11, 1, 3, 6));
            Check(actor.GuidReads == 0 && logs.Count == 1, "exhausted trace budget skips formatting: host=" + host);
            Check(host ? packets.Count == 2 : enemyFormApplied == 2, "exhausted trace budget preserves form traffic: host=" + host);
            verboseLogs = false;
            enemyFormTraceMode = 1;
            UnityEngine.Time.unscaledTime = 12f;
            if (host) TickEnemyForm(); else Deliver(FormRecord(11, 1, 3, 6));
            Check(actor.GuidReads > 0 && logs.Count == 2 && enemyFormTraceLines == 513, "explicit trace bypasses budget: host=" + host);
            enemyFormTraceMode = 0;
        }

        private void CaseGripMasterFlags()
        {
            hosting = true;
            AIActor authority = Actor(12, "GripShader", 0.3f);
            var grip = new GripMasterController();
            authority.gameObject.Component = grip;
            authority.IsGone = true;
            authority.specRigidbody.CollideWithOthers = false;
            Register(authority);
            UnityEngine.Time.unscaledTime = 20f;
            TickEnemyForm();
            Check(packets.Count == 1, "GripMaster Start produces a form packet");
            EnemyFormWire.Record first;
            Check(EnemyFormWire.TryRead(packets[0], 0, out first)
                && first.adapter == EnemyFormWire.AdapterGripMaster && first.state == 0,
                "GripMaster Start is sampled through its native controller");
            Check((first.flags & EnemyFormWire.FlagHidden) != 0
                && (first.flags & EnemyFormWire.FlagNoCollision) != 0,
                "GripMaster Start carries gone and disabled collision");

            var receiver = new EtgMultiplayerPlugin();
            AIActor replica = Actor(12, "GripShader", 0.3f);
            replica.IsGone = true;
            replica.specRigidbody.CollideWithOthers = false;
            receiver.Register(replica);
            receiver.HandleEnemyForm(packets[0]);
            Check(replica.IsGone && !replica.specRigidbody.CollideWithOthers,
                "GripMaster form cannot undo the hidden non-colliding root pose");

            UnityEngine.Time.unscaledTime = 21f;
            TickEnemyForm();
            receiver.HandleEnemyForm(packets[1]);
            Check(replica.IsGone && !replica.specRigidbody.CollideWithOthers,
                "GripMaster periodic refresh preserves native Start state");

            grip.m_isEnemy = true;
            authority.IsGone = false;
            authority.specRigidbody.CollideWithOthers = true;
            UnityEngine.Time.unscaledTime = 21.2f;
            TickEnemyForm();
            EnemyFormWire.Record ended;
            Check(EnemyFormWire.TryRead(packets[2], 0, out ended) && ended.state == 1
                && ended.flags == 0 && ended.seq != first.seq,
                "GripMaster End carries the visible colliding enemy state");
            receiver.HandleEnemyForm(packets[2]);
            Check(!replica.IsGone && replica.specRigidbody.CollideWithOthers,
                "GripMaster End restores visibility and collision on receiver");
            receiver.HandleEnemyForm(packets[0]);
            Check(!replica.IsGone && replica.specRigidbody.CollideWithOthers,
                "late GripMaster Start cannot override accepted End");
            Check(receiver.keybulletFades.Count == 0,
                "GripMaster replay creates no unrelated Keybullet material state");
        }

        private void CaseGripMasterFlagOnlyChanges()
        {
            hosting = true;
            AIActor authority = Actor(13, "GripShader", 0.3f);
            authority.gameObject.Component = new GripMasterController();
            Register(authority);
            byte[] combinations = { 0, EnemyFormWire.FlagHidden,
                (byte)(EnemyFormWire.FlagHidden | EnemyFormWire.FlagNoCollision), EnemyFormWire.FlagNoCollision, 0 };
            byte previous = 0;
            for (int index = 0; index < combinations.Length; index++)
            {
                byte expected = combinations[index];
                authority.IsGone = (expected & EnemyFormWire.FlagHidden) != 0;
                authority.specRigidbody.CollideWithOthers = (expected & EnemyFormWire.FlagNoCollision) == 0;
                UnityEngine.Time.unscaledTime = 30f + index * 0.11f;
                TickEnemyForm();
                Check(packets.Count == index + 1,
                    "GripMaster flag-only change sends before refresh: " + index);
                EnemyFormWire.Record record;
                Check(EnemyFormWire.TryRead(packets[packets.Count - 1], 0, out record)
                    && record.state == 0 && record.flags == expected,
                    "GripMaster samples hidden and collision independently: " + index);
                Check(record.seq != previous, "GripMaster flag-only change advances sequence: " + index);
                previous = record.seq;
            }
        }

        private void CaseFormPresenceFlags(byte adapter)
        {
            hosting = true;
            AIActor authority = Actor(14, "FormShader", 0.3f);
            if (adapter == EnemyFormWire.AdapterBloodbulon)
                authority.gameObject.Component = new BloodbulonController { m_isTransitioning = true };
            else if (adapter == EnemyFormWire.AdapterTBulon)
                authority.gameObject.Component = new TBulonController { m_state = 1 };
            else if (adapter == EnemyFormWire.AdapterShelleton)
                authority.gameObject.Component = new ShelletonRespawnController();
            else
                authority.behaviorSpeculator.MovementBehaviors.Add(new KeybulletFleeBehavior());
            Register(authority);
            var receiver = new EtgMultiplayerPlugin();
            AIActor replica = Actor(14, "FormShader", 0.3f);
            receiver.Register(replica);
            byte transition = adapter == EnemyFormWire.AdapterBloodbulon || adapter == EnemyFormWire.AdapterTBulon
                ? EnemyFormWire.FlagTransitioning : (byte)0;
            byte[] presence = { 6, 6, 4, 2, 0 };
            byte previousSequence = 0;
            for (int index = 0; index < presence.Length; index++)
            {
                authority.IsGone = (presence[index] & EnemyFormWire.FlagHidden) != 0;
                authority.specRigidbody.CollideWithOthers = (presence[index] & EnemyFormWire.FlagNoCollision) == 0;
                replica.IsGone = authority.IsGone;
                replica.specRigidbody.CollideWithOthers = authority.specRigidbody.CollideWithOthers;
                UnityEngine.Time.unscaledTime = index == 0 ? 40f : 41f + (index - 1) * 0.11f;
                TickEnemyForm();
                Check(packets.Count == index + 1,
                    "form presence change or periodic refresh publishes adapter=" + adapter + " step=" + index);
                EnemyFormWire.Record record;
                Check(EnemyFormWire.TryRead(packets[packets.Count - 1], 0, out record)
                    && record.adapter == adapter && (record.flags & EnemyFormWire.FlagMask) == (presence[index] | transition),
                    "form samples presence without discarding transition adapter=" + adapter + " step=" + index);
                Check(index == 1 ? record.seq == previousSequence : record.seq != previousSequence,
                    "form presence refresh preserves sequence; changed flags advance it adapter=" + adapter + " step=" + index);
                receiver.HandleEnemyForm(packets[packets.Count - 1]);
                Check(replica.IsGone == authority.IsGone
                    && replica.specRigidbody.CollideWithOthers == authority.specRigidbody.CollideWithOthers,
                    "form cannot contradict authoritative root presence adapter=" + adapter + " step=" + index);
                Check(receiver.keybulletFades.Count == 0,
                    "presence-only form does not start a material fade adapter=" + adapter + " step=" + index);
                previousSequence = record.seq;
            }
        }

        private void CaseShelletonHitboxes()
        {
            hosting = true;
            var host = Actor(15, "Shelleton", 0.3f);
            var form = new ShelletonRespawnController();
            host.gameObject.Component = form;
            Register(host);
            var receiver = new EtgMultiplayerPlugin();
            var replica = Actor(15, "Shelleton", 0.3f);
            replica.gameObject.Component = new ShelletonRespawnController();
            receiver.Register(replica);
            var boxes = replica.specRigidbody.PixelColliders;
            boxes[0].Enabled = false; // Sentinel: D4 must not touch the movement collider.

            // ShelletonRespawnController changes both EnemyHitBox entries; both regen paths use state 1.
            // From enemies_base_001, local (32,42) is in body [20,46)x[16,54), not skull [24,40)x[15,30).
            bool[] body = { true, false, false, true };
            bool[] skull = { false, true, false, false };
            byte[] states = { 0, 1, 1, 0 };
            byte previous = 0;
            byte[] ordinaryRegen = null;
            for (int step = 0; step < states.Length; step++)
            {
                form.m_state = states[step];
                host.specRigidbody.PixelColliders[1].Enabled = body[step];
                host.specRigidbody.PixelColliders[2].Enabled = skull[step];
                UnityEngine.Time.unscaledTime = 70f + step * 0.12f;
                int before = packets.Count;
                TickEnemyForm();
                Check(packets.Count == before + 1, "Shelleton publishes each change before refresh, step " + step);
                byte[] packet = packets[packets.Count - 1];
                EnemyFormWire.Record row;
                Check(EnemyFormWire.TryRead(packet, 0, out row) && row.adapter == EnemyFormWire.AdapterShelleton
                    && row.state == states[step] && row.seq != previous, "Shelleton changed sample advances sequence, step " + step);
                previous = row.seq;
                receiver.HandleEnemyForm(packet);
                Check(boxes[1].Enabled == body[step] && boxes[2].Enabled == skull[step],
                    "Shelleton replica matches body and skull, step " + step);
                Check(!boxes[0].Enabled && replica.specRigidbody.CollideWithOthers, "independent root and movement collider, step " + step);
                if (step == 1) ordinaryRegen = packet;
                if (step == 2)
                {
                    receiver.HandleEnemyForm(ordinaryRegen);
                    Check(!boxes[1].Enabled && !boxes[2].Enabled, "stale ordinary regen cannot re-enable pit skull");
                }
            }
            boxes[1].Enabled = false;
            boxes[2].Enabled = true;
            int sent = packets.Count;
            UnityEngine.Time.unscaledTime = 71.1f;
            TickEnemyForm();
            EnemyFormWire.Record refresh;
            byte[] latest = packets[packets.Count - 1];
            Check(packets.Count == sent + 1 && EnemyFormWire.TryRead(latest, 0, out refresh) && refresh.seq == previous,
                "Shelleton stable refresh is sent with the same sequence");
            receiver.HandleEnemyForm(latest);
            Check(boxes[1].Enabled && !boxes[2].Enabled, "same-sequence refresh repairs body and skull drift");

            // Raw legacy wire255 record: state 1 had no indication whether the skull was enabled.
            boxes[1].Enabled = true;
            boxes[2].Enabled = true;
            receiver.HandleEnemyForm(new byte[] { 0x45,0x54,0x47,0x4d, 0xd4,1,255,0, 15,0,3,1,4,20,0,0 });
            Check(!replica.specRigidbody.CollideWithOthers && boxes[1].Enabled && boxes[2].Enabled,
                "legacy Shelleton row still applies root flags without rewriting hitboxes");
        }

        private void CaseDisplacerFadePair()
        {
            hosting = true;
            AIActor host = Actor(0, "DisplacerShader", 0.3f);
            host.EnemyGuidValue = "45192ff6d6cb43ed8f1a874ab6bef316";
            host.procedurallyOutlined = true;
            host.sprite.hasOutline = true;
            host.sprite.usesOverrideMaterial = true;
            host.renderer.material.SetFloat("_DisplacerFade", 0.9f);
            host.renderer.sharedMaterial.SetFloat("_DisplacerFade", 0.9f);
            UnityEngine.Color hostShadowColor = host.ShadowObject.Sprite.color;
            hostShadowColor.a = 0.4f;
            host.ShadowObject.Sprite.color = hostShadowColor;
            Register(host);
            AIActor image = Actor(12, "DisplacerShader", 0.3f);
            image.EnemyGuidValue = host.EnemyGuidValue;
            image.gameObject.Component = new DisplacedImageController();
            image.procedurallyOutlined = true;
            image.sprite.hasOutline = true;
            image.sprite.usesOverrideMaterial = true;
            image.renderer.material.SetFloat("_DisplacerFade", 0.6f);
            image.renderer.sharedMaterial.SetFloat("_DisplacerFade", 0.6f);
            UnityEngine.Color imageShadowColor = image.ShadowObject.Sprite.color;
            imageShadowColor.a = 0.6f;
            image.ShadowObject.Sprite.color = imageShadowColor;
            Register(image);

            AIActor unrelated = Actor(13, "DisplacerShader", 0.3f);
            Register(unrelated);

            UnityEngine.Time.unscaledTime = 50f;
            TickEnemyForm();
            Check(packets.Count == 1 && packets[0][5] == 2,
                "Displacer body and image publish independent per-entity visual state");
            EnemyFormWire.Record imageRecord, hostRecord;
            Check(EnemyFormWire.TryRead(packets[0], 0, out hostRecord)
                && hostRecord.id == 0 && hostRecord.adapter == EnemyFormWire.AdapterDisplacer
                && hostRecord.state == 153 && hostRecord.shadowAlpha == 102
                && (hostRecord.flags & EnemyFormWire.FlagDisplacerOverrideMaterial) != 0
                && (hostRecord.flags & EnemyFormWire.FlagDisplacerOutline) != 0,
                "host record carries its rendered fade and shadow alpha at legal ID zero");
            Check(EnemyFormWire.TryRead(packets[0], 1, out imageRecord)
                && imageRecord.id == 12 && imageRecord.adapter == EnemyFormWire.AdapterDisplacer
                && imageRecord.state == 102 && imageRecord.shadowAlpha == 153
                && (imageRecord.flags & EnemyFormWire.FlagDisplacerOverrideMaterial) != 0
                && (imageRecord.flags & EnemyFormWire.FlagDisplacerOutline) != 0,
                "image record carries native shader fade, shadow alpha, material override, and outline");

            EtgMultiplayerPlugin receiver = new EtgMultiplayerPlugin();
            AIActor remoteHost = Actor(0, "DisplacerShader", 0.3f);
            remoteHost.EnemyGuidValue = host.EnemyGuidValue;
            remoteHost.procedurallyOutlined = true;
            remoteHost.sprite.renderer.sharedMaterial = remoteHost.renderer.material;
            AIActor remoteImage = Actor(12, "DisplacerShader", 0.3f);
            remoteImage.EnemyGuidValue = host.EnemyGuidValue;
            remoteImage.procedurallyOutlined = true;
            remoteImage.sprite.renderer.sharedMaterial = remoteImage.renderer.material;
            receiver.Register(remoteHost);
            receiver.Register(remoteImage);
            receiver.HandleEnemyForm(packets[0]);
            Check(Near(remoteImage.renderer.material.GetFloat("_DisplacerFade"), 0.6f)
                && remoteImage.sprite.usesOverrideMaterial && Near(remoteImage.ShadowObject.Sprite.color.a, 0.6f)
                && remoteImage.sprite.hasOutline && receiver.enemyStates[12].displacerImage,
                "image applies sampled shader fade, override state, shadow alpha, and outline");
            Check(Near(remoteHost.renderer.material.GetFloat("_DisplacerFade"), 0.9f)
                && remoteHost.sprite.usesOverrideMaterial && Near(remoteHost.ShadowObject.Sprite.color.a, 0.4f)
                && remoteHost.sprite.hasOutline,
                "host applies its sampled fade, shadow alpha, material override, and outline");

            UnityEngine.Material recreatedOutline = new UnityEngine.Material();
            remoteHost.sprite.renderer.sharedMaterial = recreatedOutline;
            receiver.Deliver(hostRecord);
            Check(recreatedOutline.ColorWrites == 1 && recreatedOutline.IsKeywordEnabled("EXCLUDE_INTERIOR")
                && !recreatedOutline.IsKeywordEnabled("INCLUDE_INTERIOR"),
                "a replacement Displacer outline material receives its own native style");

            UnityEngine.Material priorMaterial = remoteHost.renderer.material;
            byte staleSequence = hostRecord.seq == 1 ? (byte)255 : (byte)(hostRecord.seq - 1);
            receiver.Deliver(new EnemyFormWire.Record { id = 0, adapter = EnemyFormWire.AdapterDisplacer,
                state = 0, shadowAlpha = 255, flags = EnemyFormWire.FlagDisplacerOutline, seq = staleSequence });
            Check(Near(priorMaterial.GetFloat("_DisplacerFade"), 0.9f)
                && Near(remoteHost.ShadowObject.Sprite.color.a, 0.4f), "stale host fade cannot restore the replica early");

            host.renderer.material.SetFloat("_DisplacerFade", 0.075f);
            host.renderer.sharedMaterial.SetFloat("_DisplacerFade", 0.075f);
            host.sprite.hasOutline = false;
            hostShadowColor = host.ShadowObject.Sprite.color;
            hostShadowColor.a = 0.95f;
            host.ShadowObject.Sprite.color = hostShadowColor;
            image.renderer.material.SetFloat("_DisplacerFade", 1.275f);
            image.renderer.sharedMaterial.SetFloat("_DisplacerFade", 1.275f);
            imageShadowColor = image.ShadowObject.Sprite.color;
            imageShadowColor.a = 0.15f;
            image.ShadowObject.Sprite.color = imageShadowColor;
            UnityEngine.Time.unscaledTime = 50.11f;
            TickEnemyForm();
            Check(packets.Count == 2 && packets[1][5] == 2,
                "per-entity updates carry the native maximum image clamp and host visual");
            receiver.HandleEnemyForm(packets[1]);
            Check(Near(remoteImage.renderer.material.GetFloat("_DisplacerFade"), (217f / 255f) * 1.5f)
                && Near(remoteImage.ShadowObject.Sprite.color.a, 38f / 255f),
                "image material and shadow preserve their separately sampled 0.85 clamp");
            Check(Near(remoteHost.renderer.material.GetFloat("_DisplacerFade"), (13f / 255f) * 1.5f)
                && Near(remoteHost.ShadowObject.Sprite.color.a, 242f / 255f)
                && !remoteHost.sprite.hasOutline,
                "host independently applies shader, shadow, and outline removal");

            image.renderer.material.SetFloat("_DisplacerFade", 0f);
            image.renderer.sharedMaterial.SetFloat("_DisplacerFade", 0f);
            image.sprite.usesOverrideMaterial = false;
            imageShadowColor = image.ShadowObject.Sprite.color;
            imageShadowColor.a = 1f;
            image.ShadowObject.Sprite.color = imageShadowColor;
            host.renderer.material.SetFloat("_DisplacerFade", 0f);
            host.renderer.sharedMaterial.SetFloat("_DisplacerFade", 0f);
            host.sprite.hasOutline = true;
            host.sprite.usesOverrideMaterial = false;
            hostShadowColor = host.ShadowObject.Sprite.color;
            hostShadowColor.a = 1f;
            host.ShadowObject.Sprite.color = hostShadowColor;
            UnityEngine.Time.unscaledTime = 50.22f;
            TickEnemyForm();
            Check(packets.Count == 3 && packets[2][5] == 2,
                "native host unlink/reset is published while both enemy IDs remain registered");
            receiver.HandleEnemyForm(packets[2]);
            Check(Near(remoteHost.renderer.material.GetFloat("_DisplacerFade"), 0f)
                && !remoteHost.sprite.usesOverrideMaterial && Near(remoteHost.ShadowObject.Sprite.color.a, 1f)
                && remoteHost.sprite.hasOutline
                && Near(remoteImage.renderer.material.GetFloat("_DisplacerFade"), 0f)
                && !remoteImage.sprite.usesOverrideMaterial && Near(remoteImage.ShadowObject.Sprite.color.a, 1f),
                "native host/image unlink reset restores both rendered entities");

            EnemyFormWire.Record resetHost = new EnemyFormWire.Record(), resetImage = new EnemyFormWire.Record();
            Check(EnemyFormWire.TryRead(packets[2], 0, out resetHost)
                && EnemyFormWire.TryRead(packets[2], 1, out resetImage), "Displacer reset records remain decodable");
            UnityEngine.Time.unscaledTime = 51.22f;
            TickEnemyForm();
            EnemyFormWire.Record refreshHost, refreshImage;
            Check(packets.Count == 4 && packets[3][5] == 2
                && EnemyFormWire.TryRead(packets[3], 0, out refreshHost)
                && EnemyFormWire.TryRead(packets[3], 1, out refreshImage)
                && refreshHost.seq == resetHost.seq && refreshHost.state == 0 && refreshHost.shadowAlpha == 255
                && refreshImage.seq == resetImage.seq && refreshImage.state == 0 && refreshImage.shadowAlpha == 255,
                "stable Displacer reset and shadow alpha are retained in the periodic refresh");
            receiver.HandleEnemyForm(packets[3]);
            Check(Near(remoteHost.renderer.material.GetFloat("_DisplacerFade"), 0f)
                && Near(remoteHost.ShadowObject.Sprite.color.a, 1f)
                && Near(remoteImage.renderer.material.GetFloat("_DisplacerFade"), 0f)
                && Near(remoteImage.ShadowObject.Sprite.color.a, 1f),
                "periodic Displacer refresh reapplies the terminal visual state");
        }

        private void CaseDisplacerWithoutImage()
        {
            hosting = true;
            AIActor host = Actor(20, "DisplacerShader", 0.3f);
            host.EnemyGuidValue = "45192ff6d6cb43ed8f1a874ab6bef316";
            Register(host);
            UnityEngine.Time.unscaledTime = 60f;
            TickEnemyForm();
            Check(packets.Count == 1 && packets[0][5] == 1,
                "Displacer host without an image still publishes its own rendered state");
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
            var grip = new EtgMultiplayerPlugin(); grip.Run("GripMaster native flags", grip.CaseGripMasterFlags);
            var flags = new EtgMultiplayerPlugin(); flags.Run("GripMaster flag changes", flags.CaseGripMasterFlagOnlyChanges);
            foreach (byte adapter in new[] { EnemyFormWire.AdapterBloodbulon, EnemyFormWire.AdapterTBulon,
                EnemyFormWire.AdapterShelleton, EnemyFormWire.AdapterKeybullet })
            {
                byte selected = adapter;
                var presence = new EtgMultiplayerPlugin();
                presence.Run("native form presence " + adapter, delegate { presence.CaseFormPresenceFlags(selected); });
            }
            var shelleton = new EtgMultiplayerPlugin(); shelleton.Run("Shelleton hitboxes", shelleton.CaseShelletonHitboxes);
            var displacer = new EtgMultiplayerPlugin(); displacer.Run("Displacer image fade", displacer.CaseDisplacerFadePair);
            var noImage = new EtgMultiplayerPlugin(); noImage.Run("Displacer without image", noImage.CaseDisplacerWithoutImage);
            Console.WriteLine("Enemy form receive: " + checks + " checks, " + failures + " failures.");
            return failures == 0 ? 0 : 1;
        }
    }
}

public static class EnemyFormReceiveTestsRunner
{
    public static int Main() { return EtgMultiplayerPlugin.RunFormReceiveTests(); }
}
