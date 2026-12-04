using System;
using System.Reflection;
using UnityEngine;

namespace EtgMultiplayer
{
    public static class EnemyIndependentFlashEntry
    {
        public static int Main() { return EtgMultiplayerPlugin.RunIndependentFlash(); }
    }

    public partial class EtgMultiplayerPlugin
    {
        private sealed class FlashRig
        {
            public EtgMultiplayerPlugin plugin;
            public AIActor actor;
            public tk2dBaseSprite tail, radar, tailView, radarView, decoration;
        }

        private static FlashRig MakeFlashRig(bool host)
        {
            var rig = new FlashRig { plugin = New(host) };
            rig.actor = rig.plugin.enemyStates[10].actor;
            for (int index = 0; index < 7; index++) rig.actor.specRigidbody.PixelColliders.Add(new PixelCollider());
            rig.tail = new GameObject("tail source").sprite;
            rig.radar = new GameObject("radar source").sprite;
            rig.tailView = new GameObject("tail view").sprite;
            rig.radarView = new GameObject("radar view").sprite;
            rig.decoration = new GameObject("decoration").sprite;
            rig.actor.healthHaver.RegisterBodySprite(rig.actor.sprite);
            rig.actor.healthHaver.RegisterBodySprite(rig.tail, true, 5);
            rig.actor.healthHaver.RegisterBodySprite(rig.radar, true, 6);
            foreach (tk2dBaseSprite sprite in new[] { rig.actor.sprite, rig.tail, rig.radar, rig.tailView, rig.radarView, rig.decoration })
            {
                sprite.renderer.material.tint = rig.actor.CurrentOverrideColor;
                sprite.renderer.material.EnableKeyword("BRIGHTNESS_CLAMP_ON");
                SpriteOutlineManager.AddOutlineToSprite(sprite, new Color(.2f, .3f, .4f, 1f), .1f);
            }
            rig.tail.renderer.enabled = rig.radar.renderer.enabled = false;
            return rig;
        }

        private static byte[] SendHit(FlashRig host, FlashRig client, int collider)
        {
            MethodInfo prefix = typeof(EtgMultiplayerPlugin).GetMethod("EnemyFlashPrefix");
            Instance = host.plugin;
            object[] arguments = prefix.GetParameters().Length == 1
                ? new object[] { host.actor.healthHaver }
                : new object[] { host.actor.healthHaver, collider < 0 ? null : host.actor.specRigidbody.PixelColliders[collider] };
            prefix.Invoke(null, arguments);
            host.plugin.sent.Clear();
            host.plugin.TickEnemyStatus(.1f);
            byte[] packet = host.plugin.sent[0];
            client.plugin.HandleEnemyStatus(packet);
            return packet;
        }

        private static void Baseline(FlashRig host, FlashRig client)
        {
            host.plugin.TickEnemyStatus(1f);
            client.plugin.HandleEnemyStatus(host.plugin.sent[0]);
        }

        private static void DrawFlash(FlashRig rig, float delta)
        {
            BraveTime.DeltaTime = delta;
            rig.plugin.TickEnemyFlash(delta);
            DrawBossFlash(rig);
        }

        private static void DrawBossFlash(FlashRig rig)
        {
            rig.plugin.ReplayBossFlashForTest(10, rig.actor, rig.tail, rig.tailView);
            rig.plugin.ReplayBossFlashForTest(10, rig.actor, rig.radar, rig.radarView);
            rig.plugin.ReplayBossFlashForTest(10, rig.actor, rig.decoration, rig.decoration);
        }

        private static void SelectedFlashCases()
        {
            foreach (int collider in new[] { 5, 6, 0, -1 })
            {
                FlashRig host = MakeFlashRig(true), client = MakeFlashRig(false);
                Baseline(host, client);
                Color rootBefore = client.actor.sprite.renderer.VisibleColor;
                Color outlineBefore = client.tailView.outlines[0].renderer.VisibleColor;
                byte[] packet = SendHit(host, client, collider);
                Check("wire-preserves-collider-" + collider, packet.Length == 24 && BitConverter.ToInt32(packet, 20) == (collider >= 5 ? collider : -1));
                DrawFlash(client, .01f);
                bool whole = collider < 5;
                Check("root-only-flashes-for-whole-hit-" + collider, Same(client.actor.sprite.renderer.VisibleColor, whole ? Color.white : rootBefore));
                Check("tail-view-selects-native-registration-" + collider, Same(client.tailView.renderer.VisibleColor, whole || collider == 5 ? Color.white : rootBefore));
                Check("radar-view-selects-native-registration-" + collider, Same(client.radarView.renderer.VisibleColor, whole || collider == 6 ? Color.white : rootBefore));
                Check("tail-outline-selects-native-registration-" + collider, Same(client.tailView.outlines[0].renderer.VisibleColor, whole || collider == 5 ? Color.white : outlineBefore));
                Check("radar-outline-selects-native-registration-" + collider, Same(client.radarView.outlines[0].renderer.VisibleColor, whole || collider == 6 ? Color.white : outlineBefore));
                Check("decorations-never-join-hit-" + collider, Same(client.decoration.renderer.VisibleColor, rootBefore)
                    && Same(client.decoration.outlines[0].renderer.VisibleColor, outlineBefore));
                Check("root-clamp-is-untouched-by-independent-hit-" + collider, client.actor.sprite.renderer.material.IsKeywordEnabled("BRIGHTNESS_CLAMP_ON") == !whole);
                DrawFlash(client, .01f);
                Color expected = Color.Lerp(rootBefore, Color.white, .75f);
                tk2dBaseSprite selected = collider == 6 ? client.radarView : client.tailView;
                Check("selected-visible-material-fades-" + collider, Same(selected.renderer.VisibleColor, expected));
                selected.renderer.material.tint = rootBefore;
                selected.outlines[0].renderer.material.tint = outlineBefore;
                DrawBossFlash(client);
                Check("boss-tick-material-write-cannot-erase-flash-" + collider, Same(selected.renderer.VisibleColor, expected)
                    && Same(selected.outlines[0].renderer.VisibleColor, Color.Lerp(outlineBefore, Color.white, .75f)));
                Color nextTint = new Color(.1f, .8f, .2f, 1f);
                client.plugin.ApplyEnemyStatusToActor(10, client.actor, StatusOtherTintBit, nextTint);
                DrawFlash(client, .05f);
                Check("selected-visible-material-restores-current-status-" + collider, Same(selected.renderer.VisibleColor, nextTint));
                Check("selected-outline-restores-original-and-clamp-" + collider, Same(selected.outlines[0].renderer.VisibleColor, outlineBefore)
                    && selected.renderer.material.IsKeywordEnabled("BRIGHTNESS_CLAMP_ON") && !client.actor.OverrideColorOverridden);
                if (!whole)
                    Check("other-visible-part-is-not-restored-as-a-flash-target-" + collider, Same((collider == 5 ? client.radarView : client.tailView).renderer.VisibleColor, rootBefore));
            }
        }

        private static void ConsecutiveAndOrderingCases()
        {
            FlashRig host = MakeFlashRig(true), client = MakeFlashRig(false);
            Baseline(host, client);
            byte[] tailPacket = SendHit(host, client, 5);
            DrawFlash(client, .01f);
            byte[] radarPacket = SendHit(host, client, 6);
            DrawFlash(client, .01f);
            Check("tail-to-radar-restores-previous-visible-part", Same(client.tailView.renderer.VisibleColor, client.actor.CurrentOverrideColor)
                && Same(client.radarView.renderer.VisibleColor, Color.white));
            Check("tail-to-radar-restores-previous-outline", Same(client.tailView.outlines[0].renderer.VisibleColor, new Color(.2f, .3f, .4f, 1f)));
            DrawFlash(client, .01f);
            client.plugin.HandleEnemyStatus(tailPacket);
            client.plugin.HandleEnemyStatus(radarPacket);
            DrawFlash(client, 0f);
            Check("old-and-duplicate-state-cannot-switch-or-restart-target", Same(client.tailView.renderer.VisibleColor, client.actor.CurrentOverrideColor)
                && Same(client.radarView.renderer.VisibleColor, Color.Lerp(client.actor.CurrentOverrideColor, Color.white, .75f)));
            SendHit(host, client, 0); DrawFlash(client, .01f);
            Check("independent-to-whole-flashes-both-copies-and-root", Same(client.actor.sprite.renderer.VisibleColor, Color.white)
                && Same(client.tailView.renderer.VisibleColor, Color.white) && Same(client.radarView.renderer.VisibleColor, Color.white));
            SendHit(host, client, 5); DrawFlash(client, .01f);
            Check("whole-to-independent-restores-other-copy-and-root", Same(client.actor.sprite.renderer.VisibleColor, client.actor.CurrentOverrideColor)
                && Same(client.radarView.renderer.VisibleColor, client.actor.CurrentOverrideColor) && Same(client.tailView.renderer.VisibleColor, Color.white));
            host.plugin.enemyFlashByEntity[10].seq = 255;
            host.plugin.enemyStatusSequence = uint.MaxValue;
            byte[] wrapped = SendHit(host, client, 6);
            client.plugin.enemyStatusSequenceSeen[10] = uint.MaxValue;
            client.plugin.enemyFlashSeqSeen[10] = 255;
            client.plugin.HandleEnemyStatus(wrapped); DrawFlash(client, .01f);
            Check("byte-and-uint-wrap-preserve-selected-part", wrapped[15] == 0 && BitConverter.ToUInt32(wrapped, 16) == 1
                && Same(client.radarView.renderer.VisibleColor, Color.white) && Same(client.actor.sprite.renderer.VisibleColor, client.actor.CurrentOverrideColor));
        }

        private static void PendingAndLifetimeCases()
        {
            FlashRig host = MakeFlashRig(true), client = MakeFlashRig(false);
            client.plugin.enemyStates.Remove(10);
            byte[] pendingTail = SendHit(host, client, 5);
            byte[] pendingRadar = SendHit(host, client, 6);
            client.plugin.HandleEnemyStatus(pendingTail);
            FieldInfo target = typeof(PendingEnemyStatus).GetField("flashCollider");
            Check("pending-latest-record-retains-radar-identity", target != null && (int)target.GetValue(client.plugin.enemyStatusPending[10]) == 6);
            client.plugin.enemyStates[10] = new EnemyState { actor = client.actor };
            client.plugin.ApplyPendingEnemyStatus(10, client.actor); DrawFlash(client, .01f);
            Check("pending-first-snapshot-only-establishes-baseline", client.plugin.enemyStatusFlashStarted == 0
                && Same(client.actor.sprite.renderer.VisibleColor, client.actor.CurrentOverrideColor));
            SendHit(host, client, 5); DrawFlash(client, .01f);
            Check("next-hit-after-spawn-preserves-identity", Same(client.tailView.renderer.VisibleColor, Color.white)
                && Same(client.radarView.renderer.VisibleColor, client.actor.CurrentOverrideColor));
            client.tailView = new GameObject("late created tail clone").sprite;
            foreach (string keyword in client.tail.renderer.material.keywords) client.tailView.renderer.material.EnableKeyword(keyword);
            SpriteOutlineManager.AddOutlineToSprite(client.tailView, Color.black, .1f);
            DrawBossFlash(client);
            Check("late-visible-clone-joins-active-selected-flash", Same(client.tailView.renderer.VisibleColor, Color.white)
                && Same(client.tailView.outlines[0].renderer.VisibleColor, Color.white));
            tk2dBaseSprite lateOther = new GameObject("late unrelated body").sprite;
            client.actor.healthHaver.RegisterBodySprite(lateOther);
            client.plugin.SyncRegisteredEnemyStatusBodies(client.actor);
            Check("late-registration-does-not-expand-independent-hit", !Same(lateOther.renderer.VisibleColor, Color.white));
            client.plugin.ResetEnemyStatusState();
            Check("reset-restores-selected-copy-and-outline", Same(client.tailView.renderer.VisibleColor, client.actor.CurrentOverrideColor)
                && Same(client.tailView.outlines[0].renderer.VisibleColor, Color.black));
            Check("late-clone-restores-clamp-inherited-from-flashing-source", client.tailView.renderer.material.IsKeywordEnabled("BRIGHTNESS_CLAMP_ON")
                && !client.tailView.renderer.material.IsKeywordEnabled("BRIGHTNESS_CLAMP_OFF"));
            Check("reset-clears-flash-and-sequence-state", client.plugin.enemyFlashByEntity.Count == 0 && client.plugin.enemyFlashSeqSeen.Count == 0
                && client.plugin.enemyStatusPending.Count == 0 && client.plugin.enemyStatusSequenceSeen.Count == 0);
            client.plugin.HandleEnemyStatus(pendingRadar);
            SendHit(host, client, 6); DrawFlash(client, .01f);
            client.plugin.DropEnemyFlash(10, client.actor);
            Check("death-handoff-restores-radar-before-retirement", Same(client.radarView.renderer.VisibleColor, client.actor.CurrentOverrideColor)
                && !client.actor.OverrideColorOverridden && client.plugin.enemyFlashByEntity.Count == 0);

            host = MakeFlashRig(true); client = MakeFlashRig(false);
            Baseline(host, client);
            client.plugin.enemyStates.Remove(10);
            SendHit(host, client, 6);
            client.plugin.enemyStates[10] = new EnemyState { actor = client.actor };
            client.plugin.ApplyPendingEnemyStatus(10, client.actor); DrawFlash(client, .01f);
            Check("pending-with-existing-baseline-replays-only-new-selected-hit", Same(client.radarView.renderer.VisibleColor, Color.white)
                && Same(client.tailView.renderer.VisibleColor, client.actor.CurrentOverrideColor) && Same(client.actor.sprite.renderer.VisibleColor, client.actor.CurrentOverrideColor));

            FlashRig second = MakeFlashRig(false);
            client.plugin.enemyStates[11] = new EnemyState { actor = second.actor };
            client.plugin.ReceiveEnemyFlashSequence(11, 0);
            MethodInfo receive = typeof(EtgMultiplayerPlugin).GetMethod("ReceiveEnemyFlashSequence", BindingFlags.Instance | BindingFlags.NonPublic);
            receive.Invoke(client.plugin, receive.GetParameters().Length == 2 ? new object[] { 11, (byte)1 } : new object[] { 11, (byte)1, 5 });
            DrawFlash(client, .01f);
            client.plugin.ReplayBossFlashForTest(11, second.actor, second.tail, second.tailView);
            client.plugin.ReplayBossFlashForTest(11, second.actor, second.radar, second.radarView);
            Check("two-active-entities-select-their-own-registered-collider", Same(second.tailView.renderer.VisibleColor, Color.white)
                && Same(second.radarView.renderer.VisibleColor, second.actor.CurrentOverrideColor)
                && Same(client.radarView.renderer.VisibleColor, Color.Lerp(client.actor.CurrentOverrideColor, Color.white, .75f)));
        }

        private static void WireAndIdentityCases()
        {
            FlashRig host = MakeFlashRig(true), client = MakeFlashRig(false);
            Baseline(host, client);
            byte[] packet = SendHit(host, client, 5);
            byte[] legacy = new byte[20]; Array.Copy(packet, legacy, legacy.Length);
            Check("previous-12-byte-record-is-rejected", !ValidEnemyStatusPacket(legacy));
            Check("new-record-validates", ValidEnemyStatusPacket(packet));
            if (packet.Length == 24)
            {
                ProjectileWire.WriteUInt32(packet, 20, unchecked((uint)-2));
                Check("negative-non-sentinel-index-rejected", !ValidEnemyStatusPacket(packet));
                ProjectileWire.WriteUInt32(packet, 20, int.MaxValue);
                packet[15]++;
                Check("nonnegative-index-keeps-full-int-semantics", ValidEnemyStatusPacket(packet));
                ProjectileWire.WriteUInt32(packet, 16, 100);
                client.plugin.HandleEnemyStatus(packet); DrawFlash(client, .01f);
                Check("unknown-collider-never-becomes-whole-body-hit", Same(client.actor.sprite.renderer.VisibleColor, client.actor.CurrentOverrideColor)
                    && Same(client.tailView.renderer.VisibleColor, client.actor.CurrentOverrideColor));
            }
            else
            {
                Check("negative-non-sentinel-index-rejected", false);
                Check("nonnegative-index-keeps-full-int-semantics", false);
                Check("unknown-collider-never-becomes-whole-body-hit", false);
            }
            while (host.actor.specRigidbody.PixelColliders.Count <= 512)
            {
                host.actor.specRigidbody.PixelColliders.Add(new PixelCollider());
                client.actor.specRigidbody.PixelColliders.Add(new PixelCollider());
            }
            host.actor.healthHaver.RegisterBodySprite(host.tail, true, 512);
            client.actor.healthHaver.RegisterBodySprite(client.tail, true, 512);
            client.plugin.ResetEnemyStatusState();
            host.plugin.enemyStatusRefreshTimer = 1f; host.plugin.TickEnemyStatus(1f);
            client.plugin.HandleEnemyStatus(host.plugin.sent[host.plugin.sent.Count - 1]);
            byte[] wide = SendHit(host, client, 512); DrawFlash(client, .01f);
            Check("index-is-not-truncated-to-byte-or-guessed-from-name", wide.Length == 24 && BitConverter.ToInt32(wide, 20) == 512
                && Same(client.tailView.renderer.VisibleColor, Color.white) && Same(client.actor.sprite.renderer.VisibleColor, client.actor.CurrentOverrideColor));
            FlashRig other = MakeFlashRig(false);
            other.plugin.HandleEnemyStatus(wide); DrawFlash(other, .01f);
            Check("independent-entities-do-not-share-flash-materials", Same(other.tailView.renderer.VisibleColor, other.actor.CurrentOverrideColor));
        }

        private static void FrozenBeholsterCases()
        {
            EtgMultiplayerPlugin client = New(false);
            AIActor actor = client.enemyStates[10].actor;
            Color steady = new Color(.1f, .4f, .2f, .55f);
            client.bossChildren.Add(10, new BossChildren());
            client.ApplyEnemyStatusToActor(10, actor, StatusOtherTintBit, steady);
            actor.healthHaver.RegisterBodySprite(actor.sprite); // replica: controllers never ran Start
            var parts = new System.Collections.Generic.List<BossChildView>();
            var bodies = new System.Collections.Generic.List<BossChildView>();
            var gunEdge = new System.Collections.Generic.Dictionary<BossChildView, Color>();
            for (int kind = 0; kind < 4; kind++)
                for (int i = 0; i < (kind < 2 ? 1 : 6); i++)
                {
                    BossChildView part = new BossChildView { path = BeholsterChildPath(kind, i),
                        source = new GameObject("hidden source").sprite, sprite = new GameObject("visible replica").sprite };
                    part.source.renderer.enabled = false;
                    part.sprite.renderer.material.tint = steady;
                    client.PrepareVisibleBodyForTest(actor, part);
                    if (kind == 1 || kind == 2) bodies.Add(part);
                    if (kind == 3)
                    {
                        OutlineGunSourceForTest(part.source);
                        part.outlines = SpriteOutlineManager.GetOutlineSprites(part.source);
                        CopyOutlineForTest(part);
                        gunEdge.Add(part, part.sprite.outlines[0].renderer.VisibleColor);
                        Check("visible-gun-edge-from-material-" + i, Same(part.outlines[0].color, Color.white)
                            && Same(gunEdge[part], Color.black));
                    }
                    parts.Add(part);
                }
            client.ReceiveEnemyFlashSequence(10, 0);
            client.ReceiveEnemyFlashSequence(10, 1);
            foreach (float delta in new[] { 0f, .01f, .05f })
            {
                BraveTime.DeltaTime = delta;
                client.TickEnemyFlash(delta);
                Color expected = delta == 0f ? Color.white : delta == .01f ? Color.Lerp(steady, Color.white, .75f) : steady;
                foreach (BossChildView part in parts)
                {
                    client.ReplayBossViewForTest(10, actor, part);
                    if (bodies.Contains(part)) Check("whole-hit-" + part.path + delta, Same(part.sprite.renderer.VisibleColor, expected));
                    Color edge;
                    if (gunEdge.TryGetValue(part, out edge)) Check("gun-not-hit-" + part.path + delta,
                        Same(part.sprite.renderer.VisibleColor, steady) && Same(part.sprite.outlines[0].renderer.VisibleColor, edge));
                }
            }
            Color nextTint = new Color(.77f, .2f, .4f, 1f), clear = new Color(1f, 1f, 1f, 0f);
            foreach (Color next in new[] { nextTint, clear })
            {
                client.ApplyEnemyStatusToActor(10, actor, next.a == 0f ? (byte)0 : StatusOtherTintBit, next);
                Check("no-new-hit-root-follows-status-" + next.a, Same(actor.sprite.renderer.VisibleColor, next));
                foreach (BossChildView part in parts)
                {
                    client.ReplayBossViewForTest(10, actor, part);
                    if (bodies.Contains(part)) Check("no-new-hit-visible-status-" + part.path + next.a,
                        Same(part.sprite.renderer.VisibleColor, next));
                    if (gunEdge.ContainsKey(part)) Check("no-new-hit-gun-not-status-body-" + part.path + next.a,
                        Same(part.sprite.renderer.VisibleColor, steady));
                }
            }
            // An independent hit must not use the frozen whole-body fallback, even for these exact sources.
            client.ApplyEnemyStatusToActor(10, actor, StatusOtherTintBit, steady);
            client.ReceiveEnemyFlashSequence(10, 2, 5);
            client.TickEnemyFlash(0f);
            foreach (BossChildView part in bodies)
            {
                client.ReplayBossViewForTest(10, actor, part);
                Check("independent-hit-does-not-widen-" + part.path, Same(part.sprite.renderer.VisibleColor, steady));
            }
            // Distinguish the copied material property from a hard-coded black edge.
            foreach (BossChildView gun in gunEdge.Keys)
            {
                gun.outlines[0].renderer.material.tint = steady;
                CopyOutlineForTest(gun);
                Check("gun-edge-follows-source-rgba-" + gun.path, Same(gun.sprite.outlines[0].renderer.VisibleColor, steady));
            }
        }

        private static void BeholsterStatusMaterialChanges()
        {
            foreach (bool clamped in new[] { false, true })
            {
                var client = New(false);
                AIActor actor = client.enemyStates[10].actor;
                client.bossChildren[10] = new BossChildren();
                Color first = new Color(.2f, .3f, .4f, 1f), second = new Color(.1f, .8f, .5f, 1f);
                client.ApplyEnemyStatusToActor(10, actor, StatusOtherTintBit, first);
                var part = new BossChildView { path = BeholsterChildPath(1, 0), source = new GameObject("pupil").sprite,
                    sprite = new GameObject("drawable").sprite };
                string keyword = clamped ? "BRIGHTNESS_CLAMP_ON" : "BRIGHTNESS_CLAMP_OFF";
                part.source.renderer.material.EnableKeyword(keyword);
                part.sprite.renderer.material.EnableKeyword(keyword);
                Material normal = part.sprite.renderer.material;
                client.PrepareVisibleBodyForTest(actor, part); // exactly once, as at 0xAD creation
                Check("late-visible-view-starts-in-current-status-" + clamped, Same(normal.tint, first));
                client.ReceiveEnemyFlashSequence(10, 0);
                client.ReceiveEnemyFlashSequence(10, 1);
                client.TickEnemyFlash(0f);
                client.ReplayBossViewForTest(10, actor, part);
                BindBossMaterialForTest(actor, part, true); // first #318 bind in an active white flash
                Material phantom = part.sprite.renderer.material;
                Check("first-phantom-inherits-source-not-active-clamp-" + clamped, phantom != normal && phantom.IsKeywordEnabled(keyword));
                client.ReplayBossViewForTest(10, actor, part);
                Check("new-phantom-participates-in-current-flash-" + clamped, Same(part.sprite.renderer.VisibleColor, Color.white)
                    && !part.sprite.renderer.sharedMaterial.IsKeywordEnabled("BRIGHTNESS_CLAMP_ON"));
                BraveTime.DeltaTime = .05f;
                client.TickEnemyFlash(.05f);
                Check("both-owned-materials-restore-source-keyword-" + clamped, normal.IsKeywordEnabled(keyword)
                    && phantom.IsKeywordEnabled(keyword) && !phantom.IsKeywordEnabled(clamped ? "BRIGHTNESS_CLAMP_OFF" : "BRIGHTNESS_CLAMP_ON"));
                client.ApplyEnemyStatusToActor(10, actor, StatusOtherTintBit, second);
                Check("jammed-status-reaches-current-drawable-" + clamped, Same(part.sprite.renderer.VisibleColor, second));
                BindBossMaterialForTest(actor, part, false);
                Check("unjam-uses-owned-normal-current-status-" + clamped, part.sprite.renderer.material == normal && Same(normal.tint, second));
                client.ApplyEnemyStatusToActor(10, actor, 0, new Color(1f, 1f, 1f, 0f));
                BindBossMaterialForTest(actor, part, true);
                Check("rejam-uses-cleared-status-" + clamped, part.sprite.renderer.material == phantom && phantom.tint.a == 0f);
                int writes = Material.tintWrites;
                BindBossMaterialForTest(actor, part, true);
                client.ReplayBossViewForTest(10, actor, part);
                Check("steady-jam-no-per-frame-color-copy-" + clamped, writes == Material.tintWrites);
                BindBossMaterialForTest(actor, part, false);
                writes = Material.tintWrites;
                BindBossMaterialForTest(actor, part, false);
                client.ReplayBossViewForTest(10, actor, part);
                Check("steady-normal-no-per-frame-color-copy-" + clamped, writes == Material.tintWrites && normal.tint.a == 0f);
            }
        }

        internal static int RunIndependentFlash()
        {
            RunStatusRegressions();
            SelectedFlashCases();
            ConsecutiveAndOrderingCases();
            PendingAndLifetimeCases();
            WireAndIdentityCases();
            FrozenBeholsterCases();
            BeholsterStatusMaterialChanges();
            Console.WriteLine("INDEPENDENT_FLASH1312 checks=" + checks + " failures=" + failures + " native=false");
            return failures == 0 ? 0 : 1;
        }
    }
}
