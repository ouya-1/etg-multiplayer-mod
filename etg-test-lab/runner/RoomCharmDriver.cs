using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Dungeonator;
using EtgMultiplayer;
using UnityEngine;

public sealed partial class EtgLabDriver
{
    IEnumerator ObserveRoomCharm(EtgMultiplayerPlugin mod, PlayerController player, string test)
    {
        bool yellow = test == "yellow";
        bool entry = test == "sniper-entry";
        bool stowed = test == "sniper-stowed";
        CheckSyn(yellow || test == "sniper" || entry || stowed, "Unknown charm test");
        bool host = role == "host";
        var dungeon = GameManager.Instance.Dungeon;
        RoomHandler room = dungeon.data.Entrance;
        Vector2 center;
        if (entry)
        {
            sweepDeadline = SynNow + 25;
            while (player.IsInputOverridden || player.CurrentRoom != room) yield return null;
            if (!host) OwnFile("charm-destination", SSPosition(BatRoute(dungeon, player.CenterPosition).Last().ToCenterVector2()));
            foreach (object tick in RegressionBarrier("charm-map")) yield return null;
            center = SSParsePosition(PickupRead("charm-destination"));
            room = dungeon.GetRoomFromPosition(center.ToIntVector2());
            CheckSyn(room != null && room != dungeon.data.Entrance, "Invalid destination");
        }
        else
        {
            foreach (object tick in WalkSplitRoute(player, "host")) yield return null;
            center = SSParsePosition(PickupRead("bat-pos-client"));
        }
        var states = (IDictionary)Member(mod, "enemyStates");
        var pending = (IDictionary)Member(mod, "remoteYellowChamberCharmed");
        var targets = new List<RegressionTarget>();
        Gun rifle = null, original = player.CurrentGun;
        int entries = 0;
        Action entered = delegate { entries++; };
        Vector2? savedAim = player.forceAimPoint;
        player.OnEnteredCombat += entered;
        try
        {
            if (!host)
            {
                rifle = player.inventory.AddGunToInventory((Gun)PickupObjectDatabase.GetById(49), true);
                CheckSyn(rifle != null && player.CurrentGun == rifle, "No equipped rifle");
                if (yellow)
                {
                    LootEngine.GivePrefabToPlayer(PickupObjectDatabase.GetById(570).gameObject, player);
                    player.passiveItems.OfType<YellowChamberItem>().Single().ChanceToHappen = 1f;
                }
                if (stowed)
                {
                    LootEngine.GivePrefabToPlayer(PickupObjectDatabase.GetById(492).gameObject, player);
                    player.inventory.ChangeGun(player.inventory.AllGuns.IndexOf(original) - player.inventory.AllGuns.IndexOf(rifle));
                }
                player.stats.RecalculateStats(player, false, false);
            }
            sweepDeadline = SynNow + 46;
            for (int wave = 1; wave <= (entry ? 1 : 2); wave++)
            {
                if (!host && !yellow && (entry || wave == 2))
                {
                    if (stowed) player.inventory.ChangeGun(player.inventory.AllGuns.IndexOf(rifle) - player.inventory.AllGuns.IndexOf(original));
                    else LootEngine.GivePrefabToPlayer(PickupObjectDatabase.GetById(492).gameObject, player);
                    player.stats.RecalculateStats(player, false, false);
                }
                double ready = SynNow + .7;
                while (SynNow < ready) yield return null;
                bool synergy = player.HasActiveBonusSynergy(CustomSynergyType.SNIPER_WOLF);
                CheckSyn(synergy == (!host && !yellow && (entry || wave == 2)), "Wrong SNIPER_WOLF equipment state");
                string fields = "{\"case\":" + Quote(test) + ",\"wave\":" + wave + ",\"synergy\":" + SynBool(synergy)
                    + ",\"wolf\":" + SynBool(player.HasPassiveItem(492))
                    + ",\"gun\":" + player.CurrentGun.PickupObjectId + ",\"yellow\":" + SynBool(player.HasPassiveItem(570))
                    + ",\"arena\":" + Quote(room.area.basePosition.ToString());
                foreach (object tick in RegressionBarrier("charm-ready-" + wave)) yield return null;
                int start = targets.Count;
                for (int index = 0; index < 2; index++)
                {
                    var target = new RegressionTarget { guid = !yellow && index == 0 ? "31a3ea0c54a745e182e22ea54844a82d" : "01972dee89fc4404a5c408d50007dad5" };
                    if (host)
                    {
                        Vector2 at = PickupCells(room, center, new[] { 5f, 4f, 6f }).First(cell =>
                            (entry ? Pathfinding.Pathfinder.Instance.IsPassable(cell.ToIntVector2(), IntVector2.One, CellTypes.FLOOR)
                                : EnemyStandCell(dungeon, room, cell.ToIntVector2())) && Vector2.Distance(cell, center) > 3
                            && targets.All(other => other.actor == null || Vector2.Distance(cell, other.actor.CenterPosition) > 3));
                        target.actor = AIActor.Spawn(EnemyDatabase.GetOrLoadByGuid(target.guid), at.ToIntVector2(), room, false,
                            default(AIActor.AwakenAnimationType), !entry);
                        CheckSyn(target.actor != null, "Missing charm spawn");
                        EmitEvent("charm_spawn", fields + ",\"guid\":" + Quote(target.guid) + ",\"engaged\":" + SynBool(target.actor.HasBeenEngaged) + "}");
                    }
                    targets.Add(target);
                }
                if (entry)
                {
                    foreach (object tick in WalkSplitRoute(player, "client")) yield return null;
                    CheckSyn((player.CurrentRoom == room) == !host, "Player did not enter the prepared room");
                }
                fields += ",\"room\":" + Quote(player.CurrentRoom.GetRoomName());
                foreach (var target in targets.Skip(start))
                {
                    string tag = "charm-wire-" + targets.IndexOf(target);
                    while (target.wire < 0 || states[target.wire] == null || Member(states[target.wire], "actor") as AIActor == null)
                    {
                        CheckSyn(SynNow < sweepDeadline, "Missing paired charm target " + tag);
                        if (host && target.wire < 0)
                        {
                            foreach (DictionaryEntry pair in states)
                                if (ReferenceEquals(Member(pair.Value, "actor"), target.actor))
                                {
                                    target.wire = (int)pair.Key;
                                    OwnFile(tag, target.wire.ToString(Invariant));
                                    break;
                                }
                        }
                        if (!host && PickupRead(tag) != null) target.wire = Int32.Parse(PickupRead(tag), Invariant);
                        yield return null;
                    }
                    target.actor = (AIActor)Member(states[target.wire], "actor");
                    CheckSyn(target.actor.EnemyGuid == target.guid && target.actor.GetComponent<NativeEnemyQuarantine>() == null, "Wrong charm binding");
                }
                var last = new Dictionary<int, string>();
                double begin = SynNow, fireAt = begin + 2.0;
                string lastSprite = null;
                while (SynNow < begin + (yellow && wave == 1 ? 9 : 3))
                {
                    foreach (var target in targets)
                    {
                        var actor = target.actor;
                        object state = states[target.wire];
                        bool bound = state != null && actor != null && ReferenceEquals(Member(state, "actor"), actor);
                        string data = ",\"wire\":" + target.wire + ",\"bound\":" + SynBool(bound) + ",\"exists\":" + SynBool(actor != null)
                            + ",\"entries\":" + entries + ",\"tracked\":" + pending.Count + ",\"combat\":" + SynBool(room.HasActiveEnemies(RoomHandler.ActiveEnemyType.RoomClear));
                        if (bound) data += ",\"engaged\":" + SynBool(host ? actor.HasBeenEngaged : (bool)Member(state, "engaged"))
                            + ",\"sniper\":" + SynBool(actor.IdentifierForEffects == AIActor.EnemyTypeIdentifier.SNIPER_TYPE)
                            + ",\"players\":" + SynBool(actor.CanTargetPlayers) + ",\"enemies\":" + SynBool(actor.CanTargetEnemies)
                            + ",\"ignored\":" + SynBool(actor.IgnoreForRoomClear) + ",\"tint\":" + SynBool(actor.HasSourcedOverrideColor("charm"))
                            + ",\"hp\":" + PickupNum(actor.healthHaver.GetCurrentHealth());
                        if (!last.ContainsKey(target.wire) || last[target.wire] != data)
                        {
                            EmitEvent("charm_state", fields + data + "}");
                            last[target.wire] = data;
                        }
                    }
                    if (yellow && wave == 1 && SynNow > begin + 1.5)
                    {
                        if (!host && SynNow >= fireAt)
                        {
                            var victim = targets.FirstOrDefault(target => target.actor != null && target.actor.CanTargetPlayers && !target.actor.healthHaver.IsDead);
                            if (victim != null && targets.Any(target => target.actor != null && !target.actor.CanTargetPlayers))
                            {
                                player.forceAimPoint = victim.actor.CenterPosition;
                                if (SynNow > begin + 2.4)
                                {
                                    EmitEvent("charm_shot", fields + ",\"wire\":" + victim.wire + "}");
                                    rifle.Attack();
                                    fireAt = SynNow + 1.3;
                                }
                            }
                        }
                        if (host && pending.Count == 0)
                        {
                            var animator = UnityEngine.Object.FindObjectsOfType<tk2dSpriteAnimator>().FirstOrDefault(candidate =>
                                candidate.sprite != null && candidate.sprite.GetCurrentSpriteDef() != null
                                && candidate.sprite.GetCurrentSpriteDef().name.StartsWith("kthuliber_tentacles_", StringComparison.Ordinal));
                            string sprite = animator == null ? "absent" : animator.sprite.GetCurrentSpriteDef().name;
                            if (lastSprite != sprite) EmitEvent("charm_tentacle", fields + ",\"sprite\":" + Quote(sprite)
                                + ",\"offscreenUpdate\":" + SynBool(animator != null && animator.alwaysUpdateOffscreen) + "}");
                            lastSprite = sprite;
                        }
                    }
                    yield return null;
                }
                foreach (object tick in RegressionBarrier("charm-observed-" + wave)) yield return null;
            }
        }
        finally
        {
            player.OnEnteredCombat -= entered;
            player.forceAimPoint = savedAim;
        }
    }
}
