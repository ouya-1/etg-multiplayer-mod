using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEngine;

// Only the game's object model, transport and unrelated native effects are stand-ins.
public class Gun : PickupObject { }
public class PassiveItem : PickupObject { }
public class CurrencyPickup : PickupObject { public bool IsMetaCurrency; }
public class EscapeRopeItem : PlayerItem { }
public partial class HealPlayerItem { public bool HealsBothPlayers = true, HasHealingSynergy, DoesRevive, ProvidesTemporaryDamageBuff; }
public partial class RadialSlowItem { public float EffectTime; }
public partial class SpawnObjectPlayerItem { public bool IsCigarettes, IsKageBunshinItem, SpawnRadialCopies, HasOverrideSynergyItem; }
public partial class ExplosionData { public bool doScreenShake; public object ss; }
public partial class CorpseExplodeActiveItem { public GameObject ShieldForCrisisStoneSynergy; }
public class FixtureCamera { public void DoScreenShake(object shake, Vector2 point) { throw new NotSupportedException(); } }
public partial class GameManager { public FixtureCamera MainCameraController; }
public static class SpawnManager { public static GameObject Last; public static void SpawnVFX(GameObject prefab, Vector3 point, Quaternion rotation) { Last = prefab; } }
public static partial class Mathf { public static int Clamp(int n, int min, int max) { return Math.Min(max, Math.Max(n, min)); } }
public partial class HealthHaver { public bool HasCrest; }
public class FixtureInventory { public readonly List<Gun> AllGuns = new List<Gun>(); }
public partial class PlayerController
{
    public FixtureInventory inventory = new FixtureInventory();
    public readonly List<PlayerItem> activeItems = new List<PlayerItem>();
    public readonly List<PassiveItem> passiveItems = new List<PassiveItem>();
}
public static class GlobalItemIds { public const int CathedralCrest = 305; }
namespace UnityEngine { public static partial class Exploder { public static void DoRadialKnockback(Vector2 point, float force, float radius) { throw new NotSupportedException(); } } }

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        // PR06's pinned native boundary knows only the original one-argument fixture call.
        private FlippableCover SpawnFoldingTableAuthoritative(Vector2 cell, FoldingTableItem source)
        { return SpawnFoldingTableAuthoritative(cell); }
        private enum CoopRevivalKind { Ordinary, HeroSacrifice, Chest, ChestImmediate, Boss }
        private sealed class CoopLife { public int deaths; public byte phase; public CoopRevivalKind revival; }
        private Vector2 localDownAnchor;
        private float localGhostSpeed, statsTimer, coopLifeSendTimer, vitalsSendTimer;
        private uint statsRevision;
        private bool settlementFinalized;
        private bool recoveryRuntimeEnabled, ClientRecoveryBlocked;
        private uint activeItemRestoredOrdinal;
        private uint DurableActiveItemOrdinal() { return 0; }
        private void RetireActiveItemAnswersForRebind(int slot, Guid incarnation) { }
        private int heroSacrificeSlot = -1;
        private const byte LifePhaseAlive = 0, LifeReasonRecovered = 7;
        private readonly Dictionary<int, PlayerRunStats> runStats = new Dictionary<int, PlayerRunStats>();
        private readonly Dictionary<Guid, PlayerRunStats> participantHistory = new Dictionary<Guid, PlayerRunStats>();
        private readonly Dictionary<int, HashSet<int>> personalSlotSeenPickups = new Dictionary<int, HashSet<int>>();
        private PlayerRunStats GetRunStats(int slot) { return runStats[slot]; } // pre-seated identity
        private static Guid ReadParticipantId(byte[] p, int at) { byte[] id = new byte[16]; Array.Copy(p, at, id, 0, 16); return new Guid(id); }
        private void NotePlayerCurse(int slot, byte value) { }
        private void NotePlayerMeters(int slot, byte value) { }
        private void ObserveCoopVitals(int slot, int deaths, bool down, Vector2? anchor, float speed) { }
        partial void ObserveBossFlawlessVitals(int slot, PlayerVitals previous, PlayerVitals incoming);
        private CoopLife GetCoopLife(int slot) { return new CoopLife(); }
        private void CommitCoopRevival(int slot, int deaths, int source, int floor, CoopRevivalKind kind) { throw new NotSupportedException(); }
        private void ApplyHeroSacrificePause() { throw new NotSupportedException(); }
        private void BroadcastCoopLife() { throw new NotSupportedException(); }
        private static bool LifeIsDown(byte phase) { throw new NotSupportedException(); }
        private void SetLifePhase(CoopLife life, byte phase, byte reason) { throw new NotSupportedException(); }
        private void PlayRemoteTeleporterEffect(TeleporterPrototypeItem item, PlayerController player) { throw new NotSupportedException(); }
        private static bool PresentCorpseSynergyBullet(CorpseExplodeActiveItem blast, Vector2 point, Vector2 direction) { throw new NotSupportedException(); }

        // The three installations have the same keys, independent databases and distinct local IDs.
        // No test-side codec: the only dictionary that projects IDs is the product's map.
        private sealed class End
        {
            internal readonly EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
            internal readonly GameManager gm = new GameManager { PrimaryPlayer = new PlayerController() };
            internal readonly List<PickupObject> items;
            internal readonly int start;
            internal readonly CompatPickupCatalog catalog = new CompatPickupCatalog();
            internal End(int start, bool host)
            {
                this.start = start;
                items = new List<PickupObject>(new PickupObject[start + 100]);
                Put(7, null, new Gun()); Put(224, null, new HealPlayerItem { healingAmount = 2f });
                Put(start, "fixture:heal", new HealPlayerItem { healingAmount = start / 1000f });
                Put(start + 1, "fixture:gun", new Gun());
                Put(start + 2, "fixture:blast", new CorpseExplodeActiveItem());
                Put(start + 3, "fixture:currency", new PickupObject());
                for (int n = 0; n < 67; n++) Put(start + 10 + n, "fixture:pass" + n.ToString("D2"), new PassiveItem());
                plugin.pickupWireMap = CompatPickupWireMap.Build(items, catalog);
                if (host) { plugin.TestConfigureHost(2, SeatId.ToString()); plugin.TestCoopPosition(2, 1, 2); }
                else plugin.TestConfigureClient(2);
                plugin.localVitals.sequence = 5; plugin.localVitals.health = 2.5f; plugin.localVitals.maximum = 4f;
                plugin.localVitals.hitboxSize = new Vector2(.75f, .5f); plugin.localVitals.curse = 3;
                plugin.runStats[2] = new PlayerRunStats { slot = 2, participantId = SeatId };
            }
            internal void Put(int id, string key, PickupObject item)
            {
                item.PickupObjectId = id; items[id] = item;
                if (key != null && !catalog.Register(key, id)) throw new Exception("invalid fixture key: " + key);
            }
            internal void Use()
            {
                Instance = plugin; GameManager.Instance = gm;
                PickupObjectDatabase.Items.Clear();
                foreach (var item in items) if (item != null) PickupObjectDatabase.Items.Add(item.PickupObjectId, item);
            }
            internal void Equip(bool full, bool empty)
            {
                var player = gm.PrimaryPlayer;
                player.inventory.AllGuns.Clear(); player.activeItems.Clear(); player.passiveItems.Clear();
                if (empty) return;
                player.inventory.AllGuns.Add((Gun)items[7]);
                if (!full) return;
                player.inventory.AllGuns.Add((Gun)items[start + 1]); player.activeItems.Add((PlayerItem)items[start]);
                for (int n = 0; n < 67; n++) player.passiveItems.Add((PassiveItem)items[start + 10 + n]);
            }
            internal string Expected()
            {
                return string.Join(",", new[] {7, start + 1, start}.Concat(Enumerable.Range(start + 10, 67)));
            }
            internal List<byte[]> Reports(int ticks)
            {
                Use(); plugin.TestClearTransports();
                for (int i = 0; i < ticks; i++) plugin.ReportTick();
                return plugin.sentWorldPackets.ToList();
            }
        }
        private static readonly Guid SeatId = new Guid("a0000000-0000-0000-0000-000000000002");
        private static int checks, failures;
        private static void Check(string label, bool ok)
        {
            checks++; if (!ok) failures++;
            Console.WriteLine((ok ? "PASS " : "FAIL ") + label);
        }
        // Use the production page header to deliver unique pages in reverse order. This also
        // prevents a spurious all-green if no packet or a truncated last page was ever sent.
        private static List<byte[]> Pages(IEnumerable<byte[]> packets, int offset)
        {
            return packets.GroupBy(p => BitConverter.ToInt32(p, offset + 8)).OrderByDescending(g => g.Key).Select(g => g.First()).ToList();
        }
        private static List<byte[]> InvalidTail(List<byte[]> pages, int offset, int capacity, uint revision, string replacement)
        {
            var packets = pages.Select(p => (byte[])p.Clone()).ToList();
            foreach (var p in packets) Array.Copy(BitConverter.GetBytes(revision), 0, p, offset, 4);
            var last = VitalsEquipmentWire.Read(packets[0], offset, capacity);
            var bytes = Encoding.ASCII.GetBytes(replacement);
            Array.Copy(bytes, 0, packets[0], offset + VitalsEquipmentWire.HeaderSize + last.text.Length - bytes.Length, bytes.Length);
            return packets;
        }
        private static bool SplitsId(string[] text)
        {
            return Enumerable.Range(1, text.Length - 1).Any(i => char.IsDigit(text[i-1].Last()) && char.IsDigit(text[i][0]));
        }
        private static byte[] WithId(byte[] p, int id)
        {
            byte[] copy = (byte[])p.Clone(); Array.Copy(BitConverter.GetBytes(id), 0, copy, 8, 4); return copy;
        }
        private static void VitalsScratchCases()
        {
            var host = new End(6000, true);
            var client = new End(2000, false);
            host.Use(); host.Equip(false, false);
            var player = host.gm.PrimaryPlayer;
            player.inventory.AllGuns.Add(new Gun { PickupObjectId = 7 });
            player.activeItems.Add(new PlayerItem { PickupObjectId = 10 });
            player.passiveItems.Add(new PassiveItem { PickupObjectId = 11 });
            string previousText = host.plugin.SelfEquipText();
            Check("identical equipment uses the cached string", previousText == "7,10,11"
                && object.ReferenceEquals(previousText, host.plugin.SelfEquipText()));
            player.activeItems[0].PickupObjectId = 11;
            player.passiveItems[0].PickupObjectId = 10;
            Check("same count in a different order rebuilds the equipment string", host.plugin.SelfEquipText() == "7,11,10"
                && previousText == "7,10,11");
            host.Equip(false, true);
            Check("removing all equipment publishes empty text", host.plugin.SelfEquipText() == "");
            host.gm.PrimaryPlayer = null;
            Check("unavailable local inventory preserves null", host.plugin.SelfEquipText() == null);

            var source = host.plugin;
            source.playerVitals[2] = source.localVitals;
            source.vitalsRevision = 1;
            source.BroadcastPlayerVitals();
            var recipient = client.plugin;
            client.Use(); recipient.HandleVitalsSnapshot(source.broadcastAnswers[0]);
            PlayerVitals previous = recipient.playerVitals[2];
            PlayerVitals scratch = recipient.vitalsSnapshotIncoming[2];
            source.vitalsRevision = 2;
            source.localVitals.health = 1f;
            source.BroadcastPlayerVitals();
            byte[] valid = source.broadcastAnswers[1];
            byte[] duplicate = new byte[12 + 2 * VitalsRecordSize];
            Array.Copy(valid, duplicate, valid.Length);
            Array.Copy(valid, 12, duplicate, 12 + VitalsRecordSize, VitalsRecordSize);
            duplicate[6] = 2;
            recipient.HandleVitalsSnapshot(duplicate);
            Check("duplicate slot leaves the snapshot unapplied", recipient.receivedVitalsRevision == 1
                && object.ReferenceEquals(previous, recipient.playerVitals[2]) && previous.health == 2.5f);
            duplicate[12 + VitalsRecordSize] = 3;
            BitConverter.GetBytes(float.NaN).CopyTo(duplicate, 12 + VitalsRecordSize + 8);
            recipient.HandleVitalsSnapshot(duplicate);
            Check("malformed later record cannot mutate an earlier published slot", recipient.receivedVitalsRevision == 1
                && previous.health == 2.5f && !recipient.playerVitals.ContainsKey(3));
            recipient.HandleVitalsSnapshot(valid);
            Check("next snapshot updates the published record in place", recipient.receivedVitalsRevision == 2
                && previous.health == 1f && object.ReferenceEquals(previous, recipient.playerVitals[2])
                && object.ReferenceEquals(scratch, recipient.vitalsSnapshotIncoming[2]));
        }
        private static void VitalsCases()
        {
            VitalsScratchCases();
            var sender = new End(4000, false); var host = new End(6000, true); var recipient = new End(2000, false);
            var h = host.plugin; var r = recipient.plugin;
            sender.Equip(false, false); var stock = sender.Reports(1).Single();
            host.Use(); h.AcceptVitalsReport(2, stock);
            Check("stock-gun/health/curse", h.playerVitals[2].equipText == "7" && h.playerVitals[2].health == 2.5f && h.playerVitals[2].curse == 3);
            sender.Equip(true, false);
            int offset = 8 + VitalsCoreSize;
            var pages = Pages(sender.Reports(12), offset);
            var texts = pages.AsEnumerable().Reverse().Select(p => VitalsEquipmentWire.Read(p, offset).text).ToArray();
            Check("report-crosses-inside-id", texts.Length > 2 && SplitsId(texts));
            Check("report-names-stable-item-not-sender-local", string.Join("", texts).Split(',')[2] == sender.plugin.pickupWireMap.ToWirePickupId(sender.start).ToString());
            host.Use();
            foreach (var p in pages.Take(pages.Count - 1)) h.AcceptVitalsReport(2, p);
            Check("incomplete-keeps-stock", h.playerVitals[2].equipText == "7" && h.runStats[2].cardItems.SequenceEqual(new[]{7}));
            h.AcceptVitalsReport(2, pages.Last());
            Check("host-local-gun-active-passives", h.playerVitals[2].equipText == host.Expected() && h.runStats[2].cardItemsText == host.Expected());
            Check("personal-loot-seen-local-not-foreign", h.personalSlotSeenPickups[2].Contains(host.start) && !h.personalSlotSeenPickups[2].Contains(sender.start));
            for (int i = 0; i < 12; i++) h.BroadcastPlayerVitals();
            recipient.Use(); foreach (var p in Pages(h.broadcastAnswers, 12 + VitalsCoreSize)) r.HandleVitalsSnapshot(p);
            Check("snapshot-third-installation", r.playerVitals[2].equipText == recipient.Expected() && r.playerVitals[2].sequence == 5);
            host.Use(); var regular = new byte[12 + StatsRecordSize];
            h.runStats[2].cardResources = "coins:23"; h.WriteRunStatsNetworkRecord(regular, 12, 2, h.runStats[2]);
            Check("regular-network-card-writes-wire-gun", BitConverter.ToUInt16(regular,12+StatsCardOffset+2) == h.pickupWireMap.ToWirePickupId(host.start+1));
            recipient.Use(); var decoded = ReadRunStatsNetworkRecord(regular,12);
            Check("regular-card-no-partial-ids/resources-and-identity-unchanged", decoded != null && decoded.cardItems.Count == 0 && decoded.cardResources == "coins:23" && decoded.participantId == SeatId);
            foreach (bool frozen in new[]{false,true})
            {
                Guid id = frozen ? Guid.NewGuid() : Guid.Empty;
                host.Use(); var packets = new List<byte[]>(); var stats = h.runStats[2];
                for (int i = 0; i < 4; i++) h.SendStatsEquipment(stats, id, stats.equipmentRevision, packets.Add);
                var card = r.runStats[2]; card.equipmentRevision = stats.equipmentRevision; ApplyCardItemsText(card, ""); card.equipmentRevision = stats.equipmentRevision;
                recipient.Use(); var cardPages = Pages(packets, StatsEquipmentOffset);
                foreach (var p in cardPages.Take(cardPages.Count-1)) r.HandleStatsEquipment(p);
                Check("card-no-partial/" + frozen, cardPages.Count >= 2 && card.cardItems.Count == 0 && (!frozen || !r.ApplySettlementEquipment(id, stats.equipmentRevision, 2, card)));
                r.HandleStatsEquipment(cardPages.Last());
                Check("card-local-complete/" + frozen, (!frozen || r.ApplySettlementEquipment(id, stats.equipmentRevision, 2, card)) && card.cardItemsText == recipient.Expected());
                string previous = card.cardItemsText;
                uint invalidRevision = stats.equipmentRevision + 1;
                card.equipmentRevision = invalidRevision;
                foreach (var p in InvalidTail(cardPages, StatsEquipmentOffset, StatsEquipmentCapacity, invalidRevision, "999")) r.HandleStatsEquipment(p);
                Check("invalid-card-tail-no-application/"+frozen, (!frozen || !r.ApplySettlementEquipment(id, invalidRevision, 2, card)) && card.cardItemsText == previous);
            }
            // Corrupt only the tail of a later, multi-page report; syntactically valid digits are
            // not sufficient. Neither the previous equipment nor personal loot history may change.
            host.Use(); var before = h.playerVitals[2].equipText; var seen = new HashSet<int>(h.personalSlotSeenPickups[2]);
            uint nextRevision = BitConverter.ToUInt32(pages[0], offset);
            foreach (int bad in new[]{999, h.pickupWireMap.ToWirePickupId(host.start + 3)})
            {
                foreach (var p in InvalidTail(pages, offset, VitalsEquipmentWire.Size, ++nextRevision, bad.ToString())) h.AcceptVitalsReport(2,p);
                Check("invalid-report-tail-no-equipment-or-loot/"+bad, h.playerVitals[2].equipText == before && h.runStats[2].cardItemsText == before && h.personalSlotSeenPickups[2].SetEquals(seen));
            }
            sender.Equip(false, true); var empty = sender.Reports(1).Single();
            Array.Copy(BitConverter.GetBytes(++nextRevision), 0, empty, offset, 4); host.Use(); h.AcceptVitalsReport(2, empty);
            Check("newer-real-empty-clears-card-not-health", h.playerVitals[2].equipText == "" && h.runStats[2].cardItems.Count == 0 && h.playerVitals[2].health == 2.5f);
        }
        private static void ActiveCases(bool external)
        {
            var sender = new End(4000, false); var host = new End(6000, true);
            var s = sender.plugin; var h = host.plugin;
            int local = external ? sender.start : 224; int remote = external ? host.start : 224;
            sender.Use(); uint ord = s.TestSubmit((PlayerItem)sender.items[local], ActiveProfileHeal, new Vector2(1,2));
            byte[] request = s.TestSentRequestPacket(0); int wire = s.pickupWireMap.ToWirePickupId(local);
            Check("request-id/ordinal/"+external, request != null && BitConverter.ToInt32(request,8) == wire && BitConverter.ToUInt32(request,12) == ord);
            host.Use(); h.TestHostRequestFrom(91, request);
            Check("unbound-source-no-answer-or-heal/"+external, h.TestBroadcastAnswers == 0 && host.gm.PrimaryPlayer.healthHaver.healed == 0);
            var spoofedSlot = (byte[])request.Clone(); spoofedSlot[5] = 3; // Transport still binds slot 2.
            h.TestHostRequest(spoofedSlot); byte[] answer = h.TestAnswerAt(0);
            Check("host-uses-receiver-heal/"+external, answer != null && answer[5] == ActiveItemResultExecuted && answer[25] == 2 && BitConverter.ToInt32(answer,8) == wire && host.gm.PrimaryPlayer.healthHaver.healed == ((HealPlayerItem)host.items[remote]).healingAmount);
            if (answer != null)
            {
                sender.Use(); var other = (byte[])answer.Clone(); other[25] = 3;
                s.TestReceiveWithoutAdvancing(other);
                Check("other-owner-answer-cannot-retire-local-pending/"+external, s.TestPendingCount == 1);
                // A heal has a legitimate shared half. Use a fresh initiator for its own answer,
                // so the other participant's independent heal/receipt does not mask this one.
                sender = new End(sender.start,false); s = sender.plugin; sender.Use();
                s.TestSubmit((PlayerItem)sender.items[local], ActiveProfileHeal, new Vector2(1,2));
                s.TestReceiveWithoutAdvancing(answer); var receipt = s.TestSentReceiptPacket(0);
                Check("owner-applies-local-heal-and-retires/"+external, s.TestPendingCount == 0 && sender.gm.PrimaryPlayer.healthHaver.healed == ((HealPlayerItem)sender.items[local]).healingAmount && receipt != null && BitConverter.ToInt32(receipt,8) == wire);
                host.Use(); h.TestHostRequestFrom(91, receipt); Check("unbound-source-cannot-confirm/"+external, h.TestConfirmed == 0);
                h.TestHostRequest(receipt); Check("owner-confirms-mapped-result/"+external, h.TestConfirmed == 1);
                sender.Use(); s.TestReceiveWithoutAdvancing(answer);
                Check("answer-replay-receipt-no-double-heal/"+external, s.TestSentReceipts == 2 && sender.gm.PrimaryPlayer.healthHaver.healed == ((HealPlayerItem)sender.items[local]).healingAmount);
            }
            foreach (int bad in new[]{host.start, 65535, h.pickupWireMap.ToWirePickupId(host.start+10), h.pickupWireMap.ToWirePickupId(host.start+2)})
            {
                var reject = new End(host.start,true); reject.Use(); var p = WithId(request,bad);
                reject.plugin.TestHostRequest(p);
                Check("unknown-passive-wrong-profile-no-execution/"+bad+"/"+external, reject.gm.PrimaryPlayer.healthHaver.healed == 0 && reject.plugin.TestExecutedCount == 0);
            }
            var receiver = new End(sender.start,false); receiver.Use(); var probe = WithId(answer, receiver.start);
            receiver.plugin.TestReceiveWithoutAdvancing(probe);
            Check("unknown-result-no-heal-or-receipt/"+external, receiver.gm.PrimaryPlayer.healthHaver.healed == 0 && receiver.plugin.TestSentReceipts == 0);
        }
        private static void FixedCardThreshold()
        {
            // An adapter can occupy holes in the stock table. Six real holes make a compact
            // local list (30 ASCII bytes) exactly 36 bytes after projection; final stock ID 12
            // straddles the reserved terminator. Observe the *settlement* row before page binding:
            // the live row overlays its equipment revision on the first 4 text bytes.
            var host = new End(6000,true);
            int[] holes = {11,34,44,46,48,75};
            foreach (int i in holes) host.Put(i,"fixture:hole"+i,new PassiveItem());
            foreach (int i in new[]{8,13,10,12}) host.Put(i,null,new Gun());
            var h = host.plugin; h.pickupWireMap = CompatPickupWireMap.Build(host.items,host.catalog); host.Use();
            var ids = new[]{7,8,13,10}.Concat(holes).Concat(new[]{12}).ToArray();
            var stats = h.runStats[2]; ApplyCardItemsText(stats,string.Join(",",ids)); stats.cardResources = "coin:19";
            string wire = string.Join(",",ids.Select(id=>h.pickupWireMap.ToWirePickupId(id)));
            Check("fixed-card-threshold-input-30-to-36", stats.cardItemsText.Length == 30 && wire.Length == 36);
            var row = Enumerable.Repeat((byte)0x7f,12+StatsRecordSize).ToArray();
            // Invoke exactly the production writer used by settlement: its PR06 form had no
            // network flag. No substitute encoding on either side of the regression.
            var write = typeof(EtgMultiplayerPlugin).GetMethod("WriteRunStatsRecord",System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            object[] args = write.GetParameters().Select(p => p.DefaultValue).ToArray();
            args[0] = row; args[1] = 12; args[2] = 2; args[3] = stats;
            if (args.Length > 4) args[4] = true; // settlement's network flag; recovery-only arguments keep their defaults
            write.Invoke(h,args);
            int start = 12 + StatsCardOffset + StatsCardItemsSize;
            string prefix = wire.Substring(0,wire.LastIndexOf(','));
            Check("fixed-card-only-complete-wire-ids", Encoding.ASCII.GetString(row,start,prefix.Length) == prefix);
            Check("fixed-card-nul-clears-reused-tail", row.Skip(start+prefix.Length).Take(36-prefix.Length).All(b=>b==0));
            Check("fixed-card-resource-offset-unchanged", Encoding.ASCII.GetString(row,start+36,8) == "coin:19\0");
        }
        private static void FxCases()
        {
            var host = new End(6000,true); var viewer = new End(2000,false);
            host.Use(); host.plugin.corpseBlastPoints.Add(new Vector2(1.5f,2)); host.plugin.SendCorpseBlastFx(host.start+2);
            var fx = host.plugin.broadcastAnswers.Single(); var wanted = ((CorpseExplodeActiveItem)viewer.items[viewer.start+2]).CorpseExplosionData.effect;
            viewer.Use(); SpawnManager.Last = null; viewer.plugin.HandleCorpseBlastFx(fx);
            Check("corpse-fx-receiver-prefab", ReferenceEquals(SpawnManager.Last,wanted) && viewer.plugin.corpseBlastFxPlayed == 1);
            foreach (int bad in new[]{viewer.start+2, viewer.plugin.pickupWireMap.ToWirePickupId(viewer.start+10)})
            {
                SpawnManager.Last = null; viewer.plugin.HandleCorpseBlastFx(WithId(fx,bad));
                Check("corpse-fx-unknown-or-passive-no-spawn/"+bad, SpawnManager.Last == null);
            }
        }
        public static int Main()
        {
            VitalsCases(); FixedCardThreshold(); ActiveCases(false); ActiveCases(true); FxCases();
            Console.WriteLine("SUMMARY PR07 checks=" + checks + " failures=" + failures); return failures == 0 ? 0 : 1;
        }
    }
}
