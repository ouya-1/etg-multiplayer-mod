using System;
using System.Collections;
using System.Reflection;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static class AccessTools
        {
            public static FieldInfo Field(Type type, string name)
            { return type.GetField(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic); }
        }
        private PlayerController cookieRevivingPlayer, chestRevivingPlayer, bossRevivingPlayer, heroSacrificePlayer;
        private IEnumerator chestRevival, bossRevival;
        private long coopReviveRetries, coopReviveCameraFeedback;
        private int specialStarts;
        private RevivalEndpoint specialEndpoint;
        private bool LocalVitalsReady() { return !ClientRecoveryBlocked && mySlot > 0 && floorReady; }
        private void BeginRevivalTraversalTrace() { }
        private sealed class RevivalEndpoint : IEnumerator
        {
            public CoopRevivalKind kind;
            public PlayerController player;
            public Vector2 position;
            public object Current { get { return null; } }
            public bool MoveNext() { throw new NotSupportedException("Native special revival is outside this fixture."); }
            public void Reset() { throw new NotSupportedException(); }
        }
        private IEnumerator RunChestRevival(PlayerController player, Vector2 position, bool delay)
        {
            return new RevivalEndpoint { player = player, position = position,
                kind = delay ? CoopRevivalKind.Chest : CoopRevivalKind.ChestImmediate };
        }
        private IEnumerator RunBossRevival(PlayerController player)
        { return new RevivalEndpoint { player = player, kind = CoopRevivalKind.Boss }; }
        private IEnumerator RunCookieRevival(PlayerController player)
        { return new RevivalEndpoint { player = player, kind = CoopRevivalKind.FriendshipCookie }; }
        private IEnumerator RunHeroSacrifice(PlayerController player)
        { throw new NotSupportedException("Native Hero sacrifice is outside this fixture."); }
        private void StartCoroutine(IEnumerator routine)
        {
            specialEndpoint = (RevivalEndpoint)routine;
            specialStarts++;
        }

        private static void RunSpecialRevivalRecoveryCases()
        {
            foreach (CoopRevivalKind kind in new[] { CoopRevivalKind.Chest, CoopRevivalKind.ChestImmediate,
                CoopRevivalKind.Boss, CoopRevivalKind.FriendshipCookie })
            {
                CoopRevivalKind selected = kind;
                foreach (string mode in new[] { "revive", "robot" })
                {
                    string route = mode;
                    foreach (byte phase in new[] { LifePhaseReviveCommitted, LifePhaseRecovering, LifePhaseAlive })
                    {
                        byte receiptPhase = phase;
                        Case("special-pending-" + selected + "-" + route + "-" + receiptPhase, delegate {
                            EtgMultiplayerPlugin plugin = Scene(route, false);
                            PlayerController player = GameManager.Instance.PrimaryPlayer;
                            plugin.coopProtectedPlayer = null;
                            plugin.coopProtectedPlayerId = 0;
                            plugin.localDowned = false;
                            plugin.recoverySavedPreventDamage = false;
                            player.IsGhost = false;
                            player.specRigidbody.collide = true;
                            CoopLife life = plugin.coopLives[plugin.mySlot];
                            life.revival = selected; life.phase = receiptPhase;
                            life.reviveFloor = plugin.myFloor; life.anchorFloor = plugin.myFloor;
                            life.anchor = new Vector2(12f, 23f); life.ghostSpeed = 9f;
                            CoopLife copy = CopyRecoveryLife(life);
                            byte[] ack = Ack(plugin, route);
                            plugin.ApplyLocalCoopRevival();
                            Check(plugin.specialStarts == 0, "Recovery barrier allowed an early special revival.");
                            Deliver(plugin, ack); Completed(plugin);
                            Check(plugin.localDowned && player.healthHaver.IsDead && player.IsGhost
                                && player.healthHaver.armor == 0f && player.healthHaver.health == 0f
                                && player.healthHaver.PreventAllDamage && !player.inputs.Contains(RecoveryInput)
                                && (plugin.localVitals.flags & 1) != 0,
                                "Pending special revival was consumed as ordinary healing.");
                            Check(copy.revival == selected && copy.anchor == life.anchor && RecoveryLifeSame(life, copy),
                                "Recovery snapshot lost the revival kind or destination.");
                            Check(ReferenceEquals(plugin.coopLives[plugin.mySlot], life) && life.revival == selected
                                && life.phase == receiptPhase && !life.downed && life.revivedDeaths == life.deaths
                                && plugin.localDownAnchor == life.anchor && plugin.localGhostSpeed == life.ghostSpeed
                                && !plugin.coopSavedPreventDamage,
                                "Completion changed the receipt or inherited recovery-only immunity.");
                            plugin.ApplyLocalCoopRevival();
                            Check(plugin.specialStarts == 1 && plugin.specialEndpoint.kind == selected
                                && ReferenceEquals(plugin.specialEndpoint.player, player),
                                "The actual lifecycle consumer did not resume the selected special revival.");
                            if (selected == CoopRevivalKind.Chest || selected == CoopRevivalKind.ChestImmediate)
                                Check(plugin.specialEndpoint.position == life.anchor,
                                    "Chest destination or delay kind was not passed to its existing consumer.");
                            plugin.ApplyLocalCoopRevival(); Deliver(plugin, ack);
                            Check(plugin.specialStarts == 1 && plugin.persists == 1,
                                "Repeated lifecycle ticks or duplicate ACK restarted special revival.");
                        });
                    }
                }
                foreach (string state in new[] { "authority-alive", "journal-alive", "robot-alive", "still-down" })
                {
                    string condition = state;
                    Case("special-no-replay-" + selected + "-" + condition, delegate {
                        EtgMultiplayerPlugin plugin = Scene(condition == "still-down" ? "down"
                            : condition == "robot-alive" ? "robot" : "revive", false);
                        PlayerController player = GameManager.Instance.PrimaryPlayer;
                        CoopLife life = plugin.coopLives[plugin.mySlot];
                        life.revival = selected; life.reviveFloor = plugin.myFloor;
                        life.anchor = new Vector2(12f, 23f);
                        if (condition != "still-down") life.phase = LifePhaseRecovering;
                        byte[] ack = Ack(plugin, condition == "authority-alive" ? "alive"
                            : condition == "robot-alive" ? "armor-only" : "revive");
                        if (condition == "journal-alive")
                        {
                            player.healthHaver.health = 3f;
                            plugin.localVitals.sequence = 20;
                        }
                        Deliver(plugin, ack); Completed(plugin);
                        plugin.ApplyLocalCoopRevival();
                        Check(plugin.specialStarts == 0 && plugin.localDowned == (condition == "still-down"),
                            "Alive or uncommitted life replayed a special revival.");
                        Check(player.healthHaver.health == (condition == "authority-alive" ? 2f
                            : condition == "journal-alive" ? 3f : 0f)
                            && player.healthHaver.armor == (condition == "authority-alive" || condition == "robot-alive" ? 1f : 0f),
                            "Alive vitals or still-down health changed unexpectedly.");
                    });
                }
            }
            Case("special-ordinary-remains-ordinary", delegate {
                EtgMultiplayerPlugin plugin = Scene("revive", false);
                CoopLife life = plugin.coopLives[plugin.mySlot];
                life.reviveFloor = plugin.myFloor; life.phase = LifePhaseRecovering;
                Deliver(plugin, Ack(plugin, "revive")); Completed(plugin);
                plugin.ApplyLocalCoopRevival();
                Check(!plugin.localDowned && GameManager.Instance.PrimaryPlayer.healthHaver.health == 1f
                    && plugin.specialStarts == 0, "Ordinary rescue was deferred as a special revival.");
            });
            Case("special-hero-committed-not-replayed", delegate {
                EtgMultiplayerPlugin plugin = Scene("revive", false);
                CoopLife life = plugin.coopLives[plugin.mySlot];
                life.revival = CoopRevivalKind.HeroSacrifice;
                life.reviveFloor = plugin.myFloor; life.phase = LifePhaseRecovering;
                Deliver(plugin, Ack(plugin, "revive")); Completed(plugin);
                plugin.ApplyLocalCoopRevival();
                Check(!plugin.localDowned && GameManager.Instance.PrimaryPlayer.healthHaver.health == 1f
                    && plugin.heroSacrificeRoutine == null, "Committed Hero sacrifice was restarted.");
            });
        }
    }
}
