using System;
using System.Reflection;
using Dungeonator;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private void InstallMasteryActiveItemHooks(Harmony harmony, Type hooks)
        {
            MethodInfo yellowChamberCombat = AccessTools.Method(typeof(YellowChamberItem), "OnEnteredCombat", Type.EmptyTypes);
            if (yellowChamberCombat != null)
            {
                harmony.Patch(yellowChamberCombat, prefix: new HarmonyMethod(hooks, "ClientYellowChamberEnteredCombatPrefix"));
            }
            MethodInfo onDamagedPassive = AccessTools.Method(typeof(OnDamagedPassiveItem), "PlayerTookDamage",
                new Type[] { typeof(float), typeof(float), typeof(CoreDamageTypes), typeof(DamageCategory), typeof(Vector2) });
            if (onDamagedPassive != null)
            {
                harmony.Patch(onDamagedPassive, postfix: new HarmonyMethod(hooks, "ClientOnDamagedPassivePostfix"));
            }
            MethodInfo auraDo = AccessTools.Method(typeof(AuraItem), "DoAura", Type.EmptyTypes);
            if (auraDo != null)
            {
                harmony.Patch(auraDo, prefix: new HarmonyMethod(hooks, "ClientAuraItemDoAuraPrefix"));
            }
            MethodInfo tableStun = AccessTools.Method(typeof(TableFlipItem), "HandleStunEffect", Type.EmptyTypes);
            if (tableStun != null)
            {
                harmony.Patch(tableStun, postfix: new HarmonyMethod(hooks, "ClientTableTechStunPostfix"));
            }
            MethodInfo tableHeat = AccessTools.Method(typeof(TableFlipItem), "HandleHeatEffects",
                new Type[] { typeof(FlippableCover) });
            if (tableHeat != null)
            {
                harmony.Patch(tableHeat, postfix: new HarmonyMethod(hooks, "ClientTableTechHeatPostfix"));
            }
            MethodInfo chaffHit = AccessTools.Method(typeof(StunEnemiesInRoomItem), "OnHitGround",
                new Type[] { typeof(DebrisObject) });
            if (chaffHit != null)
            {
                harmony.Patch(chaffHit, postfix: new HarmonyMethod(hooks, "ClientChaffGrenadeHitGroundPostfix"));
            }
            MethodInfo shopStealableUpdate = AccessTools.Method(typeof(BaseShopController), "Update", Type.EmptyTypes);
            if (shopStealableUpdate != null)
            {
                harmony.Patch(shopStealableUpdate, postfix: new HarmonyMethod(hooks, "HostShopStealableSyncPostfix"));
            }
            MethodInfo shopSetStealable = AccessTools.Method(typeof(BaseShopController), "SetCapableOfBeingStolenFrom",
                new Type[] { typeof(bool), typeof(string), typeof(float?) });
            if (shopSetStealable != null)
            {
                harmony.Patch(shopSetStealable, prefix: new HarmonyMethod(hooks, "ShopSetCapableOfBeingStolenFromPrefix"));
            }
            harmony.Patch(AccessTools.Method(typeof(WandOfWonderItem), "CanBeUsed",
                new[] { typeof(PlayerController) }), postfix: new HarmonyMethod(hooks, "ClientWandCanBeUsedPostfix"));
            harmony.Patch(AccessTools.Method(typeof(WandOfWonderItem), "DoEffect",
                new[] { typeof(PlayerController) }), prefix: new HarmonyMethod(hooks, "ClientWandDoEffectPrefix"));
            MethodInfo bottleCanBeUsed = AccessTools.Method(typeof(EmptyBottleItem), "CanBeUsed",
                new Type[] { typeof(PlayerController) });
            if (bottleCanBeUsed != null)
            {
                harmony.Patch(bottleCanBeUsed, postfix: new HarmonyMethod(hooks, "ClientEmptyBottleCanBeUsedPostfix"));
            }
            MethodInfo bottleFullConsumed = AccessTools.Method(typeof(EmptyBottleItem), "BottleFullCanBeConsumed",
                new Type[] { typeof(PlayerController) });
            if (bottleFullConsumed != null)
            {
                harmony.Patch(bottleFullConsumed, postfix: new HarmonyMethod(hooks, "ClientEmptyBottleFullCanBeConsumedPostfix"));
            }
            MethodInfo bottleDoEffect = AccessTools.Method(typeof(EmptyBottleItem), "DoEffect",
                new Type[] { typeof(PlayerController) });
            if (bottleDoEffect != null)
            {
                harmony.Patch(bottleDoEffect, prefix: new HarmonyMethod(hooks, "ClientEmptyBottleDoEffectPrefix"));
            }
            MethodInfo senseDirEffect = AccessTools.Method(typeof(SenseOfDirectionItem), "DoEffect",
                new Type[] { typeof(PlayerController) });
            if (senseDirEffect != null)
            {
                harmony.Patch(senseDirEffect, prefix: new HarmonyMethod(hooks, "ClientSenseOfDirectionDoEffectPrefix"));
            }
            MethodInfo bracketKeyEffect = AccessTools.Method(typeof(DamageEnemiesInRadiusItem), "DoEffect",
                new Type[] { typeof(PlayerController) });
            MethodInfo bracketKeyAffect = AccessTools.Method(typeof(DamageEnemiesInRadiusItem), "AffectEnemy");
            if (bracketKeyEffect != null && bracketKeyAffect != null)
            {
                harmony.Patch(bracketKeyAffect, prefix: new HarmonyMethod(hooks, "BracketKeyDamagePrefix"));
                harmony.Patch(bracketKeyEffect, prefix: new HarmonyMethod(hooks, "ClientBracketKeyDoEffectPrefix"),
                    finalizer: new HarmonyMethod(hooks, "ClientBracketKeyDoEffectFinalizer"));
            }
            MethodInfo radialCharmEffect = AccessTools.Method(typeof(AffectEnemiesInRadiusItem), "DoEffect",
                new Type[] { typeof(PlayerController) });
            if (radialCharmEffect != null)
            {
                harmony.Patch(radialCharmEffect, postfix: new HarmonyMethod(hooks, "ClientRadialCharmDoEffectPostfix"));
            }
            MethodInfo shrinkRoomEffect = AccessTools.Method(typeof(AffectEnemiesInRoomItem), "DoEffect",
                new Type[] { typeof(PlayerController) });
            if (shrinkRoomEffect != null)
            {
                harmony.Patch(shrinkRoomEffect, postfix: new HarmonyMethod(hooks, "ClientShrinkEnemiesDoEffectPostfix"));
            }
            MethodInfo spawnCanBeUsed = AccessTools.Method(typeof(SpawnObjectPlayerItem), "CanBeUsed",
                new Type[] { typeof(PlayerController) });
            if (spawnCanBeUsed != null)
            {
                harmony.Patch(spawnCanBeUsed, postfix: new HarmonyMethod(hooks, "ClientSpawnObjectCanBeUsedPostfix"));
            }
            MethodInfo summonCanBeUsed = AccessTools.Method(typeof(ActiveSummonItem), "CanBeUsed",
                new Type[] { typeof(PlayerController) });
            if (summonCanBeUsed != null)
            {
                harmony.Patch(summonCanBeUsed, postfix: new HarmonyMethod(hooks, "ClientActiveSummonCanBeUsedPostfix"));
            }
            MethodInfo summonLifespan = AccessTools.Method(typeof(ActiveSummonItem), "HandleLifespan",
                new Type[] { typeof(GameObject), typeof(PlayerController) });
            if (summonLifespan != null)
            {
                harmony.Patch(summonLifespan, prefix: new HarmonyMethod(hooks, "ClientActiveSummonHandleLifespanPrefix"));
            }
            MethodInfo cardboardBossSight = AccessTools.Method(typeof(CardboardBoxItem), "CanAnyBossSee",
                new Type[] { typeof(PlayerController) });
            if (cardboardBossSight != null)
            {
                harmony.Patch(cardboardBossSight, postfix: new HarmonyMethod(hooks, "ClientCardboardBoxCanAnyBossSeePostfix"));
            }
            MethodInfo wingsUpdate = AccessTools.Method(typeof(WingsItem), "Update", Type.EmptyTypes);
            if (wingsUpdate != null)
            {
                harmony.Patch(wingsUpdate, postfix: new HarmonyMethod(hooks, "ClientWingsUpdatePostfix"));
            }
            MethodInfo auraSynReload = AccessTools.Method(typeof(AuraSynergyProcessor), "HandleReload",
                new Type[] { typeof(PlayerController), typeof(Gun), typeof(bool) });
            if (auraSynReload != null)
            {
                harmony.Patch(auraSynReload, postfix: new HarmonyMethod(hooks, "ClientAuraSynergyReloadPostfix"));
            }
            MethodInfo barrageSyn = AccessTools.Method(typeof(BarrageSynergyProcessor), "DoAmbientTargetedBarrage",
                new Type[] { typeof(PlayerController) });
            if (barrageSyn != null)
            {
                harmony.Patch(barrageSyn, prefix: new HarmonyMethod(hooks, "ClientBarrageSynergyPrefix"));
            }
            MethodInfo downwellRoll = AccessTools.Method(typeof(DownwellBootsItem), "OnRollStarted",
                new Type[] { typeof(PlayerController), typeof(Vector2) });
            if (downwellRoll != null)
            {
                harmony.Patch(downwellRoll, prefix: new HarmonyMethod(hooks, "ClientBlastBootsRollPrefix"));
            }
            MethodInfo spikedCol = AccessTools.Method(typeof(SpikedArmorItem), "HandleRigidbodyCollision",
                new Type[] { typeof(CollisionData) });
            if (spikedCol != null)
            {
                harmony.Patch(spikedCol, postfix: new HarmonyMethod(hooks, "ClientSpikedArmorCollisionPostfix"));
            }
            MethodInfo pinkGuonHit = AccessTools.Method(typeof(IounStoneOrbitalItem), "OwnerHitByProjectile",
                new Type[] { typeof(Projectile), typeof(PlayerController) });
            if (pinkGuonHit != null)
            {
                harmony.Patch(pinkGuonHit, postfix: new HarmonyMethod(hooks, "ClientPinkGuonHitPostfix"));
            }
            MethodInfo thrownGoopBounce = AccessTools.Method(typeof(ThrownGoopItem), "OnBounced",
                new Type[] { typeof(DebrisObject) });
            if (thrownGoopBounce != null)
            {
                harmony.Patch(thrownGoopBounce, prefix: new HarmonyMethod(typeof(ClientBeeJarBounce), "ClientThrownGoopBouncedPrefix"),
                    postfix: new HarmonyMethod(typeof(ClientBeeJarBounce), "ClientThrownGoopBouncedPostfix"));
            }
            MethodInfo passiveGoop = AccessTools.Method(typeof(PassiveGooperItem), "DoGoop", Type.EmptyTypes);
            if (passiveGoop != null)
            {
                harmony.Patch(passiveGoop,
                    prefix: new HarmonyMethod(hooks, "ClientPassiveGooperDoGoopPrefix"),
                    postfix: new HarmonyMethod(hooks, "ClientPassiveGooperDoGoopPostfix"));
            }
            MethodInfo wingsGoop = AccessTools.Method(typeof(WingsItem), "DoGoop", Type.EmptyTypes);
            if (wingsGoop != null)
            {
                harmony.Patch(wingsGoop, postfix: new HarmonyMethod(hooks, "ClientWingsDoGoopPostfix"));
            }
            MethodInfo cigBounce = AccessTools.Method(typeof(CigaretteItem), "OnBounced",
                new Type[] { typeof(DebrisObject) });
            if (cigBounce != null)
            {
                harmony.Patch(cigBounce, postfix: new HarmonyMethod(hooks, "ClientCigaretteBouncedPostfix"));
            }
            MethodInfo jetpackUpdate = AccessTools.Method(typeof(JetpackItem), "Update", Type.EmptyTypes);
            if (jetpackUpdate != null)
            {
                harmony.Patch(jetpackUpdate, postfix: new HarmonyMethod(hooks, "ClientJetpackUpdatePostfix"));
            }
            MethodInfo spawnDoSpawn = AccessTools.Method(typeof(SpawnObjectPlayerItem), "DoSpawn",
                new Type[] { typeof(PlayerController), typeof(float) });
            if (spawnDoSpawn != null)
            {
                harmony.Patch(spawnDoSpawn, postfix: new HarmonyMethod(hooks, "ClientSpawnObjectMineOrDecoyPostfix"));
            }
            MethodInfo proximityMineStart = AccessTools.Method(typeof(ProximityMine), "Start", Type.EmptyTypes);
            if (proximityMineStart != null)
            {
                harmony.Patch(proximityMineStart, prefix: new HarmonyMethod(hooks, "ClientMineOrDecoyStartPrefix"));
            }
            MethodInfo proximityMineUpdate = AccessTools.Method(typeof(ProximityMine), "Update", Type.EmptyTypes);
            if (proximityMineUpdate != null)
            {
                harmony.Patch(proximityMineUpdate, prefix: new HarmonyMethod(hooks, "ClientMineOrDecoyAuthorityPrefix"));
            }
            MethodInfo decoyStart = AccessTools.Method(typeof(Decoy), "Start", Type.EmptyTypes);
            if (decoyStart != null)
            {
                harmony.Patch(decoyStart, prefix: new HarmonyMethod(hooks, "ClientMineOrDecoyStartPrefix"));
            }
            harmony.Patch(AccessTools.Method(typeof(Decoy), "HandlePreRigidbodyCollision"),
                transpiler: new HarmonyMethod(hooks, "DecoySynergyTranspiler"));
            MethodInfo decoyOnBreak = AccessTools.Method(typeof(Decoy), "OnBreak", Type.EmptyTypes);
            if (decoyOnBreak != null)
            {
                harmony.Patch(decoyOnBreak,
                    prefix: new HarmonyMethod(hooks, "ClientMineOrDecoyAuthorityPrefix"),
                    postfix: new HarmonyMethod(hooks, "HostDecoyOnBreakPostfix"),
                    transpiler: new HarmonyMethod(hooks, "DecoySynergyTranspiler"));
            }
            MethodInfo decoyAttract = AccessTools.Method(typeof(Decoy), "AttractEnemies",
                new Type[] { typeof(RoomHandler) });
            if (decoyAttract != null)
            {
                harmony.Patch(decoyAttract, postfix: new HarmonyMethod(hooks, "HostDecoyAttractEnemiesPostfix"));
            }
            MethodInfo decoyOnDestroy = AccessTools.Method(typeof(Decoy), "OnDestroy", Type.EmptyTypes);
            if (decoyOnDestroy != null)
            {
                harmony.Patch(decoyOnDestroy, prefix: new HarmonyMethod(hooks, "HostDecoyOnDestroyPrefix"));
            }
            MethodInfo remoteMineDetonate = AccessTools.Method(typeof(RemoteMineItem), "DoActiveEffect",
                new Type[] { typeof(PlayerController) });
            if (remoteMineDetonate != null)
            {
                harmony.Patch(remoteMineDetonate, prefix: new HarmonyMethod(hooks, "ClientRemoteMineDetonatePrefix"));
            }
            MethodInfo grappleImpact = AccessTools.Method(typeof(GrappleModule), "ImpactedRigidbody",
                new Type[] { typeof(CollisionData) });
            if (grappleImpact != null)
            {
                harmony.Patch(grappleImpact, postfix: new HarmonyMethod(hooks, "ClientGrappleImpactedRigidbodyPostfix"));
            }
            MethodInfo targetedDoActive = AccessTools.Method(typeof(TargetedAttackPlayerItem), "DoActiveEffect",
                new Type[] { typeof(PlayerController) });
            if (targetedDoActive != null)
            {
                harmony.Patch(targetedDoActive, prefix: new HarmonyMethod(hooks, "ClientTargetedTransmogrifyPrefix"));
            }
            MethodInfo puzzleCheckRitual = AccessTools.Method(typeof(PuzzleBoxItem), "CheckRitual",
                new Type[] { typeof(PlayerController), typeof(bool) });
            if (puzzleCheckRitual != null)
            {
                harmony.Patch(puzzleCheckRitual, prefix: new HarmonyMethod(hooks, "ClientPuzzleBoxCheckRitualPrefix"));
            }
            MethodInfo radialSlowInterfaceDo = AccessTools.Method(typeof(RadialSlowInterface), "DoRadialSlow",
                new Type[] { typeof(Vector2), typeof(RoomHandler) });
            if (radialSlowInterfaceDo != null)
            {
                harmony.Patch(radialSlowInterfaceDo, prefix: new HarmonyMethod(hooks, "ClientItemAuthorityPrefix"),
                    postfix: new HarmonyMethod(hooks, "ClientRadialSlowInterfacePostfix"));
            }
            MethodInfo relodestoneDoEffect = AccessTools.Method(typeof(RelodestoneItem), "DoEffect",
                new Type[] { typeof(PlayerController) });
            if (relodestoneDoEffect != null)
            {
                harmony.Patch(relodestoneDoEffect, postfix: new HarmonyMethod(hooks, "ClientRelodestoneDoEffectPostfix"));
            }
            MethodInfo relodestoneSwitched = AccessTools.Method(typeof(RelodestoneItem), "OnItemSwitched",
                new Type[] { typeof(PlayerController) });
            if (relodestoneSwitched != null)
            {
                harmony.Patch(relodestoneSwitched, prefix: new HarmonyMethod(hooks, "ClientRelodestoneStopPrefix"));
            }
            MethodInfo relodestonePreDrop = AccessTools.Method(typeof(RelodestoneItem), "OnPreDrop",
                new Type[] { typeof(PlayerController) });
            if (relodestonePreDrop != null)
            {
                harmony.Patch(relodestonePreDrop, prefix: new HarmonyMethod(hooks, "ClientRelodestoneStopPrefix"));
            }
            MethodInfo fortuneFavorDoEffect = AccessTools.Method(typeof(FortuneFavorItem), "DoEffect",
                new Type[] { typeof(PlayerController) });
            if (fortuneFavorDoEffect != null)
            {
                harmony.Patch(fortuneFavorDoEffect, postfix: new HarmonyMethod(hooks, "ClientFortuneFavorDoEffectPostfix"));
            }
            MethodInfo ratPackEatBullet = AccessTools.Method(typeof(RatPackItem), "EatBullet",
                new Type[] { typeof(Projectile) });
            if (ratPackEatBullet != null)
            {
                harmony.Patch(ratPackEatBullet, prefix: new HarmonyMethod(hooks, "ClientRatPackEatBulletPrefix"));
            }
            MethodInfo gunDepletionUpdate = AccessTools.Method(typeof(SpawnItemOnGunDepletion), "Update",
                Type.EmptyTypes);
            if (gunDepletionUpdate != null)
            {
                harmony.Patch(gunDepletionUpdate, prefix: new HarmonyMethod(hooks, "ClientGunDepletionChestPrefix"));
            }
            MethodInfo localDepletionChestOpen = AccessTools.Method(typeof(Chest), "Open",
                new Type[] { typeof(PlayerController) });
            if (localDepletionChestOpen != null)
            {
                HarmonyMethod localChestOpenPrefix = new HarmonyMethod(hooks, "ClientLocalGunDepletionChestOpenPrefix");
                localChestOpenPrefix.priority = Priority.First;
                harmony.Patch(localDepletionChestOpen,
                    prefix: localChestOpenPrefix,
                    finalizer: new HarmonyMethod(hooks, "ClientLocalGunDepletionChestOpenFinalizer"));
            }
        }

        private const byte ShopStealableOnTrapAction = 0xB5;
        private const byte ShopStealableOffTrapAction = 0xB4;
        private readonly ShopStealableCore shopStealable = new ShopStealableCore(ShopStealableTrapId);

        private static int ShopStealableTrapId(BaseShopController shop)
        {
            return EnvironmentId(EnvironmentTrap, shop);
        }

        private static bool ShopSetCapableOfBeingStolenFromPrefix(BaseShopController __instance, bool __0, string __1)
        {
            if (!__0 || __1 != "Decoy" || __instance == null) return true;
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || plugin.remoteOwnedDecoyInstanceIds.Count == 0) return true;
            RoomHandler shopRoom = __instance.GetAbsoluteParentRoom();
            if (shopRoom == null) return true;
            Decoy[] decoys = UnityEngine.Object.FindObjectsOfType<Decoy>();
            if (decoys == null || decoys.Length == 0) return true;
            bool sawRemoteInShop = false;
            for (int i = 0; i < decoys.Length; i++)
            {
                Decoy d = decoys[i];
                if (d == null || !d.gameObject.activeInHierarchy) continue;
                RoomHandler decoyRoom = d.transform.position.GetAbsoluteRoom();
                if (decoyRoom != shopRoom) continue;
                if (!plugin.remoteOwnedDecoyInstanceIds.Contains(d.GetInstanceID()))
                    return true;
                sawRemoteInShop = true;
            }
            return !sawRemoteInShop;
        }

        private static void PublishShopStealableUpdate(EtgMultiplayerPlugin plugin, BaseShopController shop)
        {
            if (plugin == null || plugin.IsClient || !plugin.hosting || !plugin.sessionStarted || shop == null) return;
            plugin.shopStealable.EnterFloor(plugin.hostFloorCounter);
            int id = ShopStealableTrapId(shop);
            if (id <= 0) return;
            bool stealable = shop.IsCapableOfBeingStolenFrom;
            if (stealable)
            {
                System.Reflection.BindingFlags bf = System.Reflection.BindingFlags.Instance
                    | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public;
                System.Reflection.FieldInfo flagField = shop.GetType().GetField("m_capableOfBeingStolenFrom", bf);
                object flag = flagField != null ? flagField.GetValue(shop) : null;
                System.Reflection.FieldInfo overridesField = flag != null ? flag.GetType().GetField("m_overrides", bf) : null;
                System.Collections.IList overrides = overridesField != null
                    ? overridesField.GetValue(flag) as System.Collections.IList : null;
                if (overrides != null && overrides.Count > 0)
                {
                    bool hasSharedOverride = false;
                    for (int i = 0; i < overrides.Count; i++)
                    {
                        object entry = overrides[i];
                        if (entry == null) continue;
                        System.Reflection.FieldInfo keyField = entry.GetType().GetField("key", bf);
                        string key = keyField != null ? keyField.GetValue(entry) as string : null;
                        bool isLocalOnlyKey = key == "RadialCharmItem"
                            || key == "RadialSlowItem"
                            || key == "StunEnemiesInRoomItem"
                            || key == "Decoy"
                            || (!string.IsNullOrEmpty(key) && key.StartsWith("HostRadialSlowShop_", StringComparison.Ordinal));
                        if (!isLocalOnlyKey)
                        {
                            hasSharedOverride = true;
                            break;
                        }
                    }
                    if (!hasSharedOverride) stealable = false;
                }
            }
            if (!plugin.shopStealable.TryRecordChange(id, stealable)) return;
            byte action = stealable ? ShopStealableOnTrapAction : ShopStealableOffTrapAction;
            EnvironmentState state;
            if (!plugin.environmentState.environmentStates.TryGetValue(id, out state))
            {
                state = new EnvironmentState { id = id, kind = EnvironmentTrap, position = shop.transform.position };
                plugin.environmentState.environmentStates[id] = state;
            }
            state.kind = EnvironmentTrap;
            state.position = shop.transform.position;
            state.switchDirection = action;
            state.revision++;
            if (state.revision == 0) state.revision = 1;
            plugin.PublishEnvironmentState(state, EnvironmentTriggered, action);
        }

        private static bool ReplayShopStealableTrap(EtgMultiplayerPlugin plugin, byte[] packet, ref bool result)
        {
            if (plugin == null || !plugin.IsClient || !plugin.sessionStarted
                || packet == null || packet.Length < EnvironmentPacketSize || packet[25] != EnvironmentTrap)
                return true;
            byte action = packet[EnvironmentFlipDirectionOffset];
            if (action != ShopStealableOnTrapAction && action != ShopStealableOffTrapAction) return true;
            int id = BitConverter.ToInt32(packet, 8);
            Vector2 position = new Vector2(BitConverter.ToSingle(packet, 16), BitConverter.ToSingle(packet, 20));
            BaseShopController shop = plugin.shopStealable.FindShopByTrapIdOrPosition(StaticReferenceManager.AllShops, id, position);
            if (shop == null)
            {
                result = false;
                return false;
            }
            shop.SetCapableOfBeingStolenFrom(action == ShopStealableOnTrapAction, "HostShopStealSync");
            result = true;
            return false;
        }
    }
}
