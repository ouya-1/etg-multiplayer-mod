using System;
using System.Reflection;
using UnityEngine;

namespace EtgMultiplayer
{
    public static class EnemyStatusRegressionEntry
    {
        public static int Main() { return EtgMultiplayerPlugin.RunStatusRegressions(); }
    }

    public partial class EtgMultiplayerPlugin
    {
        private static readonly Renderer[] NoRenderers = new Renderer[0];

        private static bool Same(Color first, Color second)
        {
            return Math.Abs(first.r - second.r) < .0001f && Math.Abs(first.g - second.g) < .0001f
                && Math.Abs(first.b - second.b) < .0001f && Math.Abs(first.a - second.a) < .0001f;
        }

        private static void StatusOrderCases()
        {
            EtgMultiplayerPlugin host = New(true), client = New(false);
            byte[] poisoned = Transfer(host, client, EnemyDeathProfiles.StatusPoisoned);
            byte[] cleared = Transfer(host, client, 0);
            long applied = client.enemyStatusSyncs;
            client.HandleEnemyStatus(cleared);
            Check("duplicate-full-state-does-not-apply", client.enemyStatusSyncs == applied);
            client.HandleEnemyStatus(poisoned);
            Check("late-poison-cannot-undo-new-clear", !client.enemyStates[10].actor.HasSourcedOverrideColor("poison")
                && client.enemyStatusVfxByEntity[10].identifiers.Count == 0);
            Check("status-record-includes-independent-uint-version", cleared.Length == 8 + EnemyStatusRecordSize && EnemyStatusRecordSize >= 12);
            if (cleared.Length >= 20)
                Check("full-state-version-advances-without-a-flash", BitConverter.ToUInt32(cleared, 16) > BitConverter.ToUInt32(poisoned, 16));

            host = New(true); client = New(false);
            Transfer(host, client, 0);
            host.enemyFlashByEntity[10] = new EnemyFlashState { seq = 10 };
            byte[] firstHit = Transfer(host, client, 0);
            host.enemyFlashByEntity[10].seq = 11;
            byte[] secondHit = Transfer(host, client, 0);
            long flashes = client.enemyStatusFlashStarted;
            client.HandleEnemyStatus(firstHit);
            client.HandleEnemyStatus(secondHit);
            Check("old-hit-and-duplicate-do-not-create-flashes", client.enemyStatusFlashStarted == flashes
                && client.enemyFlashSeqSeen[10] == 11);

            host = New(true); client = New(false); client.enemyStates.Remove(10);
            poisoned = Transfer(host, client, EnemyDeathProfiles.StatusPoisoned);
            cleared = Transfer(host, client, 0);
            float until = client.enemyStatusPending[10].until;
            Time.unscaledTime += .2f;
            client.HandleEnemyStatus(poisoned); client.HandleEnemyStatus(cleared);
            Check("duplicate-pending-does-not-refresh-expiry", client.enemyStatusPending[10].until == until);
            client.HandleEnemyStatus(poisoned);
            AIActor late = new AIActor(); client.enemyStates[10] = new EnemyState { actor = late };
            client.ApplyPendingEnemyStatus(10, late);
            Check("pending-preserves-newest-full-state", !late.HasSourcedOverrideColor("poison"));
            client.HandleEnemyStatus(poisoned);
            Check("pending-watermark-survives-materialization", !late.HasSourcedOverrideColor("poison"));

            host = New(true); client = New(false); client.enemyStates.Remove(10);
            poisoned = Transfer(host, client, EnemyDeathProfiles.StatusPoisoned);
            Time.unscaledTime += 7f; client.TickPendingEnemyStatus(1f);
            client.HandleEnemyStatus(poisoned);
            Check("expired-pending-cannot-be-revived-by-duplicate", client.enemyStatusPending.Count == 0);
            late = new AIActor(); client.enemyStates[10] = new EnemyState { actor = late };
            Transfer(host, client, EnemyDeathProfiles.StatusPoisoned);
            Check("fresh-heartbeat-recovers-expired-pending", late.HasSourcedOverrideColor("poison"));
            client.ResetEnemyStatusState(); client.HandleEnemyStatus(poisoned);
            Check("floor-reset-clears-status-watermark", client.enemyStatusVfxByEntity[10].identifiers.Contains("poison"));

            FieldInfo sequence = typeof(EtgMultiplayerPlugin).GetField("enemyStatusSequence", BindingFlags.Instance | BindingFlags.NonPublic);
            Check("sender-has-independent-state-sequence", sequence != null);
            if (sequence != null)
            {
                MethodInfo validPacket = typeof(EtgMultiplayerPlugin).GetMethod("ValidEnemyStatusPacket", BindingFlags.Static | BindingFlags.NonPublic);
                Check("new-layout-passes-product-packet-validation", (bool)validPacket.Invoke(null, new object[] { cleared }));
                byte[] legacy = new byte[16]; Array.Copy(cleared, legacy, 16);
                Check("old-layout-is-rejected", !(bool)validPacket.Invoke(null, new object[] { legacy }));
                byte[] truncated = new byte[cleared.Length - 1]; Array.Copy(cleared, truncated, truncated.Length);
                Check("truncated-record-is-rejected", !(bool)validPacket.Invoke(null, new object[] { truncated }));
                host = New(true); client = New(false);
                sequence.SetValue(host, uint.MaxValue - 1);
                poisoned = Transfer(host, client, EnemyDeathProfiles.StatusPoisoned);
                cleared = Transfer(host, client, 0);
                client.HandleEnemyStatus(poisoned);
                Check("uint-wrap-accepts-new-clear-and-rejects-old-poison", BitConverter.ToUInt32(poisoned, 16) == uint.MaxValue
                    && BitConverter.ToUInt32(cleared, 16) == 1 && !client.enemyStates[10].actor.HasSourcedOverrideColor("poison"));
            }
        }

        private static void BurningClockCases()
        {
            foreach (byte flags in new[] { EnemyDeathProfiles.StatusBurning, StatusGreenFireBit,
                (byte)(EnemyDeathProfiles.StatusBurning | StatusGreenFireBit) })
            {
                EtgMultiplayerPlugin client = New(false);
                client.SyncEnemyStatusVfx(10, client.enemyStates[10].actor, flags);
                Array.Clear(GlobalSparksDoer.totals, 0, 3);
                BraveTime.DeltaTime = 0;
                for (int frame = 0; frame < 60; frame++) client.TickEnemyStatus(1f / 60f);
                Check("paused-fire-generates-no-particles-" + flags, GlobalSparksDoer.totals[0] == 0
                    && GlobalSparksDoer.totals[1] == 0 && GlobalSparksDoer.totals[2] == 0);
                BraveTime.DeltaTime = .01f;
                for (int frame = 0; frame < 20; frame++) client.TickEnemyStatus(.02f);
                int kinds = flags == (EnemyDeathProfiles.StatusBurning | StatusGreenFireBit) ? 2 : 1;
                Check("half-speed-fire-follows-game-delta-" + flags,
                    GlobalSparksDoer.totals[0] >= 5 * kinds && GlobalSparksDoer.totals[0] <= 6 * kinds
                    && GlobalSparksDoer.totals[1] + GlobalSparksDoer.totals[2] >= 3 * kinds
                    && GlobalSparksDoer.totals[1] + GlobalSparksDoer.totals[2] <= 4 * kinds);
                int before = GlobalSparksDoer.totals[0];
                GameManager.Options.ShaderQuality = GameOptions.GenericHighMedLowOption.LOW;
                client.TickEnemyStatus(.02f);
                Check("low-quality-does-not-emit-embers-" + flags, GlobalSparksDoer.totals[0] == before);
                GameManager.Options.ShaderQuality = GameOptions.GenericHighMedLowOption.HIGH;
            }
        }

        private static void BodyFlashCases()
        {
            EtgMultiplayerPlugin client = New(false);
            AIActor actor = client.enemyStates[10].actor;
            tk2dBaseSprite child = new GameObject("child-body").sprite;
            tk2dBaseSprite visualEffect = new GameObject("non-body-vfx").sprite;
            actor.aiAnimator = new AIAnimator { healthHaver = actor.healthHaver, sprite = actor.sprite,
                ChildAnimator = new AIAnimator { healthHaver = actor.healthHaver, sprite = child, IsBodySprite = true,
                    ChildAnimator = new AIAnimator { sprite = visualEffect, IsBodySprite = false } } };
            client.RegisterStatusBodiesForTest(actor);
            client.RegisterStatusBodiesForTest(actor);
            Check("native-body-registration-keeps-root-and-body-child-only", actor.healthHaver.bodySprites.Count == 2
                && actor.healthHaver.bodySprites.Contains(actor.sprite) && actor.healthHaver.bodySprites.Contains(child)
                && !actor.healthHaver.bodySprites.Contains(visualEffect));
            GameObject handPrefab = new GameObject("mimic-hand");
            handPrefab.hand = new PlayerHandController(handPrefab);
            ReplicaGunHandStack stack = client.BuildReplicaGunHandStack(new GunHandController { handObject = handPrefab.hand }, actor);
            Check("real-mimic-factory-registers-hand-body-sprite", stack != null && stack.hand != null
                && actor.healthHaver.bodySprites.Contains(stack.hand));
            SpriteOutlineManager.AddOutlineToSprite(actor.sprite, Color.black, .1f);
            SpriteOutlineManager.AddOutlineToSprite(child, new Color(.3f, .2f, .1f, 1), .1f);
            Color childOutline = child.outlines[0].renderer.material.tint;
            Color gunColor = stack.sprite.renderer.material.tint;
            tk2dBaseSprite shadow = new GameObject("shadow").sprite;
            Color shadowColor = shadow.renderer.material.tint;
            Color poison = new Color(0, 1, 0, 1);
            client.ApplyEnemyStatusToActor(10, actor, EnemyDeathProfiles.StatusPoisoned, poison);
            Check("state-tint-covers-root-child-and-created-hand", Same(actor.sprite.renderer.material.tint, poison)
                && Same(child.renderer.material.tint, poison) && Same(stack.hand.renderer.material.tint, poison));
            client.ReceiveEnemyFlashSequence(10, 0); client.ReceiveEnemyFlashSequence(10, 1);
            BraveTime.DeltaTime = .01f;
            actor.sprite.renderer.material.EnableKeyword("BRIGHTNESS_CLAMP_ON");
            client.TickEnemyFlash(.01f);
            Check("flash-covers-all-body-sprites", Same(child.renderer.VisibleColor, Color.white)
                && Same(stack.hand.renderer.VisibleColor, Color.white));
            Check("flash-covers-root-child-and-hand-outlines", Same(actor.sprite.outlines[0].renderer.VisibleColor, Color.white)
                && Same(child.outlines[0].renderer.VisibleColor, Color.white) && Same(stack.hand.outlines[0].renderer.VisibleColor, Color.white));
            Check("flash-disables-native-brightness-clamp", !actor.sprite.renderer.material.IsKeywordEnabled("BRIGHTNESS_CLAMP_ON"));
            client.TickEnemyFlash(.01f);
            Color midOutline = Color.Lerp(childOutline, Color.white, .75f);
            Color unchanged = child.renderer.VisibleColor;
            client.ApplyEnemyStatusToActor(10, actor, EnemyDeathProfiles.StatusPoisoned, poison);
            Check("same-frame-refresh-does-not-cancel-active-flash", Same(child.renderer.VisibleColor, unchanged));
            Check("outline-flash-uses-own-source-color", Same(child.outlines[0].renderer.VisibleColor, midOutline));
            client.ReceiveEnemyFlashSequence(10, 2); client.TickEnemyFlash(.01f);
            Color updated = new Color(.8f, .3f, .1f, 1);
            client.ApplyEnemyStatusToActor(10, actor, EnemyDeathProfiles.StatusBurning, updated);
            BraveTime.DeltaTime = .05f; client.TickEnemyFlash(.05f);
            Check("flash-end-restores-current-body-tint", Same(child.renderer.VisibleColor, updated)
                && Same(stack.hand.renderer.VisibleColor, updated));
            Check("restarted-flash-restores-original-outline-colors", Same(child.outlines[0].renderer.VisibleColor, childOutline)
                && Same(stack.hand.outlines[0].renderer.VisibleColor, Color.black));
            Check("flash-end-restores-native-brightness-clamp", actor.sprite.renderer.material.IsKeywordEnabled("BRIGHTNESS_CLAMP_ON"));
            Check("status-and-flash-leave-gun-and-shadow-alone", Same(stack.sprite.renderer.material.tint, gunColor)
                && Same(shadow.renderer.material.tint, shadowColor) && Same(visualEffect.renderer.material.tint, shadowColor));
            client.ApplyEnemyStatusToActor(10, actor, 0, new Color(1, 1, 1, 0));
            Check("clear-restores-all-body-source-colors", Same(child.renderer.VisibleColor, actor.CurrentOverrideColor)
                && Same(stack.hand.renderer.VisibleColor, actor.CurrentOverrideColor));
            client.ReceiveEnemyFlashSequence(10, 3); client.TickEnemyFlash(.01f);
            client.ResetEnemyStatusState();
            Check("reset-restores-active-flash-materials", Same(child.renderer.VisibleColor, actor.CurrentOverrideColor)
                && Same(child.outlines[0].renderer.VisibleColor, childOutline) && !actor.OverrideColorOverridden);
        }

        private static void FlashHandoffCases()
        {
            foreach (bool poisoned in new[] { false, true })
            {
                EtgMultiplayerPlugin client = New(false);
                AIActor actor = client.enemyStates[10].actor;
                actor.healthHaver.RegisterBodySprite(actor.sprite);
                SpriteOutlineManager.AddOutlineToSprite(actor.sprite, Color.black, .1f);
                actor.sprite.renderer.material.EnableKeyword("BRIGHTNESS_CLAMP_ON");
                if (poisoned) client.ApplyEnemyStatusToActor(10, actor, EnemyDeathProfiles.StatusPoisoned, new Color(0, 1, 0, 1));
                client.ReceiveEnemyFlashSequence(10, 0); client.ReceiveEnemyFlashSequence(10, 1);
                BraveTime.DeltaTime = .01f; client.TickEnemyFlash(.01f);
                MethodInfo drop = typeof(EtgMultiplayerPlugin).GetMethod("DropEnemyFlash", BindingFlags.Instance | BindingFlags.NonPublic);
                if (drop != null) drop.Invoke(client, new object[] { 10, actor });
                Check("death-handoff-restores-body-before-retention-" + poisoned,
                    Same(actor.sprite.renderer.VisibleColor, actor.CurrentOverrideColor));
                Check("death-handoff-restores-outline-before-retention-" + poisoned,
                    Same(actor.sprite.outlines[0].renderer.VisibleColor, Color.black));
                Check("death-handoff-releases-color-ownership-and-clamp-" + poisoned, !actor.OverrideColorOverridden
                    && actor.sprite.renderer.material.IsKeywordEnabled("BRIGHTNESS_CLAMP_ON")
                    && !actor.sprite.renderer.material.IsKeywordEnabled("BRIGHTNESS_CLAMP_OFF"));
                Check("death-handoff-retires-flash-before-state-removal-" + poisoned,
                    !client.enemyFlashByEntity.ContainsKey(10) && !client.enemyFlashSeqSeen.ContainsKey(10));
                client.enemyStates.Remove(10);
                BraveTime.DeltaTime = .1f; client.TickEnemyFlash(.1f);
                Check("retained-corpse-stays-restored-without-actor-table-" + poisoned,
                    Same(actor.sprite.renderer.VisibleColor, actor.CurrentOverrideColor) && !actor.OverrideColorOverridden);
            }
        }

        private static void LateBodyFlashCases()
        {
            EtgMultiplayerPlugin client = New(false);
            AIActor actor = client.enemyStates[10].actor;
            tk2dBaseSprite child = new GameObject("late-body").sprite;
            actor.aiAnimator = new AIAnimator { healthHaver = actor.healthHaver, sprite = actor.sprite,
                ChildAnimator = new AIAnimator { healthHaver = actor.healthHaver, sprite = child, IsBodySprite = true } };
            Color outlineColor = new Color(.3f, .2f, .1f, 1);
            SpriteOutlineManager.AddOutlineToSprite(child, outlineColor, .1f);
            child.renderer.material.EnableKeyword("BRIGHTNESS_CLAMP_ON");
            Color poison = new Color(0, 1, 0, 1);
            client.ApplyEnemyStatusToActor(10, actor, EnemyDeathProfiles.StatusPoisoned, poison);
            client.ReceiveEnemyFlashSequence(10, 0); client.ReceiveEnemyFlashSequence(10, 1);
            BraveTime.DeltaTime = .01f; client.TickEnemyFlash(.01f);
            client.RegisterStatusBodiesForTest(actor);
            Check("late-body-joins-first-flash-frame", Same(child.renderer.VisibleColor, Color.white));
            Check("late-body-outline-and-clamp-join-flash", Same(child.outlines[0].renderer.VisibleColor, Color.white)
                && !child.renderer.material.IsKeywordEnabled("BRIGHTNESS_CLAMP_ON"));
            client.TickEnemyFlash(.01f);
            GameObject handPrefab = new GameObject("late-hand");
            handPrefab.hand = new PlayerHandController(handPrefab);
            ReplicaGunHandStack stack = client.BuildReplicaGunHandStack(new GunHandController { handObject = handPrefab.hand }, actor);
            Check("late-mimic-hand-joins-current-flash-phase", Same(stack.hand.renderer.VisibleColor, Color.Lerp(poison, Color.white, .75f)));
            Check("late-hand-outline-joins-current-flash-phase", Same(stack.hand.outlines[0].renderer.VisibleColor, Color.Lerp(Color.black, Color.white, .75f)));
            Material childMaterial = child.renderer.sharedMaterial, handMaterial = stack.hand.renderer.sharedMaterial;
            if (!child.usesOverrideMaterial) child.renderer.sharedMaterial = new Material(childMaterial);
            if (!stack.hand.usesOverrideMaterial) stack.hand.renderer.sharedMaterial = new Material(handMaterial);
            Check("late-tintable-bodies-keep-override-on-frame-change",
                Same(child.renderer.VisibleColor, Color.Lerp(poison, Color.white, .75f))
                && Same(stack.hand.renderer.VisibleColor, Color.Lerp(poison, Color.white, .75f)));
            child.renderer.sharedMaterial = childMaterial;
            stack.hand.renderer.sharedMaterial = handMaterial;
            client.RegisterStatusBodiesForTest(actor);
            Color updated = new Color(.8f, .3f, .1f, 1);
            client.ApplyEnemyStatusToActor(10, actor, EnemyDeathProfiles.StatusBurning, updated);
            BraveTime.DeltaTime = .05f; client.TickEnemyFlash(.05f);
            Check("late-body-and-hand-restore-current-status-without-heartbeat", Same(actor.sprite.renderer.VisibleColor, updated)
                && Same(child.renderer.VisibleColor, updated) && Same(stack.hand.renderer.VisibleColor, updated));
            Check("late-registration-restores-original-outline-once", Same(child.outlines[0].renderer.VisibleColor, outlineColor)
                && Same(stack.hand.outlines[0].renderer.VisibleColor, Color.black));
            Check("late-registration-restores-clamp-and-releases-color", child.renderer.material.IsKeywordEnabled("BRIGHTNESS_CLAMP_ON")
                && !child.renderer.material.IsKeywordEnabled("BRIGHTNESS_CLAMP_OFF") && !actor.OverrideColorOverridden);
        }

        internal static int RunStatusRegressions()
        {
            StatusOrderCases(); BurningClockCases(); BodyFlashCases(); FlashHandoffCases(); LateBodyFlashCases();
            Console.WriteLine("STATUS1288 checks=" + checks + " failures=" + failures + " native=false");
            return failures == 0 ? 0 : 1;
        }
    }
}
