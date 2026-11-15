using System;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static ClientRecoveryJournal RoundTrip(ClientRecoveryJournal journal)
        {
            ClientRecoveryJournal decoded = DecodeClientJournal(EncodeClientJournal(journal));
            Check(decoded != null, "Journal codec rejected fixture.");
            Check(!ReferenceEquals(decoded, journal) && !ReferenceEquals(decoded.vitals, journal.vitals),
                "Codec did not create an independent journal.");
            return decoded;
        }

        private static EtgMultiplayerPlugin SavedClone(bool downed, bool waiting)
        {
            EtgMultiplayerPlugin plugin = Scene("down", false);
            PlayerController player = GameManager.Instance.PrimaryPlayer;
            plugin.localDowned = downed;
            plugin.localCloneWaiting = waiting;
            plugin.localVitals.deaths = 3;
            plugin.localVitals.flags = 0;
            player.DeathsThisRun = 3;
            player.healthHaver.health = downed ? 0f : 3f;
            player.healthHaver.armor = 0f;
            ClientRecoveryJournal journal = RoundTrip(plugin.CaptureClientJournal());
            plugin.pendingClientJournal = journal;
            plugin.localCloneWaiting = false;
            plugin.localDowned = false;
            plugin.clientJournalRestores.Clear();
            ClientJournalRestore receipt = plugin.CaptureClientJournalRestore(journal, player);
            Check(!ReferenceEquals(journal.vitals, receipt.snapshot.vitals), "Frozen snapshot aliases original journal vitals.");
            receipt.vitals = receipt.snapshot.vitals;
            plugin.localVitals = receipt.vitals;
            receipt.started = receipt.completed = true;
            plugin.clientJournalRestores.Add(player, receipt);
            return plugin;
        }

        private static byte[] CloneAck(EtgMultiplayerPlugin plugin, int deaths, float health = 0f)
        {
            byte[] packet = Ack(plugin, "down");
            PlayerVitals authority = Vitals(10);
            authority.deaths = deaths; authority.health = health; authority.armor = 0f;
            authority.flags = health == 0f ? (byte)1 : (byte)0;
            WriteVitalsCoreRecord(packet, RecoveryHandshakeVitalsOffset, plugin.mySlot, authority);
            return packet;
        }

        private static void AssertWaiting(EtgMultiplayerPlugin plugin, bool expected)
        {
            Check(plugin.localCloneWaiting == expected && ((plugin.localVitals.flags & 4) != 0) == expected,
                "Published waiting or vitals bit differs from expected " + expected + ".");
            ClientRecoveryJournal immediate = RoundTrip(plugin.CaptureClientJournal());
            Check(((immediate.vitals.flags & 4) != 0) == expected, "Immediate recapture lost or invented waiting.");
            plugin.worldSent = null;
            plugin.TickPlayerVitals(0.21f);
            Check(plugin.worldSent != null, "Real Vitals tick did not send after completion.");
            PlayerVitals transmitted = ReadVitalsRecord(plugin.worldSent, 8);
            Check(transmitted != null && ((transmitted.flags & 4) != 0) == expected,
                "Real Vitals codec changed waiting.");
            EtgMultiplayerPlugin host = new EtgMultiplayerPlugin();
            host.IsClient = false; host.hosting = true;
            host.coopLives.Add(1, new CoopLife());
            host.peers.Add(new PeerHandle(31), new Peer { assignedSlot = 1, lastRx = 0f });
            host.AcceptVitalsReport(1, plugin.worldSent);
            Check(host.playerVitals.ContainsKey(1), "Host did not accept real Vitals report.");
            Check(host.TryBeginTeamClone() == expected && host.cloneStarts == (expected ? 1 : 0),
                "Host Clone decision did not follow recovered report.");
            if (expected) Check(host.teamCloneSlot == 2 && host.cloneSelected == 2
                && host.cloneFloor == host.hostFloorCounter + 1, "Clone selected wrong slot or floor.");
        }

        private static void CloneCase(string name, Action action) { Case("clone-" + name, action); }

        public static int RunCloneRecoveryCases()
        {
            foreach (bool downed in new[] { false, true })
            foreach (bool waiting in new[] { false, true })
            {
                bool savedDown = downed, savedWaiting = waiting;
                CloneCase("capture-" + downed + "-" + waiting, delegate {
                    EtgMultiplayerPlugin plugin = SavedClone(savedDown, savedWaiting);
                    Check(plugin.pendingClientJournal.vitals.flags == (savedDown ? savedWaiting ? 5 : 1 : 0),
                        "Capture did not derive flags from actual death and local waiting.");
                });
            }
            CloneCase("native-dead-before-local-down", delegate {
                EtgMultiplayerPlugin plugin = Scene("alive", false);
                GameManager.Instance.PrimaryPlayer.healthHaver.health = 0f;
                plugin.localDowned = false; plugin.localCloneWaiting = true;
                Check(RoundTrip(plugin.CaptureClientJournal()).vitals.flags == 5,
                    "Native dead capture lost waiting before localDowned.");
            });
            foreach (bool lagging in new[] { false, true })
            {
                bool behind = lagging;
                CloneCase(behind ? "host-life-lagging" : "same-floor-same-death", delegate {
                    EtgMultiplayerPlugin plugin = SavedClone(true, true);
                    ClientRecoveryJournal original = plugin.pendingClientJournal;
                    if (behind) { plugin.coopLives[1].deaths = 2; plugin.coopLives[1].revivedDeaths = 1; }
                    byte[] packet = CloneAck(plugin, 3);
                    Deliver(plugin, packet); Completed(plugin);
                    Check(original.vitals.flags == 5 && original.vitals.deaths == 3,
                        "Completion mutated original journal.");
                    string published = Managed(plugin); int calls = CompletionNative.Calls.Count;
                    Deliver(plugin, packet);
                    Check(Managed(plugin) == published && calls == CompletionNative.Calls.Count,
                        "Duplicate ACK replayed completion.");
                    AssertWaiting(plugin, true);
                });
            }
            foreach (string variant in new[] { "no-bit", "alive-journal", "ack-new-death", "before-new-death", "before-old-death",
                "host-life-new-death", "rescued", "revived-ordinal", "native-alive", "cross-floor-renew" })
            {
                string scenario = variant;
                CloneCase(scenario, delegate {
                    EtgMultiplayerPlugin plugin = SavedClone(scenario != "alive-journal", scenario != "no-bit");
                    PlayerController player = GameManager.Instance.PrimaryPlayer;
                    ClientRecoveryJournal original = plugin.pendingClientJournal;
                    if (scenario == "alive-journal") player.healthHaver.health = 0f;
                    if (scenario == "before-new-death") { plugin.localVitals.deaths = 4; player.DeathsThisRun = 4; }
                    if (scenario == "before-old-death") { plugin.localVitals.deaths = 2; player.DeathsThisRun = 2; }
                    if (scenario == "host-life-new-death") plugin.coopLives[1].deaths = 4;
                    if (scenario == "rescued" || scenario == "revived-ordinal")
                    {
                        plugin.coopLives[1].revivedDeaths = 3;
                        plugin.coopLives[1].downed = scenario == "revived-ordinal";
                    }
                    if (scenario == "native-alive") plugin.coopLives[1].downed = false;
                    if (scenario == "cross-floor-renew")
                    {
                        ClientJournalRestore previous = plugin.clientJournalRestores[player];
                        plugin.myFloor = plugin.lastFollowedFloor = 3;
                        plugin.currentFloorDescriptor = new FloorDescriptor { generation = 3 };
                        GameManager.Instance.Dungeon = new Dungeon();
                        Check(!plugin.ClientJournalRestoreCurrent(previous)
                            && plugin.ClientJournalRestoreRenewable(previous, original, player), "Receipt not renewable.");
                        plugin.FixtureRenewCompletedJournal(original);
                        ClientJournalRestore renewed = plugin.clientJournalRestores[player];
                        Check(!ReferenceEquals(previous, renewed) && renewed.floor == 3
                            && original.floor == 2 && renewed.snapshot.floor == 2
                            && ReferenceEquals(original, renewed.journal) && plugin.ClientJournalRestoreCommitted(original),
                            "Renewal changed original floor or failed to reanchor receipt.");
                    }
                    byte[] packet = CloneAck(plugin, scenario == "ack-new-death" ? 4 : 3,
                        scenario == "native-alive" ? 2f : 0f);
                    Deliver(plugin, packet); Completed(plugin);
                    if (scenario == "rescued" || scenario == "native-alive")
                        Check(!plugin.localDowned && !player.healthHaver.IsDead, "Alive reconciliation failed.");
                    AssertWaiting(plugin, false);
                });
            }
            CloneCase("snapshot-not-journal", delegate {
                EtgMultiplayerPlugin plugin = SavedClone(true, false);
                ClientRecoveryJournal original = plugin.pendingClientJournal;
                plugin.clientJournalRestores[GameManager.Instance.PrimaryPlayer].snapshot.vitals.flags = 5;
                Check(original.vitals.flags == 1, "Test setup aliases original journal.");
                Deliver(plugin, CloneAck(plugin, 3)); Completed(plugin);
                AssertWaiting(plugin, false);
            });
            foreach (bool waiting in new[] { false, true })
            {
                bool prior = waiting;
                CloneCase("host-resume-preserves-" + prior, delegate {
                    EtgMultiplayerPlugin plugin = Scene("down", true);
                    plugin.localCloneWaiting = prior;
                    plugin.localVitals.flags = prior ? (byte)5 : (byte)1;
                    plugin.localVitals.deaths = 3;
                    Check(plugin.pendingClientJournal == null && plugin.clientJournalRestores.Count == 0,
                        "Host resume unexpectedly has a journal receipt.");
                    Deliver(plugin, CloneAck(plugin, 3)); Completed(plugin);
                    AssertWaiting(plugin, prior);
                });
            }
            foreach (string point in new[] { "health", "clear:etgm-reconnect", "damage-protection" })
            {
                string fault = point;
                CloneCase("failure-does-not-publish-" + fault, delegate {
                    EtgMultiplayerPlugin plugin = SavedClone(true, true);
                    byte[] packet = CloneAck(plugin, 3);
                    string before = Managed(plugin);
                    CompletionNative.fail = fault; CompletionNative.failAfter = true;
                    Deliver(plugin, packet);
                    Check(CompletionNative.Calls.Contains(fault), "Fault boundary was not reached.");
                    Check(Managed(plugin) == before && !plugin.localCloneWaiting && plugin.persists == 0
                        && plugin.clientRecoveryRequired && CompletionFailed(plugin), "Failed completion published waiting or flags.");
                    CompletionNative.fail = null; int calls = CompletionNative.Calls.Count;
                    Deliver(plugin, packet);
                    Check(Managed(plugin) == before && calls == CompletionNative.Calls.Count, "Failed attempt replayed.");
                });
            }
            CloneCase("staged-waiting-until-publish", delegate {
                EtgMultiplayerPlugin plugin = SavedClone(true, true);
                byte[] packet = CloneAck(plugin, 3);
                string before = Managed(plugin); bool leaked = false; int callbacks = 0;
                CompletionNative.After = delegate(string point) { callbacks++; leaked |= Managed(plugin) != before; };
                Deliver(plugin, packet); CompletionNative.After = null;
                Check(callbacks > 0 && !leaked, "Waiting was published during native work.");
                Completed(plugin); AssertWaiting(plugin, true);
            });
            CloneCase("lowest-connected-slot", delegate {
                EtgMultiplayerPlugin plugin = Scene("alive", false);
                plugin.IsClient = false; plugin.hosting = true; plugin.localCloneWaiting = false;
                plugin.peers.Clear();
                plugin.playerVitals[1] = new PlayerVitals { flags = 5 };
                plugin.playerVitals[2] = new PlayerVitals { flags = 5 };
                plugin.peers.Add(new PeerHandle(32), new Peer { assignedSlot = 2 });
                Check(plugin.TryBeginTeamClone() && plugin.teamCloneSlot == 3, "Disconnected slot was selected.");
                plugin.peers.Add(new PeerHandle(31), new Peer { assignedSlot = 1 });
                Check(plugin.TryBeginTeamClone() && plugin.teamCloneSlot == 2, "Lowest connected waiting slot lost priority.");
                plugin.localCloneWaiting = true;
                Check(plugin.TryBeginTeamClone() && plugin.teamCloneSlot == 1, "Host native waiting lost priority.");
            });
            Console.WriteLine("CLONE-RECOVERY checks=" + checks + " failures=" + failures + " native=fixture unity=0");
            return failures == 0 ? 0 : 1;
        }
    }
}

public static class CloneRecoveryMain
{
    public static int Main() { return EtgMultiplayer.EtgMultiplayerPlugin.RunCloneRecoveryCases(); }
}
