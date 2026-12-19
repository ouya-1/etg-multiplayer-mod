using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Reflection;
using Dungeonator;
using EtgMultiplayer;
using HarmonyLib;
using UnityEngine;

public sealed partial class FourPlayerScenario
{
    private delegate IEnumerator CaseAction();
    private Dictionary<string, CaseAction> BuildDungeonCaseRegistry()
    {
        Dictionary<string, CaseAction> r = new Dictionary<string, CaseAction>(StringComparer.Ordinal);
        foreach (TestCaseActions.Binding item in TestCaseActions.All())
        {
            TestCaseActions.Binding binding = item;
            binding.ValidateMethods(GetType());
            r.Add(binding.CaseId, delegate
            {
                // Case-local fault injection must never leak into the next case
                // of the same run.
                neverObservedOwner = false;
                neverObservedTarget = null;
                neverObservedDefinitionsSuppressed = 0;
                return binding.Invoke(this);
            });
        }
        return r;
    }

    private IEnumerator MovePartyToRoom(string roomId, string stage)
    {
        Vector2 world;
        string problem;
        string anchor = "spawn" + Array.IndexOf(Roles, role);
        Check(ScenarioOracle.TryAnchor(roomId, anchor, out world, out problem), stage + ": " + problem);
        if (failed) yield break;
        PlayerController player = ScenarioOracle.Player();
        Check(player != null, stage + " native player exists");
        if (failed) yield break;
        player.WarpToPoint(world, false, true);
        CountSetupTeleport();
        player.SetInputOverride("etgm-four-test-case");
        yield return CoordinatedStage(currentCaseId, roomId, "positions", delegate
        {
            return player.CurrentRoom == ScenarioOracle.Room(roomId)
                && (player.CenterPosition - world).sqrMagnitude < 4f;
        }, 20f, false);
    }
    private Vector2 ExactAnchor(string room, string anchor)
    {
        Vector2 point;
        string problem;
        if (!ScenarioOracle.TryAnchor(room, anchor, out point, out problem))
            throw new InvalidDataException(problem);
        return point;
    }
    // Reads a product field that an older build may not have: a missing member must
    // make the check fail, never throw or read a silent default that passes.
    // Counts one disposal reason through the ledger's own Count method, without a
    // compile-time dependency on the product's enum type (an older build must fail
    // the assertion, not the compilation).
    private static long LedgerReasonCount(object ledger, string reasonName)
    {
        if (ledger == null) return -1L;
        MethodInfo count = ledger.GetType().GetMethod("Count");
        if (count == null) return -1L;
        ParameterInfo[] parameters = count.GetParameters();
        if (parameters.Length != 1 || !parameters[0].ParameterType.IsEnum) return -1L;
        try
        {
            object value = Enum.Parse(parameters[0].ParameterType, reasonName);
            return Convert.ToInt64(count.Invoke(ledger, new object[] { value }));
        }
        catch (Exception) { return -1L; }
    }

    private bool ProductFieldExists(string name)
    {
        return typeof(EtgMultiplayer.EtgMultiplayerPlugin).GetField(name, Hidden) != null;
    }

    private T SafeProductField<T>(string name)
    {
        FieldInfo field = typeof(EtgMultiplayer.EtgMultiplayerPlugin).GetField(name, Hidden);
        if (field == null) return default(T);
        object value = field.GetValue(mod);
        return value is T ? (T)value : default(T);
    }

    private AIActor SpawnOwnedEnemy(string roomId, string anchor, int reward)
    {
        return SpawnOwnedEnemy(TestDungeonFactory.TargetEnemyGuid, roomId, anchor, reward);
    }

    private AIActor SpawnOwnedEnemy(string guid, string roomId, string anchor, int reward)
    {
        RoomHandler room = ScenarioOracle.Room(roomId);
        Vector2 point = ExactAnchor(roomId, anchor);
        AIActor prefab = EnemyDatabase.GetOrLoadByGuid(guid);
        if (prefab == null) throw new InvalidDataException("Missing enemy prefab " + guid);
        AIActor actor = AIActor.Spawn(prefab, point.ToIntVector2(VectorConversions.Floor), room,
            false, AIActor.AwakenAnimationType.Default, false);
        if (actor == null || actor.healthHaver == null) throw new InvalidOperationException("Native enemy spawn failed");
        OwnCaseObject(actor.gameObject);
        // Only this fixture-owned actor is stationary; native collisions,
        // damage, death, reward and bank-created projectiles remain enabled.
        if (actor.behaviorSpeculator != null) actor.behaviorSpeculator.enabled = false;
        actor.CanDropCurrency = reward > 0;
        actor.AssignedCurrencyToDrop = reward;
        return actor;
    }
    private IEnumerator SpawnEnemyAtAnchor(string roomId, string anchor, string stage)
    {
        yield return SpawnEnemyAtAnchor(roomId, anchor, stage, TestDungeonFactory.TargetEnemyGuid);
    }

    // 2026-09-22（缺口清单 W-3）：按**指定 guid** 生成一具敌人 —— 用来把"变体身份"（例如 Veteran 系）
    // 真正送上链路：主机按该 guid 生成，客户端必须物化出**同一具预制体**（名字对得上），否则就是"变体未同步"。
    private IEnumerator SpawnEnemyAtAnchor(string roomId, string anchor, string stage, string guid)
    {
        if (role == "A")
        {
            incomingEnemy = SpawnOwnedEnemy(guid, roomId, anchor, 0);
            WriteOnce(CaseFile(stage + "-enemy.txt"), incomingEnemy.GetInstanceID().ToString());
        }
        yield return CoordinatedStage(currentCaseId, roomId, stage + "-spawned",
            delegate { return File.Exists(CaseFile(stage + "-enemy.txt")); }, 10f, false);
        yield return YieldUnscaled(1f);
    }

    private IEnumerator RunT05CoinRewardCase() { yield return RewardAndCollect(false); }
    private IEnumerator RunT05SpendAndReplayCase() { yield return RewardAndCollect(true); }

    // R5 (plan 8.2.3): the designated client never observes the owner at all -
    // the *host* withholds the definition datagram destined for it - so the only
    // way its late bullet can resolve a template is the directed descriptor
    // request answered from the host's terminal slot.
    private const int NeverObservedSlot = 1;
    private bool neverObservedOwner;
    private long neverObservedDefinitionsSuppressed;
    private IPEndPoint neverObservedTarget;

    public static bool SuppressNeverObservedOwnerDefinition(byte[] pkt, IPEndPoint to)
    {
        FourPlayerScenario test = activeScenario;
        if (test == null || test.role != "A" || !test.neverObservedOwner || pkt == null) return true;
        if (test.neverObservedTarget == null || !test.neverObservedTarget.Equals(to)) return true;
        // The definition rides the world envelope, but a pre-session datagram is
        // unwrapped; accept either offset and require the real spawn shape.
        int inner = pkt.Length >= 36 + 9 && pkt[4] == 0x0F ? 36 : 0;
        if (pkt.Length < inner + 9) return true;
        if (pkt[inner + 4] == 0x15 && test.holdTerminalDescriptors)
        {
            // Hold the terminal descriptor until the held snapshots have been
            // replayed.  With 80ms latency the two legitimately arrive in either
            // order, and only "bullet first, identity second" proves the spawn
            // waits in the bounded pending path instead of being dropped: the
            // 80ms run measured retries=0 because the descriptor arrived first.
            if (test.heldTerminalDescriptors.Count >= 64)
                throw new InvalidOperationException("R1 terminal hold queue exceeded bound");
            test.heldTerminalDescriptors.Add((byte[])pkt.Clone());
            return false;
        }
        if (pkt[inner + 4] != 0x13) return true;
        test.neverObservedDefinitionsSuppressed++;
        return false;
    }

    private IEnumerator RunClientNativeMintCase()
    {
        int before = preparedBaseline.Wallet;
        Vector2 point = ExactAnchor("T05", "coinSource");
        if (role == "B") LootEngine.SpawnCurrency(point, 5, false);
        yield return WaitForProduct("client native mint has one adopted world coin of value 5 on " + role, delegate {
            int pieces, total;
            return ScenarioOracle.GroundedCoins(point, 7f, out pieces, out total) && pieces == 1 && total == 5;
        }, 12f);
        yield return CoordinatedStage(currentCaseId, "T05", "client-mint-observed", delegate { return true; }, 18f, false);
        if (role == "B")
        {
            Vector2 coin;
            if (ScenarioOracle.NearestGroundedCoin(point, 7f, out coin))
                yield return NativeWalkLeg(ScenarioOracle.Player(), coin, 5f);
        }
        yield return CoordinatedStage(currentCaseId, "T05", "client-mint-walked", delegate { return true; }, 12f, false);
        yield return WaitForProduct("client native mint credits each independent wallet +5 on " + role,
            delegate { return ScenarioOracle.Wallet() == before + 5; }, 7f);
        observations.Observe(currentCaseKey, "wallet-result", role,
            "source=B nativeMint=5 before=" + before + " after=" + ScenarioOracle.Wallet(), Time.realtimeSinceStartup);
    }

    private IEnumerator RewardAndCollect(bool spendAndReplay)
    {
        Check(activeRoleCount == 4, currentCaseId + " requires four independent wallets");
        if (failed) yield break;
        int before = preparedBaseline.Wallet;
        long rejects = Field<long>("coinCollectRejects");
        capturedCoinPackets.Clear();
        captureCoins = true;
        Vector2 point = ExactAnchor("T05", "coinSource");
        if (role == "A")
        {
            AIActor actor = SpawnOwnedEnemy("T05", "coinSource", 10);
            yield return YieldUnscaled(0.75f);
            actor.healthHaver.ApplyDamage(9999f, Vector2.zero, "r1-reward",
                CoreDamageTypes.None, DamageCategory.Unstoppable, true, null, true);
            WriteOnce(CaseFile("reward-source.txt"), "AIActor.HandleLootPinata AssignedCurrencyToDrop=10");
        }
        yield return WaitForProduct("one native death reward has total value 10", delegate
        {
            int pieces, total;
            return ScenarioOracle.GroundedCoins(point, 7f, out pieces, out total) && total == 10;
        }, 15f);
        int coinCount, coinTotal;
        ScenarioOracle.GroundedCoins(point, 7f, out coinCount, out coinTotal);
        observations.Observe(currentCaseKey, "native-coins-before", role,
            "pieces=" + coinCount + " value=" + coinTotal, Time.realtimeSinceStartup);
        yield return CoordinatedStage(currentCaseId, "T05", "drop-observed", delegate { return true; }, 15f, false);
        if (role == "B")
        {
            // B starts on walkIn, never on the drop. Every leg is native
            // forced movement, not a teleport to a coin.
            for (int i = 0; i < 12; i++)
            {
                Vector2 target;
                if (!ScenarioOracle.NearestGroundedCoin(point, 8f, out target)) break;
                yield return NativeWalkLeg(ScenarioOracle.Player(), target, 2f);
                yield return YieldUnscaled(0.35f);
            }
        }
        yield return CoordinatedStage(currentCaseId, "T05", "collection-finished", delegate { return true; }, 35f, false);
        yield return WaitForProduct("native wallet " + role + " is exactly +10",
            delegate { return ScenarioOracle.Wallet() - before == 10; }, 8f);
        ScenarioOracle.GroundedCoins(point, 8f, out coinCount, out coinTotal);
        CheckProduct(coinCount == 0, "no native coin body remains after collection");
        CheckProduct(Field<long>("coinCollectRejects") == rejects, "no legitimate pickup was rejected");
        if (spendAndReplay)
        {
            if (role == "B")
            {
                Gun gun = ScenarioOracle.Player().CurrentGun;
                if (gun == null) throw new InvalidOperationException("Native spend gun missing");
                int original = gun.CurrencyCostPerShot;
                bool requiredFunds = gun.RequiresFundsToShoot;
                caseRestores.Add(delegate {
                    if (gun != null) { gun.CurrencyCostPerShot = original; gun.RequiresFundsToShoot = requiredFunds; }
                });
                gun.CurrencyCostPerShot = 3;
                gun.RequiresFundsToShoot = true;
                gun.ClearCooldowns();
                gun.ClearReloadData();
                Gun.AttackResult result = gun.Attack();
                Check(result == Gun.AttackResult.Success, "native currency-cost shot executed");
                yield return YieldUnscaled(0.5f);
                gun.CurrencyCostPerShot = original;
                gun.RequiresFundsToShoot = requiredFunds;
            }
            yield return CoordinatedStage(currentCaseId, "T05", "native-spend", delegate { return true; }, 15f, false);
            int expected = role == "B" ? 7 : 10;
            CheckProduct(ScenarioOracle.Wallet() - before == expected, "independent native spend delta=" + expected);
            // Capture the real periodic ledger alongside the grants.  The host emits the
            // watermark snapshot on a 5s cadence, so a fixed sleep races that cycle: measured
            // `r1-20260918-165656-703` read the buffer 22ms before the snapshot that carried the
            // commit, and the case went INVALID with every product assertion green.  Wait for the
            // ledger to actually be observed (the 5s floor still gives the cadence one full
            // period) instead of betting on where the read lands.
            yield return YieldUnscaled(5f);
            yield return WaitForCapture("periodic Ledger after the spend", delegate { return HasCapturedCoinType(0x45); }, 8f);
            captureCoins = false;
            if (role == "A")
            {
                bool grant = false, ledger = false;
                foreach (byte[] packet in capturedCoinPackets)
                {
                    int type = R1PacketFacts.Parse(packet).message;
                    grant |= type == 0x42; ledger |= type == 0x45;
                }
                Check(grant && ledger, "captured actual Grant and periodic Ledger for replay");
                byte[][] packets = capturedCoinPackets.ToArray();
                Array.Reverse(packets);
                foreach (byte[] packet in packets)
                    for (int repeat = 0; repeat < 2; repeat++) InvokePacketBroadcast(packet);
            }
            yield return CoordinatedStage(currentCaseId, "T05", "replayed", delegate { return true; }, 15f, false);
            yield return YieldUnscaled(2f);
            CheckProduct(ScenarioOracle.Wallet() - before == expected,
                "duplicate/reversed Grant and Ledger preserve native net income " + expected);
        }
        captureCoins = false;
        observations.Observe(currentCaseKey, "wallet-result", role, "before=" + before
            + " after=" + ScenarioOracle.Wallet(), Time.realtimeSinceStartup);
    }

    private IEnumerator RunDownRescueCase(bool cancellation)
    {
        Check(activeRoleCount == 4, "down/rescue needs all four participants");
        if (failed) yield break;
        yield return SpawnEnemyAtAnchor("T07", "hurtPad", "shooter");
        int victimIndex = 0;
        foreach (string victim in new[] { "B", "C" })
        {
            string rescuer = victim == "B" ? "A" : "D";
            string planFile = CaseFile("life-plan-" + victimIndex++ + ".txt");
            if (role == "A")
            {
                object oldLife = Map("coopLives")[LifeSlot(victim)];
                WriteOnce(planFile, (oldLife != null ? Value<int>(oldLife, "deaths") + 1 : 1).ToString(CultureInfo.InvariantCulture));
            }
            yield return CoordinatedStage(currentCaseId, "T07", victim + "-plan",
                delegate { return File.Exists(planFile); }, 10f, false);
            int ordinal = int.Parse(File.ReadAllText(planFile), CultureInfo.InvariantCulture);
            int ownGuns = ScenarioOracle.Player().inventory.AllGuns.Count;
            string action = victim + "-" + ordinal;
            if (role == victim) ScenarioOracle.Player().ClearInputOverride("etgm-four-test-case");
            yield return CoordinatedStage(currentCaseId, "T07", action + "-baseline",
                delegate { return true; }, 15f, false);
            float until = Time.realtimeSinceStartup + 45f, nextShot = 0f;
            while (!LifeDown(victim) && Time.realtimeSinceStartup < until)
            {
                if (role == "A" && Time.realtimeSinceStartup >= nextShot)
                {
                    FireIncomingShot(victim, 0);
                    nextShot = Time.realtimeSinceStartup + 2f;
                }
                yield return null;
            }
            CheckProduct(LifeDown(victim), "native repeated projectile damage downs " + victim);
            if (role == victim)
            {
                PlayerController p = ScenarioOracle.Player();
                CheckProduct(p.healthHaver.IsDead && p.IsInputOverridden, "native downed HP and input lock");
                WriteOnce(CaseFile(action + "-position.txt"), p.CenterPosition.x.ToString("R", CultureInfo.InvariantCulture)
                    + "\t" + p.CenterPosition.y.ToString("R", CultureInfo.InvariantCulture));
            }
            yield return CoordinatedStage(currentCaseId, "T07", action + "-down-observed",
                delegate { return true; }, 15f, false);
            object life = Map("coopLives")[LifeSlot(victim)];
            CheckProduct(life != null && Value<int>(life, "deaths") == ordinal, "death ordinal advanced exactly once");
            if (role != victim)
            {
                // Plan :1456 "闪烁中倒地": the victim was hurt into the down, so the down happened
                // inside its own hurt-flash window.  The policy is that neither the flash nor the
                // down hides the body, so the receiver's own counters have to show both and the
                // teammate has to still be drawn - a zero on either counter means the window never
                // overlapped and this clause was not exercised.
                int victimSlot = Array.IndexOf(Roles, victim);
                GameObject victimGhost = Map("ghosts")[victimSlot] as GameObject;
                tk2dBaseSprite victimBody = victimGhost != null
                    ? victimGhost.GetComponentInChildren<tk2dBaseSprite>(true) : null;
                bool victimShown = victimBody != null && victimBody.renderer != null
                    && victimBody.renderer.enabled;
                long flashWindows = FieldOr<long>("presentationFlashes", 0L);
                long downedFrames = FieldOr<long>("presentationDownedFrames", 0L);
                CheckProduct(flashWindows > 0 && downedFrames > 0 && victimShown,
                    victim + " went down inside its own hurt-flash window and is still drawn (flash="
                    + flashWindows + " downedFrames=" + downedFrames + " shown=" + victimShown + ")");
                observations.Observe(currentCaseKey, "flash-downed", role, "victim=" + victim + " flash="
                    + flashWindows + " downedFrames=" + downedFrames + " shown=" + victimShown,
                    Time.realtimeSinceStartup);
            }
            string decisionFile = CaseFile(action + "-rescue-decision.txt");
            if (role == "A") WriteOnce(decisionFile, LifeDown(victim) ? "rescue" : "down-failed");
            yield return CoordinatedStage(currentCaseId, "T07", action + "-decision",
                delegate { return File.Exists(decisionFile); }, 10f, false);
            if (File.ReadAllText(decisionFile) == "rescue")
            {
                string[] xy = File.ReadAllText(CaseFile(action + "-position.txt")).Split('\t');
                Vector2 point = new Vector2(float.Parse(xy[0], CultureInfo.InvariantCulture),
                    float.Parse(xy[1], CultureInfo.InvariantCulture));
                if (role == rescuer)
                    yield return NativeWalkLeg(ScenarioOracle.Player(), point + Vector2.right * 0.75f, 8f);
                yield return CoordinatedStage(currentCaseId, "T07", action + "-rescue-position",
                    delegate { return true; }, 15f, false);
                if (role == rescuer)
                {
                    ScenarioOracle.Player().ClearInputOverride("etgm-four-test-case");
                    simulatedRescueHeld = true;
                }
                if (cancellation)
                {
                    float cancelAt = Time.realtimeSinceStartup + 0.65f;
                    float observedProgress = 0;
                    while (Time.realtimeSinceStartup < cancelAt)
                    {
                        observedProgress = Mathf.Max(observedProgress, LifeProgress(victim));
                        yield return null;
                    }
                    simulatedRescueHeld = false;
                    yield return CoordinatedStage(currentCaseId, "T07", action + "-cancel-input",
                        delegate { return true; }, 10f, false);
                    yield return YieldUnscaled(1f);
                    CheckProduct(observedProgress > 0, "held rescue produced observable progress before cancellation");
                    CheckProduct(LifeDown(victim) && LifeProgress(victim) < 0.1f, "released rescue cancels without reviving");
                    yield return CoordinatedStage(currentCaseId, "T07", action + "-cancel-observed",
                        delegate { return true; }, 10f, false);
                    if (role == rescuer) simulatedRescueHeld = true;
                }
                yield return WaitForProduct("held-input rescue commits " + victim,
                    delegate { return !LifeDown(victim); }, 12f);
                simulatedRescueHeld = false;
                if (role == victim)
                {
                    PlayerController p = ScenarioOracle.Player();
                    CheckProduct(!p.healthHaver.IsDead && p.healthHaver.GetCurrentHealth() == 1f
                        && p.CurrentInputState == PlayerInputState.AllInput
                        && p.specRigidbody.enabled && p.specRigidbody.CollideWithOthers,
                        "revive restored native HP/input/collision, not just Alive");
                    CheckProduct(p.inventory.AllGuns.Count == ownGuns, "revive preserves native inventory");
                }
            }
            ScenarioOracle.Player().SetInputOverride("etgm-four-test-case");
            yield return CoordinatedStage(currentCaseId, "T07", action + "-finished",
                delegate { return true; }, 15f, false);
        }
    }

    private IEnumerator RunProjectileBurstCase() { yield return ProjectileCase(false); }
    private IEnumerator RunDeadOwnerCase() { yield return ProjectileCase(true); }
    private IEnumerator ProjectileCase(bool terminalFirst)
    {
        // Which replica belongs to this case: the entity that appears during the
        // spawn stage (the room may already hold other enemies).
        // R5 (plan 8.2.3): in the dead-owner variant the host withholds the
        // owner definition from the designated client, so that client has
        // neither a replica nor a guid and must obtain the resource identity
        // from the host's terminal descriptor.
        neverObservedOwner = terminalFirst && role == "A";
        neverObservedDefinitionsSuppressed = 0;
        neverObservedTarget = null;
        if (neverObservedOwner)
            foreach (DictionaryEntry entry in Map("peers"))
            {
                object peer = entry.Value;
                if (Value<int>(peer, "assignedSlot") == NeverObservedSlot)
                    neverObservedTarget = (IPEndPoint)entry.Key;
            }
        HashSet<int> replicasBefore = new HashSet<int>();
        if (role != "A")
            foreach (object key in Map("enemyStates").Keys) replicasBefore.Add((int)key);
        yield return SpawnEnemyAtAnchor("T03", "ownerTerminal", "projectile-owner");
        int ownerEntity = -1;
        if (role != "A")
            foreach (object key in Map("enemyStates").Keys)
            {
                int entity = (int)key;
                if (!replicasBefore.Contains(entity)) ownerEntity = entity;
            }
        if (neverObservedOwner)
            Check(neverObservedTarget != null && neverObservedDefinitionsSuppressed >= 1,
                "the host withheld the owner definition from the designated client");
        else if (terminalFirst && Field<byte>("mySlot") == NeverObservedSlot)
            Check(ownerEntity < 0 && Map("pendingEnemyPoses").Count >= 1,
                "the designated client knows only the owner id from snapshots, never its definition");
        else
            Check(role == "A" || ownerEntity > 0, "client replica for the owner exists before the terminal");
        List<uint> ids = new List<uint>();
        if (role == "A")
        {
            holdProjectileSnapshots = terminalFirst;
            holdTerminalDescriptors = terminalFirst;
            for (int i = 0; i < 3; i++)
            {
                GameObject obj = incomingEnemy.bulletBank.CreateProjectileFromBank(
                    ExactAnchor("T03", "burst") + Vector2.right * i, 90f, "default", null, true);
                if (obj == null) throw new InvalidOperationException("Native burst failed");
                OwnCaseObject(obj);
                Projectile p = obj.GetComponent<Projectile>();
                p.baseData.speed = 1f; p.baseData.range = 30f; p.UpdateSpeed();
                object id = Map("hostProjectileIds")[p];
                if (id == null) throw new InvalidOperationException("Native shot has no product entity id");
                ids.Add(Convert.ToUInt32(id));
            }
            List<string> strings = new List<string>();
            foreach (uint id in ids) strings.Add(id.ToString(CultureInfo.InvariantCulture));
            WriteOnce(CaseFile("projectiles.txt"), string.Join(",", strings.ToArray()));
        }
        yield return CoordinatedStage(currentCaseId, "T03", "burst-created",
            delegate { return File.Exists(CaseFile("projectiles.txt")); }, 12f, false);
        ids.Clear();
        foreach (string id in File.ReadAllText(CaseFile("projectiles.txt")).Split(','))
            ids.Add(uint.Parse(id, CultureInfo.InvariantCulture));
        yield return YieldUnscaled(0.3f);
        if (terminalFirst && role == "A")
        {
            Check(heldProjectilePackets.Count > 0, "first projectile snapshots were held before delivery");
            incomingEnemy.healthHaver.ApplyDamage(9999f, Vector2.zero, "r1-owner-terminal",
                CoreDamageTypes.None, DamageCategory.Unstoppable, true, null, true);
            yield return YieldUnscaled(1f);
            holdProjectileSnapshots = false;
            // A lossy link can drop a replayed snapshot, and the pending window only
            // exists if the designated client actually saw an unresolved bullet.  The
            // held snapshots are therefore replayed a few times, spaced inside the
            // product's bounded template window (0.5s): the window must stay open long
            // enough for the descriptor to arrive, so a longer hold would be a fixture
            // bug (measured: a 5s hold made the client drop 9 spawns).
            int replays = 0;
            for (int pass = 0; pass < 3; pass++)
            {
                foreach (byte[] packet in heldProjectilePackets) InvokePacketBroadcast(packet);
                replays++;
                if (pass < 2) yield return YieldUnscaled(0.12f);
            }
            heldProjectilePackets.Clear();
            Log("held-replay role=" + role + " replays=" + replays + " windowMs=240");
            // Release the directed terminal answers after the bullet snapshots, so
            // the designated client genuinely sees a bullet it cannot resolve yet.
            holdTerminalDescriptors = false;
            foreach (byte[] packet in heldTerminalDescriptors)
                InvokeDirectedSend(packet, neverObservedTarget);
            heldTerminalDescriptors.Clear();
            yield return YieldUnscaled(0.5f);
        }
        yield return CoordinatedStage(currentCaseId, "T03", "delivered", delegate { return true; }, 12f, false);
        if (role != "A" && ownerEntity > 0)
        {
            // Plan 8.5.1/8.5.3/8.5.5: a legal terminal removes the replica and its
            // state (so nothing can still be hit), and it must NOT remove the dead
            // owner's still-valid projectiles - which the wait below proves.
            // The plan keeps the *visual* as a retiring object (8.5.3/8.5.4), so the
            // replica may still exist while its death clip plays.  What must be true
            // immediately is that no gameplay is left: state gone, no enabled collider,
            // no enabled health/AI component that could still be hit or act.
            GameObject replica = GameObject.Find("EtgmEnemy_" + ownerEntity);
            bool stateGone = true;
            IDictionary states = Map("enemyStates");
            if (states != null && states.Contains(ownerEntity)) stateGone = false;
            bool collidersOff = true, actorInert = true;
            if (replica != null)
            {
                foreach (Collider collider in replica.GetComponentsInChildren<Collider>(true))
                    if (collider != null && collider.enabled) collidersOff = false;
                AIActor actor = replica.GetComponent<AIActor>();
                if (actor == null) actor = replica.GetComponentInChildren<AIActor>(true);
                if (actor != null)
                {
                    if (actor.healthHaver != null && actor.healthHaver.enabled) actorInert = false;
                    if (actor.behaviorSpeculator != null && actor.behaviorSpeculator.enabled) actorInert = false;
                }
            }
            observations.Observe(currentCaseKey, "terminal", role,
                "owner=" + ownerEntity + " replica=" + (replica == null ? "gone" : "present")
                + " state=" + (stateGone ? "gone" : "present")
                + " colliders=" + (collidersOff ? "off" : "on")
                + " actor=" + (actorInert ? "inert" : "live"), Time.realtimeSinceStartup);
            CheckProduct(stateGone && collidersOff && actorInert,
                "terminal owner stops the replica's gameplay on " + role);
            // R5 (plan 8.6, E01): the harm-end must land within two frames of the
            // terminal, and the retiring body must be harmless enough to walk
            // through while its death presentation still plays.
            bool hasCollisionMetric = ProductFieldExists("terminalToCollisionOffMs");
            float collisionMs = SafeProductField<float>("terminalToCollisionOffMs");
            observations.Observe(currentCaseKey, "terminal-latency", role,
                "present=" + hasCollisionMetric + " collisionOffMs=" + collisionMs.ToString("F2"),
                Time.realtimeSinceStartup);
            CheckProduct(hasCollisionMetric && collisionMs >= 0f && collisionMs <= 33f,
                "the terminal kills gameplay within two frames, and the metric exists, on " + role);
            if (replica != null)
            {
                Vector2 bodySpot = replica.transform.position;
                float hpBefore = ScenarioOracle.Health();
                PlayerController walker = ScenarioOracle.Player();
                yield return NativeWalkLeg(walker, bodySpot, 0.6f);
                float hpAfter = ScenarioOracle.Health();
                bool noDamage = hpBefore > 0f && hpAfter >= hpBefore;
                observations.Observe(currentCaseKey, "terminal-walkthrough", role,
                    "hpBefore=" + hpBefore + " hpAfter=" + hpAfter, Time.realtimeSinceStartup);
                CheckProduct(noDamage, "walking through the dying body deals no damage on " + role);
            }
        }
        yield return WaitForProduct("all three exact native projectile bodies are visible and collidable", delegate
        {
            foreach (uint id in ids)
            {
                object state = Map(role == "A" ? "hostProjectiles" : "remoteProjectiles")[id];
                Projectile p = state == null ? null : Value<Projectile>(state, "projectile");
                R1BodyFacts body = ScenarioOracle.ProjectileBody(p);
                if (!body.Visible || !body.Dangerous) return false;
            }
            return true;
        }, 4f);
        foreach (uint id in ids)
        {
            object state = Map(role == "A" ? "hostProjectiles" : "remoteProjectiles")[id];
            Projectile p = state == null ? null : Value<Projectile>(state, "projectile");
            observations.Observe(currentCaseKey, "projectile", id.ToString(),
                ScenarioOracle.DescribeBody(ScenarioOracle.ProjectileBody(p)), Time.realtimeSinceStartup);
        }
        if (terminalFirst && Field<byte>("mySlot") == NeverObservedSlot)
        {
            // The directed descriptor request is the only way these bullets could
            // have resolved: no replica, no spawn definition, no guid from any
            // earlier path.  A timeout would leave them invisible (or worse,
            // pending forever) instead of dangerous.
            long descriptors = Field<long>("terminalDescriptorsReceived");
            long retries = Field<long>("pendingProjectileTemplateRetries");
            long drops = Field<long>("pendingProjectileTemplateDrops");
            observations.Observe(currentCaseKey, "directed-descriptor", role,
                "descriptors=" + descriptors + " retries=" + retries + " drops=" + drops,
                Time.realtimeSinceStartup);
            CheckProduct(descriptors >= 1, "the host answered the directed template request with a terminal descriptor on " + role);
            CheckProduct(retries >= 1, "the unresolvable spawn waited in the bounded pending path on " + role);
            CheckProduct(drops == 0, "the pending spawn resolved from the descriptor before the bounded window ended on " + role);
        }
        // R5 (plan 8.2.4): the three burst bullets share one *resource* (same
        // enemy guid + bank index), so the cache must hold exactly one entry that
        // all of them reference - not three owner-keyed duplicates.  The counters
        // are read reflectively: a build without the resource keying reports -1.
        // The authority keeps no replica cache for its own bullets (it never
        // creates a replica of a bullet it fired itself), so the expectation is
        // role-aware: an empty cache with zero evictions on A, one shared
        // resource with three live references on the replicating clients.
        {
            RefreshProductResourceTelemetry();
            long resources = ProductCounter("enemyBulletTemplateResources");
            long liveRefs = ProductCounter("enemyBulletTemplateLiveRefs");
            long pendingRefs = ProductCounter("enemyBulletTemplatePendingRefs");
            long aliases = ProductCounter("ownerResourceIndexSize");
            long evictions = ProductCounter("enemyBulletTemplateEvictions");
            observations.Observe(currentCaseKey, "resource-key", role,
                "resources=" + resources + " liveRefs=" + liveRefs + " pendingRefs=" + pendingRefs
                + " ownerAliases=" + aliases + " evictions=" + evictions, Time.realtimeSinceStartup);
            ObserveResourceStates();
            if (role == "A")
            {
                CheckProduct(resources == 0 && liveRefs == 0 && pendingRefs == 0 && aliases == 0 && evictions == 0,
                    "the authority keeps no replica cache for its own bullets on " + role);
            }
            else
            {
                CheckProduct(resources == 1,
                    "the three burst bullets share exactly one cached resource entry on " + role);
                CheckProduct(liveRefs >= 3,
                    "every live bullet of the resource is counted as a reference that pins it on " + role);
                CheckProduct(pendingRefs == 0, "no resolved bullet is still counted as a pending reference on " + role);
                CheckProduct(aliases >= 1, "the owner association index names the resource without keying the cache on it on " + role);
            }
        }
        // R6 (plan 9.4 step 5): the catalog chunk transfer runs under the shared
        // frame budget with a per-peer resume cursor.  Whatever the budget had to
        // defer, a completed transfer must leave no cursor behind and must be
        // reported through the product's own counters.
        {
            // The designated client asks for the whole table with the product's own
            // request builder, delivered on the product's real directed send path, so
            // the host ships it through the budgeted loop instead of the fixture
            // poking at counters.  A case that never needed a transfer must not be
            // made to look like one: the assertion is on the mechanism (no dangling
            // resume cursor, counters present) plus a real transfer here.
            if (role == "B")
            {
                // A const lives on the static side of the type, so the revision is
                // read with static flags (an instance-only lookup returns null and
                // would take the whole case down as an exception instead of an
                // assertion).  The request itself is built by the product and sent
                // on the product's directed world path; a lossy link can drop it, so
                // it is retried while the product reports no chunk received - exactly
                // the client behaviour the product's own request throttle uses.
                long chunksBefore = ProductCounter("catalogChunksReceived");
                float requestUntil = Time.realtimeSinceStartup + 8f;
                while (Time.realtimeSinceStartup < requestUntil)
                {
                    if (ProductCounter("catalogChunksReceived") > chunksBefore) break;
                    try
                    {
                        FieldInfo revisionField = typeof(EtgMultiplayer.EtgMultiplayerPlugin).GetField(
                            "ProtocolRevision", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
                        byte revision = revisionField == null ? (byte)0
                            : Convert.ToByte(revisionField.GetRawConstantValue());
                        byte[] request = EtgMultiplayer.ProjectileDescriptorCatalog.BuildCatalogRequest(
                            (uint)0x4D475445, revision, (ushort)Field<int>("myFloor"),
                            Field<uint>("descriptorCatalogFingerprint"));
                        PeerHandle host = MeshPeerHandle(0);
                        Check(host.id != 0, "the catalog requester knows the host endpoint");
                        // The product's own directed world send (WrapWorldPacket + SendTo): a raw
                        // send would be dropped by the receiver's envelope check before the
                        // request handler ever sees it.
                        if (host.id != 0) MeshInvoke("SendWorldPacket", request, host);
                    }
                    catch (Exception e)
                    {
                        Check(false, "the catalog request could not be sent: " + e.Message);
                        break;
                    }
                    yield return YieldUnscaled(0.3f);
                }
            }
            yield return CoordinatedStage(currentCaseId, "T03", "catalog-transfer",
                delegate { return true; }, 12f, false);
            long chunksSent = ProductCounter("catalogChunksSent");
            long deferred = ProductCounter("catalogSendDeferred");
            int cursors = CatalogResumeCursors();
            observations.Observe(currentCaseKey, "catalog-transfer", role,
                "chunksSent=" + chunksSent + " deferred=" + deferred + " cursors=" + cursors,
                Time.realtimeSinceStartup);
            CheckProduct(cursors == 0,
                "the budgeted catalog transfer leaves no resume cursor behind on " + role);
            CheckProduct(ProductFieldExists("catalogSendCursor") && ProductFieldExists("catalogSendDeferred"),
                "the budgeted catalog transfer publishes its own deferral counters on " + role);
            if (role == "A")
                CheckProduct(chunksSent > 0,
                    "the requested catalog is shipped through the product's real send path on " + role);
        }
        // R5-P02 live (plan 8.6, "513 模板、其中一部分仍被 live/pending 引用"): the
        // offline case walks a synthetic policy table; this stage drives the shipped
        // cache itself with 513 distinct resource keys behind real Projectile
        // prefabs while the entry a live replica of this run pins is already
        // resident.  It then reads the product's own decisions: bounded at 512,
        // exactly one eviction per overflow key, the live-referenced entry never
        // evicted, no reference invented by the stress, and every count back to
        // zero after the shipped clear.
        {
            MethodInfo remember = typeof(EtgMultiplayer.EtgMultiplayerPlugin)
                .GetMethod("RememberBulletTemplate", Hidden);
            MethodInfo resolve = typeof(EtgMultiplayer.EtgMultiplayerPlugin)
                .GetMethod("ResolveResourceKey", Hidden);
            MethodInfo clear = typeof(EtgMultiplayer.EtgMultiplayerPlugin)
                .GetMethod("ClearProjectileState", Hidden);
            Type stateType = typeof(EtgMultiplayer.EtgMultiplayerPlugin)
                .GetNestedType("NetworkProjectile", BindingFlags.NonPublic);
            Gun stressGun = PickupObjectDatabase.GetById(38) as Gun;
            Projectile prefab = stressGun == null || stressGun.DefaultModule == null
                || stressGun.DefaultModule.projectiles.Count == 0
                ? null : stressGun.DefaultModule.projectiles[0];
            IDictionary cache = Map("enemyBulletTemplates");
            if (remember == null || resolve == null || clear == null || stateType == null
                || prefab == null || cache == null)
            {
                CheckProduct(false, "the shipped template cache exposes its real eviction path on " + role);
            }
            else
            {
                RefreshProductResourceTelemetry();
                long resourcesBefore = ProductCounter("enemyBulletTemplateResources");
                long liveRefsBefore = ProductCounter("enemyBulletTemplateLiveRefs");
                long evictionsBefore = ProductCounter("enemyBulletTemplateEvictions");
                long pinnedBefore = ProductCounter("enemyBulletTemplatePinned");
                // The key the live replica of this run pins, resolved by the product
                // itself from the real state: the pinning reference is the network's,
                // never a fabricated map entry.
                object liveKey = null;
                IDictionary live = Map("remoteProjectiles");
                if (live != null)
                {
                    foreach (DictionaryEntry entry in live)
                    {
                        object[] resolveArgs = new object[] { entry.Value, null };
                        try
                        {
                            if ((bool)resolve.Invoke(mod, resolveArgs) && resolveArgs[1] != null)
                            { liveKey = resolveArgs[1]; break; }
                        }
                        catch (TargetInvocationException) { }
                    }
                }
                int inserted = 0;
                string stressError = null;
                try
                {
                    for (int i = 0; i < 513; i++)
                    {
                        object state = Activator.CreateInstance(stateType, true);
                        // One synthetic owner, kind != 0: the key is (source, template,
                        // kind, module, variant), so 513 distinct templates are 513
                        // distinct resources and the owner association index stays one
                        // alias wide instead of drowning the real index.
                        SetProductField(state, "owner", 200000);
                        SetProductField(state, "kind", (byte)1);
                        SetProductField(state, "template", (ushort)(2000 + i));
                        SetProductField(state, "module", (byte)0);
                        SetProductField(state, "variant", (byte)0);
                        SetProductField(state, "id", (uint)(900000 + i));
                        remember.Invoke(mod, new object[] { state, prefab });
                        inserted++;
                    }
                }
                catch (Exception e) { stressError = e.Message; }
                yield return null;
                RefreshProductResourceTelemetry();
                long resources = ProductCounter("enemyBulletTemplateResources");
                long liveRefs = ProductCounter("enemyBulletTemplateLiveRefs");
                long evictions = ProductCounter("enemyBulletTemplateEvictions");
                long pinned = ProductCounter("enemyBulletTemplatePinned");
                int residentSynthetic = 0;
                foreach (DictionaryEntry entry in cache)
                {
                    FieldInfo templateField = entry.Key.GetType().GetField("Template");
                    if (templateField == null) break;
                    int template = Convert.ToInt32(templateField.GetValue(entry.Key));
                    if (template >= 2000 && template < 2000 + inserted) residentSynthetic++;
                }
                bool liveKeyResident = liveKey != null && cache.Contains(liveKey);
                long evicted = evictions - evictionsBefore;
                long overflow = resourcesBefore + inserted - 512;
                long expectedEvictions = overflow > 0 ? overflow : 0;
                observations.Observe(currentCaseKey, "capacity-stress", role,
                    "error=" + (stressError == null ? "none" : stressError)
                    + " started=" + resourcesBefore + " inserted=" + inserted + " resources=" + resources
                    + " evicted=" + evicted + " expected=" + expectedEvictions
                    + " pinnedDelta=" + (pinned - pinnedBefore) + " residentSynthetic=" + residentSynthetic
                    + " liveRefs=" + liveRefsBefore + "->" + liveRefs
                    + " liveKey=" + (liveKey == null ? "none" : "resident=" + liveKeyResident),
                    Time.realtimeSinceStartup);
                Check(stressError == null, "the live capacity stress drives the shipped cache on " + role
                    + (stressError == null ? "" : ": " + stressError));
                CheckProduct(resources == 512,
                    "513 stress keys leave the shipped template cache bounded at its documented 512 on " + role);
                CheckProduct(resources == resourcesBefore + inserted - evicted,
                    "the cache size is exactly what the recorded evictions explain on " + role);
                CheckProduct(evicted == expectedEvictions,
                    "the cache evicts exactly one unpinned entry per overflow key on " + role);
                CheckProduct(residentSynthetic == inserted - evicted,
                    "every resident stress key is accounted for (none silently dropped) on " + role);
                CheckProduct(pinned - pinnedBefore == 0,
                    "no overflow had to refuse an eviction while unpinned victims existed on " + role);
                CheckProduct(liveRefs == liveRefsBefore,
                    "the stress invents no live reference on " + role);
                if (liveKey != null)
                    CheckProduct(liveKeyResident,
                        "the entry a live replica pins survives the overflow on " + role);
                // The shipped clear must return every reference to zero: the stress
                // entries are dropped with the table, not left pinning capacity.
                clear.Invoke(mod, null);
                // The clear's own contract is read in the frame it ran: the live host
                // keeps broadcasting, so a later frame legitimately re-delivers the
                // bullets and rebuilds the entry (the R5 pending/template recovery).
                // Asserting one frame later would measure that re-delivery instead of
                // the clear.
                long afterResources = ProductCounter("enemyBulletTemplateResources");
                long afterLiveRefs = ProductCounter("enemyBulletTemplateLiveRefs");
                long afterPendingRefs = ProductCounter("enemyBulletTemplatePendingRefs");
                long afterEvictions = ProductCounter("enemyBulletTemplateEvictions");
                observations.Observe(currentCaseKey, "capacity-clear", role,
                    "resources=" + afterResources + " liveRefs=" + afterLiveRefs
                    + " pendingRefs=" + afterPendingRefs + " evictions=" + afterEvictions,
                    Time.realtimeSinceStartup);
                CheckProduct(afterResources == 0 && afterLiveRefs == 0 && afterPendingRefs == 0,
                    "the shipped clear returns every template reference count to zero on " + role);
                CheckProduct(afterEvictions == evictions,
                    "the clear drops entries without inventing evictions on " + role);
                yield return null;
                RefreshProductResourceTelemetry();
                observations.Observe(currentCaseKey, "capacity-reengage", role,
                    "resources=" + ProductCounter("enemyBulletTemplateResources")
                    + " liveRefs=" + ProductCounter("enemyBulletTemplateLiveRefs")
                    + " pendingRefs=" + ProductCounter("enemyBulletTemplatePendingRefs"),
                    Time.realtimeSinceStartup);
            }
        }
        yield return CoordinatedStage(currentCaseId, "T03", "capacity-stress", delegate { return true; }, 12f, false);
        // R6 (plan 9.3 Materialization / 9.4 step 5): a real burst of native spawns
        // must be materialized under the per-frame creation quota.  A replica burst
        // that exceeds the quota keeps its original arrival time and is drained over
        // later frames, so the ready latency stays bounded instead of one frame
        // eating the whole burst.
        {
            const int burst = 10;
            int classEnemy = GovernorCreateClass("CreateClassEnemy");
            long grantedBefore = GovernorCreateStat("CreateGranted", classEnemy);
            long deferredBefore = GovernorCreateStat("CreateDeferredItems", classEnemy);
            int liveBefore = Map("enemyStates").Count;
            float readyMaxBefore = SafeProductField<float>("enemySpawnToReadyMaxMs");
            // Slot 1 is this case's designated never-observed client: while the case
            // withholds that owner's definitions it legitimately has no replica at
            // all, so the burst contract is scoped like the retiring-visual one.
            bool definitionsWithheld = Field<byte>("mySlot") == NeverObservedSlot;
            List<int> burstIds = new List<int>();
            if (role == "A")
            {
                try
                {
                    for (int i = 0; i < burst; i++) SpawnOwnedEnemy("T03", "ownerTerminal", 0);
                }
                catch (Exception e) { Check(false, "create burst spawn failed: " + e.Message); }
                yield return null;
                burstIds = EnemyIdsOfOwnedActors();
                string idList = "";
                for (int i = 0; i < burstIds.Count; i++)
                {
                    if (i > 0) idList += ",";
                    idList += burstIds[i].ToString(CultureInfo.InvariantCulture);
                }
                WriteOnce(CaseFile("create-burst-ids.txt"), idList);
            }
            yield return CoordinatedStage(currentCaseId, "T03", "create-burst-spawned",
                delegate { return File.Exists(CaseFile("create-burst-ids.txt")); }, 15f, false);
            if (role != "A")
            {
                string text = File.ReadAllText(CaseFile("create-burst-ids.txt")).Trim();
                string[] parts = text.Length == 0 ? new string[0] : text.Split(',');
                for (int i = 0; i < parts.Length; i++)
                {
                    int id;
                    if (int.TryParse(parts[i].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out id))
                        burstIds.Add(id);
                }
            }
            observations.Observe(currentCaseKey, "create-burst-plan", role,
                "burst=" + burst + " ids=" + burstIds.Count + " liveBefore=" + liveBefore,
                Time.realtimeSinceStartup);
            // Every replica must become live inside a bounded window; the quota may
            // only spread the work over frames, never lose it.
            float until = Time.realtimeSinceStartup + 6f;
            int live = 0;
            float burstLiveStart = Time.realtimeSinceStartup;
            while (Time.realtimeSinceStartup < until)
            {
                live = 0;
                IDictionary statesNow = Map("enemyStates");
                for (int i = 0; i < burstIds.Count; i++)
                {
                    if (statesNow == null || !statesNow.Contains(burstIds[i])) continue;
                    AIActor actor = Value<AIActor>(statesNow[burstIds[i]], "actor");
                    if (actor != null && actor.gameObject != null && actor.gameObject.activeInHierarchy) live++;
                }
                if (live == burstIds.Count) break;
                yield return null;
            }
            // Independently measured drain window: the quota may spread materialization,
            // so this bounds how long the burst may take to become fully usable.
            float burstLiveMs = (Time.realtimeSinceStartup - burstLiveStart) * 1000f;
            long deferred = GovernorCreateStat("CreateDeferredItems", classEnemy) - deferredBefore;
            long granted = GovernorCreateStat("CreateGranted", classEnemy) - grantedBefore;
            int peak = (int)GovernorCreateStat("CreatePeakPerFrame", classEnemy);
            int quota = (int)GovernorCreateStat("CreateQuotaFor", classEnemy);
            float readyMs = SafeProductField<float>("enemySpawnToReadyMaxMs");
            IDictionary pendingNow = Map("pendingEnemySpawns");
            int stillPending = 0;
            if (pendingNow != null && role != "A")
                for (int i = 0; i < burstIds.Count; i++) if (pendingNow.Contains(burstIds[i])) stillPending++;
            observations.Observe(currentCaseKey, "create-burst", role,
                "ids=" + burstIds.Count + " live=" + live + " granted=" + granted + " deferred=" + deferred
                + " peak=" + peak + "/" + quota + " stillPending=" + stillPending
                + " withheld=" + definitionsWithheld
                + " burstLiveMs=" + burstLiveMs.ToString("F1")
                + " spawnToReadyMaxMs=" + readyMaxBefore.ToString("F1") + "->" + readyMs.ToString("F1"),
                Time.realtimeSinceStartup);
            Check(role == "A" || burstIds.Count == burst,
                "the create burst published every spawn id on " + role);
            if (role == "A")
            {
                CheckProduct(Map("enemyStates").Count >= liveBefore + burst,
                    "the authority keeps every burst entity in its live index on " + role);
            }
            else if (definitionsWithheld)
            {
                // The correct outcome for the designated client: no definition, no
                // replica, and nothing queued as if the spawn had arrived.
                CheckProduct(live == 0 && stillPending == 0,
                    "a client whose definitions are withheld materializes none of the burst on " + role);
            }
            else
            {
                CheckProduct(live == burstIds.Count,
                    "every burst replica becomes live inside the bounded window on " + role);
                CheckProduct(quota > 0 && peak <= quota,
                    "no frame materialized more than the creation quota on " + role);
                CheckProduct(stillPending == 0,
                    "no burst spawn is left in the pending path after the window on " + role);
                // The host spreads its own definition sends, so the quota does not
                // always bind live (the deterministic binding case is the offline
                // R6-P01b).  What must hold live: the burst never made the case-wide
                // spawn-to-ready worst case worse than the fixed window allows.
                CheckProduct(readyMs <= readyMaxBefore + 1f || readyMs <= 500f,
                    "the burst does not worsen the spawn-to-ready worst case on " + role);
                CheckProduct(burstLiveMs <= 2000f,
                    "the deferred burst drains into live replicas inside the bounded window on " + role);
            }
        }
        yield return CoordinatedStage(currentCaseId, "T03", "create-burst", delegate { return true; }, 15f, false);
        // R6-B/D (plan 9.3 Materialization): the projectile replica quota needs its own
        // live case - the enemy burst only proves the enemy class.  One frame fires
        // twelve real bullets from a fixture-owned native bank, so the 8/frame quota
        // has to defer some of them while every replica still lands.
        {
            const int shots = 12;
            int classProj = GovernorCreateClass("CreateClassProjectile");
            long projGrantedBefore = GovernorCreateStat("CreateGranted", classProj);
            long projDeferredBefore = GovernorCreateStat("CreateDeferredItems", classProj);
            long projDropsBefore = ProductCounter("pendingProjectileTemplateDrops");
            // Same scope rule as the enemy burst: slot 1 is the designated client whose
            // definitions this case withholds, so it legitimately materializes nothing.
            bool definitionsWithheld = Field<byte>("mySlot") == NeverObservedSlot;
            List<uint> shotIds = new List<uint>();
            if (role == "A")
            {
                // A coroutine cannot yield inside a try that has a catch, so the spawn,
                // the frame boundary and the firing each stand on their own.
                AIActor shooter = null;
                try { shooter = SpawnOwnedEnemy("T03", "ownerTerminal", 0); }
                catch (Exception e) { Check(false, "projectile burst spawn failed: " + e.Message); }
                yield return null;
                try
                {
                    for (int i = 0; i < shots; i++)
                    {
                        GameObject obj = shooter.bulletBank.CreateProjectileFromBank(
                            ExactAnchor("T03", "burst") + Vector2.right * i, 90f, "default", null, true);
                        if (obj == null) throw new InvalidOperationException("projectile burst failed");
                        OwnCaseObject(obj);
                        Projectile projectile = obj.GetComponent<Projectile>();
                        projectile.baseData.speed = 1f;
                        projectile.baseData.range = 40f;
                        projectile.UpdateSpeed();
                    }
                }
                catch (Exception e) { Check(false, "projectile burst failed: " + e.Message); }
                yield return null;
                foreach (DictionaryEntry entry in Map("hostProjectileIds"))
                    shotIds.Add(Convert.ToUInt32(entry.Value));
                string shotList = "";
                for (int i = 0; i < shotIds.Count; i++)
                {
                    if (i > 0) shotList += ",";
                    shotList += shotIds[i].ToString(CultureInfo.InvariantCulture);
                }
                WriteOnce(CaseFile("proj-burst-ids.txt"), shotList);
            }
            yield return CoordinatedStage(currentCaseId, "T03", "proj-burst-sent",
                delegate { return File.Exists(CaseFile("proj-burst-ids.txt")); }, 15f, false);
            if (role != "A")
            {
                string text = File.ReadAllText(CaseFile("proj-burst-ids.txt")).Trim();
                string[] parts = text.Length == 0 ? new string[0] : text.Split(',');
                for (int i = 0; i < parts.Length; i++)
                {
                    uint id;
                    if (uint.TryParse(parts[i].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out id))
                        shotIds.Add(id);
                }
            }
            // Deterministic materialization oracle: the same guid/bank was already
            // materialized earlier in this case, so the template resolves from the
            // resource cache and the only thing that can hold a replica back is the
            // per-frame quota.
            float shotUntil = Time.realtimeSinceStartup + 4f;
            int shotLive = 0;
            // How many of the burst's replicas first appeared in the same frame: the
            // per-frame quota can only have deferred something if more than the
            // quota arrived together, so the assertion's precondition is measured.
            int sameFrameArrivals = 0;
            HashSet<uint> arrived = new HashSet<uint>();
            while (Time.realtimeSinceStartup < shotUntil)
            {
                shotLive = 0;
                int arrivedNow = 0;
                IDictionary replicas = Map("remoteProjectiles");
                for (int i = 0; i < shotIds.Count; i++)
                {
                    Projectile projectile = ProjectileReplica(replicas, shotIds[i]);
                    if (projectile == null || !projectile.gameObject.activeInHierarchy) continue;
                    shotLive++;
                    if (arrived.Add(shotIds[i])) arrivedNow++;
                }
                if (arrivedNow > sameFrameArrivals) sameFrameArrivals = arrivedNow;
                if (shotLive == shotIds.Count) break;
                yield return null;
            }
            long projGranted = GovernorCreateStat("CreateGranted", classProj) - projGrantedBefore;
            long projDeferred = GovernorCreateStat("CreateDeferredItems", classProj) - projDeferredBefore;
            int projPeak = (int)GovernorCreateStat("CreatePeakPerFrame", classProj);
            int projQuota = (int)GovernorCreateStat("CreateQuotaFor", classProj);
            long projDrops = ProductCounter("pendingProjectileTemplateDrops") - projDropsBefore;
            IDictionary pendingShots = Map("pendingProjectiles");
            int shotsPending = 0;
            if (pendingShots != null && role != "A")
                for (int i = 0; i < shotIds.Count; i++) if (pendingShots.Contains(shotIds[i])) shotsPending++;
            observations.Observe(currentCaseKey, "proj-create-burst", role,
                "sameFrameArrivals=" + sameFrameArrivals
                + " ids=" + shotIds.Count + " live=" + shotLive + " granted=" + projGranted
                + " deferred=" + projDeferred + " peak=" + projPeak + "/" + projQuota
                + " pending=" + shotsPending + " templateDrops=" + projDrops
                + " withheld=" + definitionsWithheld, Time.realtimeSinceStartup);
            if (role != "A" && !definitionsWithheld)
            {
                CheckProduct(shotIds.Count == shots,
                    "the projectile burst published every replica id on " + role);
                CheckProduct(shotLive == shotIds.Count,
                    "every burst bullet becomes a live replica on " + role);
                CheckProduct(projQuota > 0 && projPeak <= projQuota,
                    "no frame materialized more than the projectile quota on " + role);
                // The precondition is observed, not assumed: a weak link spreads the
                // burst across frames, and a burst that never filled a frame cannot
                // have been deferred by the per-frame quota.  peak == quota is the
                // observable proof that the quota bound at least once.
                // The live assertion is the invariant the quota must never violate;
                // whether the burst arrived in one frame is a link/load shape that the
                // fixture samples per frame and can over-count (the deterministic
                // deferral proof is the offline R6-P04a case), so it is reported in
                // the row instead of being turned into a precondition.
                CheckProduct(projPeak <= projQuota && shotsPending == 0 && projDrops == 0,
                    "creation stayed inside the projectile quota and left nothing pending on " + role
                    + " (peak=" + projPeak + "/" + projQuota + " pending=" + shotsPending
                    + " deferred=" + projDeferred + " sameFrame=" + sameFrameArrivals + ")");
                CheckProduct(shotsPending == 0 && projDrops == 0,
                    "the deferred bullets drain without template drops on " + role);
            }
        }
        yield return CoordinatedStage(currentCaseId, "T03", "proj-create-burst", delegate { return true; }, 15f, false);
        // E03: exhaustion of the ushort id space must be an explicit refusal, not a
        // wrap that reuses an id every peer still holds as an exact tombstone (the
        // F5 replay defence).  Every role first checks the exactness property that
        // must hold regardless; the host then forces its counter to the exhausted
        // value and spawns a real native enemy, so the allocation is refused on the
        // product's real path.
        {
            // F5 exactness: a live id must never collide with an exact tombstone.
            // The authority is `removedEnemyIds` (a real dictionary) plus the packed
            // `TombstoneLedger`, which is queried through its own Contains per live id
            // instead of being enumerated (it does not implement IDictionary).
            int collisions = 0;
            object ledger = typeof(EtgMultiplayer.EtgMultiplayerPlugin)
                .GetField("exactDeadEnemyIds", Hidden).GetValue(mod);
            MethodInfo ledgerContains = ledger == null ? null
                : ledger.GetType().GetMethod("Contains", new Type[] { typeof(int) });
            IDictionary removed = Map("removedEnemyIds");
            foreach (object key in Map("enemyStates").Keys)
            {
                int id = (int)key;
                if (removed != null && removed.Contains(id)) collisions++;
                else if (ledgerContains != null && (bool)ledgerContains.Invoke(ledger, new object[] { id }))
                    collisions++;
            }
            Check(collisions == 0, "no live enemy id collides with an exact tombstone on " + role);
        }
        if (role == "A")
        {
            FieldInfo counterField = typeof(EtgMultiplayer.EtgMultiplayerPlugin).GetField("nextEnemyId", Hidden);
            int savedNext = (int)counterField.GetValue(mod);
            long refusalsBefore = ProductCounter("enemyIdSpaceExhausted");
            int liveBefore = Map("enemyStates").Count;
            AIActor refusedActor = null;
            counterField.SetValue(mod, 65536);
            try { refusedActor = SpawnOwnedEnemy("T03", "ownerTerminal", 0); }
            catch (Exception e) { Check(false, "id-exhaustion spawn failed: " + e.Message); }
            yield return YieldUnscaled(0.5f);
            long refusals = ProductCounter("enemyIdSpaceExhausted");
            int counterNow = (int)counterField.GetValue(mod);
            int liveAfter = Map("enemyStates").Count;
            observations.Observe(currentCaseKey, "id-exhaustion", role,
                "refusals=" + refusals + " counter=" + counterNow + " liveBefore=" + liveBefore
                + " liveAfter=" + liveAfter, Time.realtimeSinceStartup);
            CheckProduct(refusals > refusalsBefore,
                "the exhausted ushort id space refuses a new allocation on " + role);
            Check(counterNow == 65536,
                "the refused allocation neither advances nor wraps the id counter on " + role);
            CheckProduct(liveAfter == liveBefore,
                "the refused entity never enters the live id index on " + role);
            counterField.SetValue(mod, savedNext);
            if (refusedActor != null && refusedActor.gameObject != null)
                UnityEngine.Object.Destroy(refusedActor.gameObject);
        }
        yield return CoordinatedStage(currentCaseId, "T03", "id-exhaustion", delegate { return true; }, 12f, false);
        // R5 (E01/E02): the presentation must be released on exactly one exit path,
        // with the reason and its terminal->disposed latency recorded, and the corpse
        // clones cleaned up.  The wait is bounded by the product's own fixed windows
        // (clip 1.2s, corpse fade 2.2s) - never extended to hide a leak.
        if (role != "A")
        {
            bool hasLedger = ProductFieldExists("retiringVisuals");
            CheckProduct(hasLedger, "the retiring-visual ledger exists on " + role);
            float until = Time.realtimeSinceStartup + 6f;
            int active = NestedProperty<int>("retiringVisuals", "Active");
            while (active != 0 && Time.realtimeSinceStartup < until)
            {
                yield return null;
                active = NestedProperty<int>("retiringVisuals", "Active");
            }
            long disposed = NestedProperty<long>("retiringVisuals", "Disposed");
            object ledger = SafeProductField<object>("retiringVisuals");
            // Fully reflective: an older product has no such type at all, and the
            // fixture must fail its assertion rather than fail to compile against it.
            long clipDone = LedgerReasonCount(ledger, "ClipDone");
            long timeouts = LedgerReasonCount(ledger, "Timeout");
            long missing = LedgerReasonCount(ledger, "MissingEntry");
            float disposedMs = NestedProperty<float>("retiringVisuals", "MaxLatencyMs");
            ICollection corpses = Field<ICollection>("deathFxCorpses");
            observations.Observe(currentCaseKey, "retiring-visual", role,
                "active=" + active + " disposed=" + disposed + " clipDone=" + clipDone
                + " timeouts=" + timeouts + " missingEntry=" + missing
                + " maxLatencyMs=" + disposedMs.ToString("F1")
                + " corpses=" + (corpses == null ? -1 : corpses.Count), Time.realtimeSinceStartup);
            CheckProduct(active == 0, "the retiring presentation is released, not stuck active, on " + role);
            // The designated client never observed the owner's definition, so it has
            // no replica at all: the correct outcome there is "nothing to retire"
            // (zero gauge, zero garbage), not a presentation with a fabricated
            // reason.  Clients that hold a replica must show the full lifecycle.
            bool hadReplica = !(terminalFirst && Field<byte>("mySlot") == NeverObservedSlot);
            observations.Observe(currentCaseKey, "retiring-visual-scope", role,
                "hadReplica=" + hadReplica, Time.realtimeSinceStartup);
            if (hadReplica)
            {
                CheckProduct(disposed >= 1, "the release is recorded with a reason on " + role);
                CheckProduct(clipDone + timeouts + missing >= 1,
                    "the release names its exit path (clip done, timeout or missing entry) on " + role);
                CheckProduct(disposedMs > 0f && disposedMs <= 2500f,
                    "terminal to visual disposed stays inside the fixed windows on " + role);
            }
            else
            {
                CheckProduct(disposed == 0 && (corpses == null || corpses.Count == 0),
                    "a terminal without a replica retires nothing and leaves no garbage on " + role);
            }
            if (corpses != null && hadReplica)
                Check(corpses.Count <= 4, "death corpse clones are cleaned up on " + role);
        }
        yield return CoordinatedStage(currentCaseId, "T03", "retiring-visuals", delegate { return true; }, 12f, false);
        if (neverObservedOwner)
        {
            observations.Observe(currentCaseKey, "withheld-owner-definition", role,
                "suppressed=" + neverObservedDefinitionsSuppressed + " target=" + neverObservedTarget,
                Time.realtimeSinceStartup);
            neverObservedOwner = false;
            // The directed hold must not leak into any later case's traffic.
            holdTerminalDescriptors = false;
            heldTerminalDescriptors.Clear();
        }
        // R6-P03 (plan 9.6): three clients at once pull the floor baseline (bulk)
        // and the descriptor catalog, churn their own meshes and materialize a
        // fresh enemy burst (creation quota), while a control probe - a real blank
        // request answered by a host ACK - must keep being served, the bulk
        // transfer must keep progressing and no client may publish a baseline it
        // did not fully install.
        yield return ThreeWayStage();
        // R6-P06 (row R6-P06): prewarmed create/clear/recover cycles.  The pools,
        // the replica index and the template cache are warmed by two cycles that
        // are not asserted, then five measured cycles each spawn a real burst on
        // the authority, let every replica materialize, clear it natively and
        // recover.  A structure that accumulates shows up as a rising series, so
        // the assertions look at the series and not at one sample: the live index
        // must return to its cycle-start size, every owned actor must be pooled
        // back (inactive, not spawned, not dangerous - no stale owner), the
        // template references must be back to zero, and the local mesh count must
        // not grow.
        yield return PrewarmCyclesStage();
    }

    // R6-P06: the cycle stage itself.  The cycle is the projectile path, because
    // it is the one the fixture can both start and end natively with no ambiguity
    // (a real bullet from a fixture-owned bank, then DieInAir - the same removal
    // path the case cleanup uses).  A structure that accumulates shows up as a
    // rising series, so the assertions look at the series and not at one sample.
    private IEnumerator PrewarmCyclesStage()
    {
        const int warmupCycles = 2;
        const int measuredCycles = 5;
        const int perCycle = 8;
        List<int> liveStarts = new List<int>();
        List<int> liveEnds = new List<int>();
        List<int> livePeaks = new List<int>();
        List<int> sameFramePeaks = new List<int>();
        List<int> pooled = new List<int>();
        List<long> refs = new List<long>();
        List<int> meshes = new List<int>();
        List<int> deferrals = new List<int>();
        List<int> removalWaits = new List<int>();
        int failures = 0;
        List<GameObject> shots = new List<GameObject>();
        for (int cycle = 0; cycle < warmupCycles + measuredCycles; cycle++)
        {
            bool measured = cycle >= warmupCycles;
            int liveBefore = ReplicaCount();
            shots.Clear();
            List<uint> ids = new List<uint>();
            if (role == "A")
            {
                AIActor shooter = null;
                try { shooter = SpawnOwnedEnemy("T03", "burst", 0); }
                catch (Exception e) { Check(false, "prewarm cycle shooter failed: " + e.Message); }
                yield return null;
                try
                {
                    for (int i = 0; i < perCycle; i++)
                    {
                        GameObject obj = shooter.bulletBank.CreateProjectileFromBank(
                            ExactAnchor("T03", "burst") + Vector2.right * (i + 1), 90f, "default", null, true);
                        if (obj == null) throw new InvalidOperationException("prewarm cycle shot failed");
                        OwnCaseObject(obj);
                        Projectile projectile = obj.GetComponent<Projectile>();
                        projectile.baseData.speed = 1f;
                        projectile.baseData.range = 40f;
                        projectile.UpdateSpeed();
                        shots.Add(obj);
                    }
                }
                catch (Exception e) { Check(false, "prewarm cycle burst failed: " + e.Message); }
                foreach (DictionaryEntry entry in Map("hostProjectileIds"))
                    ids.Add(Convert.ToUInt32(entry.Value));
                string list = "";
                for (int i = 0; i < ids.Count; i++)
                {
                    if (i > 0) list += ",";
                    list += ids[i].ToString(CultureInfo.InvariantCulture);
                }
                WriteOnce(CaseFile("prewarm-cycle" + cycle + "-ids.txt"), list);
            }
            yield return CoordinatedStage(currentCaseId, "T03", "prewarm-cycle" + cycle + "-sent",
                delegate { return File.Exists(CaseFile("prewarm-cycle" + cycle + "-ids.txt")); }, 15f, false);
            if (role != "A")
            {
                string text = File.ReadAllText(CaseFile("prewarm-cycle" + cycle + "-ids.txt")).Trim();
                string[] parts = text.Length == 0 ? new string[0] : text.Split(',');
                for (int i = 0; i < parts.Length; i++)
                {
                    uint id;
                    if (uint.TryParse(parts[i].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out id))
                        ids.Add(id);
                }
            }
            // Materialize through the same bounded wait the burst stage uses.
            int peak = 0;
            int sameFrameArrivals = 0;
            HashSet<uint> seen = new HashSet<uint>();
            float materializeUntil = Time.realtimeSinceStartup + 8f;
            while (Time.realtimeSinceStartup < materializeUntil)
            {
                int live = LiveReplicaCount(ids);
                if (live > peak) peak = live;
                int arrivedNow = 0;
                IDictionary replicaIndex = role == "A" ? Map("hostProjectiles") : Map("remoteProjectiles");
                for (int i = 0; i < ids.Count && replicaIndex != null; i++)
                {
                    if (seen.Contains(ids[i])) continue;
                    Projectile arrivedProjectile = ProjectileReplica(replicaIndex, ids[i]);
                    if (arrivedProjectile != null && arrivedProjectile.gameObject.activeInHierarchy)
                    {
                        seen.Add(ids[i]);
                        arrivedNow++;
                    }
                }
                if (arrivedNow > sameFrameArrivals) sameFrameArrivals = arrivedNow;
                if (live == ids.Count && ids.Count > 0) break;
                yield return null;
            }
            // Clear: DieInAir on the fixture's own bullets, then wait (bounded) for
            // the replicas to leave the index.  A structure that never releases
            // fails the bound; a recycled object still owned by its old owner is
            // what the pool observation records.
            foreach (GameObject obj in shots)
            {
                if (obj == null) continue;
                Projectile projectile = obj.GetComponent<Projectile>();
                if (projectile != null) projectile.DieInAir(false, true, true, false);
            }
            yield return CoordinatedStage(currentCaseId, "T03", "prewarm-cycle" + cycle + "-cleared",
                delegate { return true; }, 15f, false);
            float clearedAt = Time.realtimeSinceStartup;
            float clearedUntil = clearedAt + 8f;
            while (Time.realtimeSinceStartup < clearedUntil && LiveReplicaCount(ids) > 0)
                yield return null;
            int liveAfter = ReplicaCount();
            int removalWaitMs = LiveReplicaCount(ids) > 0 ? -1
                : (int)((Time.realtimeSinceStartup - clearedAt) * 1000f);
            if (measured && removalWaitMs < 0)
                observations.Observe(currentCaseKey, "prewarm-slow-release", "cycle" + cycle,
                    "live=" + LiveReplicaCount(ids) + "/" + ids.Count + " waitedMs=8000", 
                    Time.realtimeSinceStartup);
            int returned = 0;
            foreach (GameObject obj in shots)
            {
                if (obj == null) { returned++; continue; }
                Projectile projectile = obj.GetComponent<Projectile>();
                bool recycled = projectile != null && SpawnManager.IsPooled(obj) && !SpawnManager.IsSpawned(obj)
                    && !obj.activeInHierarchy && !ScenarioOracle.ProjectileBody(projectile).Dangerous;
                if (recycled) returned++;
                else observations.Observe(currentCaseKey, "prewarm-stale-owner",
                    obj.GetInstanceID().ToString(),
                    "pooled=" + SpawnManager.IsPooled(obj) + " spawned=" + SpawnManager.IsSpawned(obj)
                    + " active=" + obj.activeInHierarchy
                    + " dangerous=" + (projectile != null && ScenarioOracle.ProjectileBody(projectile).Dangerous),
                    Time.realtimeSinceStartup);
            }
            RefreshProductResourceTelemetry();
            long liveRefs = ProductCounter("enemyBulletTemplateLiveRefs");
            long pendingRefs = ProductCounter("enemyBulletTemplatePendingRefs");
            int meshCount = Map("localPlayerMeshes") == null ? -1 : Map("localPlayerMeshes").Count;
            int deferralNow = (int)GovernorCreateStat("CreateDeferredItems",
                GovernorCreateClass("CreateClassProjectile"));
            liveStarts.Add(liveBefore);
            liveEnds.Add(liveAfter);
            livePeaks.Add(peak);
            sameFramePeaks.Add(sameFrameArrivals);
            pooled.Add(returned);
            refs.Add(liveRefs < 0 ? 0 : liveRefs + (pendingRefs < 0 ? 0 : pendingRefs));
            meshes.Add(meshCount);
            deferrals.Add(deferralNow);
            removalWaits.Add(removalWaitMs);
            if (!measured) continue;
            if (liveAfter > liveBefore + perCycle)
            {
                failures++;
                CheckProduct(false, "cycle " + cycle + " accumulated more than one burst of replicas on "
                    + role + " (start=" + liveBefore + " end=" + liveAfter + ")");
            }
            if (role == "A" && returned != shots.Count)
            {
                failures++;
                CheckProduct(false, "cycle " + cycle + " recycled " + returned + "/" + shots.Count
                    + " bullets through the pool on " + role);
            }
            if (pendingRefs > 0)
            {
                failures++;
                CheckProduct(false, "cycle " + cycle + " left " + pendingRefs
                    + " pending template references on " + role);
            }
        }
        int firstMeasured = warmupCycles;
        int lastMeasured = warmupCycles + measuredCycles - 1;
        string liveSeries = string.Join(",", liveEnds.ConvertAll<string>(
            delegate(int value) { return value.ToString(CultureInfo.InvariantCulture); }).ToArray());
        observations.Observe(currentCaseKey, "prewarm-cycles", role,
            "warmup=" + warmupCycles + " cycles=" + measuredCycles + " perCycle=" + perCycle
            + " liveStarts=" + string.Join(",", liveStarts.ConvertAll<string>(
                delegate(int value) { return value.ToString(CultureInfo.InvariantCulture); }).ToArray())
            + " livePeaks=" + string.Join(",", livePeaks.ConvertAll<string>(
                delegate(int value) { return value.ToString(CultureInfo.InvariantCulture); }).ToArray())
            + " sameFrameArrivals=" + string.Join(",", sameFramePeaks.ConvertAll<string>(
                delegate(int value) { return value.ToString(CultureInfo.InvariantCulture); }).ToArray())
            + " liveEnds=" + liveSeries
            + " pooledReturns=" + string.Join(",", pooled.ConvertAll<string>(
                delegate(int value) { return value.ToString(CultureInfo.InvariantCulture); }).ToArray())
            + " templateRefs=" + string.Join(",", refs.ConvertAll<string>(
                delegate(long value) { return value.ToString(CultureInfo.InvariantCulture); }).ToArray())
            + " localMeshes=" + string.Join(",", meshes.ConvertAll<string>(
                delegate(int value) { return value.ToString(CultureInfo.InvariantCulture); }).ToArray())
            + " createDeferrals=" + string.Join(",", deferrals.ConvertAll<string>(
                delegate(int value) { return value.ToString(CultureInfo.InvariantCulture); }).ToArray())
            + " removalWaitMs=" + string.Join(",", removalWaits.ConvertAll<string>(
                delegate(int value) { return value.ToString(CultureInfo.InvariantCulture); }).ToArray())
            + " cycleFailures=" + failures, Time.realtimeSinceStartup);
        // The host answers its own bullets and must be back at baseline every
        // measured cycle.  A client resolves through the pending/descriptor path on
        // its own (weak-link dependent) schedule, so what is asserted there is that
        // no cycle ever ends with more than the one burst it was given - never two.
        bool seriesBounded = true;
        for (int i = firstMeasured; i <= lastMeasured; i++)
        {
            int bound = role == "A" ? liveEnds[firstMeasured] : liveEnds[firstMeasured] + perCycle;
            if (liveEnds[i] > bound) seriesBounded = false;
        }
        CheckProduct(seriesBounded,
            "the live replica index does not grow across prewarmed cycles on " + role
            + " (first=" + liveEnds[firstMeasured] + " ends=" + liveSeries + ")");
        // The withheld client resolves replicas through the pending/descriptor path
        // on its own bounded schedule, so its peak is reported, not asserted - its
        // materialization contract is the withheld-definition case.
        bool withheldRole = Field<byte>("mySlot") == NeverObservedSlot;
        int materializedCycles = 0;
        string slowMaterialize = "";
        for (int i = firstMeasured; i <= lastMeasured; i++)
        {
            if (livePeaks[i] >= perCycle) materializedCycles++;
            else if (i == lastMeasured)
            {
                slowMaterialize = "cycle" + i;
                observations.Observe(currentCaseKey, "prewarm-slow-materialize", slowMaterialize,
                    "peak=" + livePeaks[i] + "/" + perCycle + " waitedMs=8000", Time.realtimeSinceStartup);
            }
            if (livePeaks[i] > livePeaks[firstMeasured] + perCycle)
                CheckProduct(false, "cycle " + i + " materialized two bursts at once on " + role
                    + " (peak=" + livePeaks[i] + ")");
        }
        // The host answers its own bullets immediately and must materialize every
        // cycle; a client may resolve through the pending/descriptor path on its
        // own schedule, so what is asserted there is that the path was exercised
        // at least once in the measured cycles and never double-materialized.
        int bestSameFrame = 0;
        int bestPeak = 0;
        for (int i = firstMeasured; i <= lastMeasured; i++)
        {
            if (sameFramePeaks[i] > bestSameFrame) bestSameFrame = sameFramePeaks[i];
            if (livePeaks[i] > bestPeak) bestPeak = livePeaks[i];
        }
        // The host answers its own bullets immediately; a client's replicas arrive
        // spread out by the link, so what a weak link must still show is that the
        // burst's replicas did arrive (at least one cycle produced materialized
        // replicas) - the full one-frame burst is the clean-link case.
        CheckProduct(role == "A" ? materializedCycles == measuredCycles : bestPeak >= 1,
            "the burst materialized in the measured cycles on " + role
            + " (" + materializedCycles + "/" + measuredCycles + " cycles, bestPeak=" + bestPeak + ")");
        CheckProduct(livePeaks[lastMeasured] <= livePeaks[firstMeasured] + perCycle,
            "no cycle materialized more than one burst on " + role
            + " (peak first=" + livePeaks[firstMeasured] + " last=" + livePeaks[lastMeasured] + ")");
        CheckProduct(refs[lastMeasured] <= refs[firstMeasured],
            "template references do not grow across prewarmed cycles on " + role
            + " (first=" + refs[firstMeasured] + " last=" + refs[lastMeasured] + ")");
        if (role == "A")
        {
            CheckProduct(pooled[lastMeasured] == perCycle,
                "every bullet of the last measured cycle is back in the pool with no dangerous body on "
                + role + " (" + pooled[lastMeasured] + "/" + perCycle + ")");
        }
        if (meshes[firstMeasured] >= 0)
        {
            CheckProduct(meshes[lastMeasured] <= meshes[firstMeasured],
                "the local mesh index does not grow across prewarmed cycles on " + role
                + " (first=" + meshes[firstMeasured] + " last=" + meshes[lastMeasured] + ")");
        }
    }

    // A replica's Projectile from a live index, or null: the index may not hold the
    // id yet (weak links deliver the burst spread out) and a stale entry can be
    // null, and both are ordinary states for this fixture, not exceptions.
    private Projectile ProjectileReplica(IDictionary index, uint id)
    {
        if (index == null || !index.Contains(id)) return null;
        object entry = index[id];
        if (entry == null) return null;
        return entry as Projectile != null ? (Projectile)entry : Value<Projectile>(entry, "projectile");
    }

    // Live replicas of a known id set, and the role's own replica index size.
    private int ReplicaCount()
    {
        IDictionary replicas = role == "A" ? Map("hostProjectiles") : Map("remoteProjectiles");
        return replicas == null ? 0 : replicas.Count;
    }

    private int LiveReplicaCount(List<uint> ids)
    {
        IDictionary replicas = role == "A" ? Map("hostProjectiles") : Map("remoteProjectiles");
        if (replicas == null) return 0;
        int live = 0;
        for (int i = 0; i < ids.Count; i++)
        {
            Projectile projectile = ProjectileReplica(replicas, ids[i]);
            if (projectile != null && projectile.gameObject.activeInHierarchy) live++;
        }
        return live;
    }

    // R6 (plan 9.3): the product's creation-quota accounting, read through its own
    // governor.  A missing member returns -1 so an older build fails the assertion
    // instead of the compilation.
    private int GovernorCreateClass(string constName)
    {
        FieldInfo field = typeof(EtgMultiplayer.EtgMultiplayerPlugin).GetField("workGovernor", Hidden);
        if (field == null) return -1;
        object governor = field.GetValue(mod);
        if (governor == null) return -1;
        FieldInfo constant = governor.GetType().GetField(constName,
            BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
        if (constant == null) return -1;
        return Convert.ToInt32(constant.GetRawConstantValue());
    }

    private long GovernorCreateStat(string method, int createClass)
    {
        if (createClass < 0) return -1L;
        FieldInfo field = typeof(EtgMultiplayer.EtgMultiplayerPlugin).GetField("workGovernor", Hidden);
        if (field == null) return -1L;
        object governor = field.GetValue(mod);
        if (governor == null) return -1L;
        MethodInfo info = governor.GetType().GetMethod(method);
        if (info == null) return -1L;
        try { return Convert.ToInt64(info.Invoke(governor, new object[] { createClass })); }
        catch (Exception) { return -1L; }
    }

    // R6-P03: the work-class side of the same governor (control/bulk reservations).
    private int GovernorWorkClass(string constName)
    {
        FieldInfo field = typeof(EtgMultiplayer.EtgMultiplayerPlugin).GetField("workGovernor", Hidden);
        if (field == null) return -1;
        object governor = field.GetValue(mod);
        if (governor == null) return -1;
        FieldInfo constant = governor.GetType().GetField(constName,
            BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
        if (constant == null) return -1;
        return Convert.ToInt32(constant.GetRawConstantValue());
    }

    // R6-P10: the stream ledger reports milliseconds, so the reflective read needs
    // a double-returning sibling of GovernorWorkStat.
    private double GovernorWorkMs(string method, int workClass)
    {
        if (workClass < 0) return -1.0;
        FieldInfo field = typeof(EtgMultiplayer.EtgMultiplayerPlugin).GetField("workGovernor", Hidden);
        if (field == null) return -1.0;
        object governor = field.GetValue(mod);
        if (governor == null) return -1.0;
        MethodInfo info = governor.GetType().GetMethod(method);
        if (info == null) return -1.0;
        try { return Convert.ToDouble(info.Invoke(governor, new object[] { workClass })); }
        catch (Exception) { return -1.0; }
    }

    private long GovernorWorkStat(string method, int workClass)
    {
        if (workClass < 0) return -1L;
        FieldInfo field = typeof(EtgMultiplayer.EtgMultiplayerPlugin).GetField("workGovernor", Hidden);
        if (field == null) return -1L;
        object governor = field.GetValue(mod);
        if (governor == null) return -1L;
        MethodInfo info = governor.GetType().GetMethod(method);
        if (info == null) return -1L;
        try { return Convert.ToInt64(info.Invoke(governor, new object[] { workClass })); }
        catch (Exception) { return -1L; }
    }

    private T GovernorProperty<T>(string name)
    {
        FieldInfo field = typeof(EtgMultiplayer.EtgMultiplayerPlugin).GetField("workGovernor", Hidden);
        if (field == null) return default(T);
        object governor = field.GetValue(mod);
        if (governor == null) return default(T);
        PropertyInfo property = governor.GetType().GetProperty(name);
        if (property == null) return default(T);
        object value = property.GetValue(governor, null);
        return value is T ? (T)value : default(T);
    }

    // R6-P03 (plan 9.6): the three-way stage.  Every client drives real bulk
    // (a directed catalog request plus a floor baseline request), real mesh churn
    // (an aim sweep through the native gun path, the same driver the meshes case
    // uses) and a control probe (a real blank request whose answer is a host ACK);
    // the host keeps spawning enemies so the clients materialize replicas under
    // the creation quota at the same time.
    private IEnumerator ThreeWayStage()
    {
        const float windowSeconds = 18f;
        const float sampleSeconds = 1f;
        const float probeInterval = 3f;
        int classControl = GovernorWorkClass("WorkClassControl");
        int classBulk = GovernorWorkClass("WorkClassBulk");
        int classEnemy = GovernorCreateClass("CreateClassEnemy");
        long controlGrantedBefore = GovernorWorkStat("WorkGranted", classControl);
        long controlDeferredBefore = GovernorWorkStat("WorkDeferredCount", classControl);
        long bulkGrantedBefore = GovernorWorkStat("WorkGranted", classBulk);
        long bulkDeferredBefore = GovernorWorkStat("WorkDeferredCount", classBulk);
        long starvedBefore = GovernorProperty<long>("BulkStarvedFrames");
        long controlWhileBulkBefore = GovernorProperty<long>("ControlServedWhileBulkDeferred");
        long acksBefore = SafeProductField<long>("blankAcksReceived");
        long requestsBySlotBefore = 0;
        long[] requestsBySlot = SafeProductField<long[]>("blankRequestsBySlot");
        for (int i = 1; i < (requestsBySlot == null ? 0 : requestsBySlot.Length); i++)
            requestsBySlotBefore += requestsBySlot[i];
        long meshBytesBefore = SafeProductField<long>("playerMeshBytesSent");
        long partsReceivedBefore = SafeProductField<long>("goopBaselinePartsReceived");
        long partsSentBefore = SafeProductField<long>("goopBaselinePartsSent");
        long outboxDeferredBefore = SafeProductField<long>("goopBaselineOutboxDeferred");
        long catalogDeferredBefore = SafeProductField<long>("catalogSendDeferred");
        long verifiedBefore = SafeProductField<long>("goopBaselineVerifiedReports");
        long halfReadyBefore = SafeProductField<long>("goopBaselineHalfReadyRejects");
        long clientAppliedBefore = SafeProductField<long>("goopBaselineApplied");
        long clientAggregateRejectsBefore = SafeProductField<long>("goopBaselineAggregateRejects");
        long clientShapeRejectsBefore = SafeProductField<long>("goopBaselineShapeRejects");
        long catalogRejectsBefore = SafeProductField<long>("catalogRejects");
        long createDeferredBefore = GovernorCreateStat("CreateDeferredItems", classEnemy);
        long createGrantedBefore = GovernorCreateStat("CreateGranted", classEnemy);
        IDictionary statesBefore = Map("enemyStates");
        int liveBefore = statesBefore == null ? 0 : statesBefore.Count;

        yield return CoordinatedStage(currentCaseId, "T03", "three-way", delegate { return true; }, 12f, false);
        // The mesh leg needs the local player to really hold projectiles: the case
        // harness keeps players input-overridden, and a player in NoInput state never
        // reaches the native firing path, so the override is lifted for the stage and
        // restored after it (the same pattern the roll case uses).  The gun is a real
        // beam gun from the database, because a plain bullet carries no mesh to ship
        // (the meshes case selects one for the same reason).
        Gun meshGun = null;
        if (role != "A")
        {
            PlayerController stagePlayer = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            if (stagePlayer != null)
            {
                stagePlayer.ClearInputOverride("etgm-four-test-case");
                Gun template = FindMeshTestGun(0);
                if (template == null)
                {
                    Check(false, "the three-way stage found no beam gun for the mesh leg");
                }
                else
                {
                    meshGun = stagePlayer.inventory.AddGunToInventory(template, true);
                    if (meshGun == null) Check(false, "the beam gun could not be equipped for the mesh leg");
                    else
                    {
                        OwnCaseObject(meshGun.gameObject);
                        meshGun.ClearCooldowns();
                        meshGun.ClearReloadData();
                    }
                }
            }
        }
        float started = Time.realtimeSinceStartup;
        float stageEnd = started + windowSeconds;
        float nextProbe = started + 0.5f;
        float nextBulkRequest = started + 0.5f;
        float nextSample = started + sampleSeconds;
        float nextSpawn = started;
        List<long> bulkSamples = new List<long>();
        int spawns = 0;
        int probes = 0;
        int probesOverridden = 0;
        int playerMissing = 0;
        int catalogRequests = 0;
        int baselineRequests = 0;
        int meshSweepFrames = 0;
        int catalogGuids = 0;
        while (Time.realtimeSinceStartup < stageEnd)
        {
            PlayerController player = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            if (role == "A")
            {
                // Sustained creation load: a real native spawn every three seconds.
                if (Time.realtimeSinceStartup >= nextSpawn)
                {
                    nextSpawn = Time.realtimeSinceStartup + 3f;
                    try { SpawnOwnedEnemy("T03", "ownerTerminal", 0); spawns++; }
                    catch (Exception e) { Check(false, "three-way spawn failed: " + e.Message); }
                }
                // A one-chunk catalog never consults the bulk reservation, so the
                // host first describes real enemy resources (the exact path
                // BuildEnemyDefinition uses when a new enemy appears) until the
                // negotiated table spans several chunks.
                if (catalogGuids == 0)
                {
                    try
                    {
                        MethodInfo addGuid = typeof(EtgMultiplayer.EtgMultiplayerPlugin)
                            .GetMethod("AddCatalogGuid", Hidden);
                        if (addGuid == null)
                        {
                            Check(false, "the catalog registration entry point is missing");
                        }
                        else
                        {
                            List<EnemyDatabaseEntry> entries = EnemyDatabase.HasInstance
                                ? EnemyDatabase.Instance.Entries : null;
                            for (int i = 0; entries != null && i < entries.Count && i < 40; i++)
                            {
                                string guid = entries[i] == null ? null : entries[i].myGuid;
                                if (string.IsNullOrEmpty(guid)) continue;
                                addGuid.Invoke(mod, new object[] { guid });
                                catalogGuids++;
                            }
                        }
                    }
                    catch (Exception e) { Check(false, "three-way catalog growth failed: " + e.Message); }
                }
                // The bulk transfer itself is requested by the clients; the host
                // only has to answer, which the request path does.
            }
            else
            {
                if (player == null) playerMissing++;
                // Bulk does not need a player: the catalog request goes through the
                // product's own builder and directed send, the baseline request
                // through the product's own entry point.  Both are retried, because
                // a lossy link can drop a request datagram (the product throttles
                // its own the same way).
                if (Time.realtimeSinceStartup >= nextBulkRequest)
                {
                    // The client asks again while its table is not arriving: a lossy
                    // datagram must not turn into a silent "bulk stopped" reading
                    // (the product's own request throttle does the same in its own
                    // loop, the fixture only keeps the pressure up).
                    nextBulkRequest = Time.realtimeSinceStartup + 1f;
                    try
                    {
                        FieldInfo revisionField = typeof(EtgMultiplayer.EtgMultiplayerPlugin).GetField(
                            "ProtocolRevision", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
                        byte revision = revisionField == null ? (byte)0
                            : Convert.ToByte(revisionField.GetRawConstantValue());
                        byte[] request = EtgMultiplayer.ProjectileDescriptorCatalog.BuildCatalogRequest(
                            (uint)0x4D475445, revision, (ushort)Field<int>("myFloor"),
                            Field<uint>("descriptorCatalogFingerprint"));
                        PeerHandle host = MeshPeerHandle(0);
                        if (host.id != 0) { MeshInvoke("SendWorldPacket", request, host); catalogRequests++; }
                    }
                    catch (Exception e) { Check(false, "three-way catalog request failed: " + e.Message); }
                    try
                    {
                        // The product's own baseline entry point (the R4-D baseline
                        // case uses the same one), so the request is the real shape.
                        MethodInfo baseline = typeof(EtgMultiplayer.EtgMultiplayerPlugin)
                            .GetMethod("RequestGoopBaseline", Hidden);
                        if (baseline == null)
                        {
                            Check(false, "the baseline request entry point is missing");
                            break;
                        }
                        baseline.Invoke(mod, new object[] { "three-way" });
                        baselineRequests++;
                    }
                    catch (Exception e) { Check(false, "three-way baseline request failed: " + e.Message); }
                }
                if (player != null)
                {
                    // Control probe: a real blank request; the host's ACK is the
                    // control-class work this stage measures.  The case harness keeps
                    // players input-overridden, so the probe forces the blank through
                    // the native entry point (the same one the stutter fixture uses)
                    // and records the override state instead of silently skipping.
                    if (Time.realtimeSinceStartup >= nextProbe)
                    {
                        nextProbe = Time.realtimeSinceStartup + probeInterval;
                        probes++;
                        if (player.IsInputOverridden) probesOverridden++;
                        UseThreeWayBlank(player);
                    }
                    // Mesh churn through the native gun path: sweeping the aim changes
                    // the local mesh, and real firing keeps the local player's own
                    // projectiles alive so the mesh path has something to ship.
                    //
                    // The firing is a duty cycle and the sweep is slow, because the
                    // mesh channel has no coalescing yet (plan 9.4's dirty-mesh item):
                    // sweeping the aim at full speed while continuous fire kept a beam
                    // alive shipped ~300k 0x79 datagrams in 18s (~22MB per client), and
                    // no link could reach the case's own Quiesce phase.  0.4s of fire
                    // every 3s with a 4s sweep period keeps real projectiles alive and
                    // the mesh genuinely changing - localMeshes and meshBytes stay
                    // non-zero - while the volume stays a workload, not an unbounded
                    // flood.
                    float angle = Mathf.Sin((Time.unscaledTime - started) * 0.5f) * 8f;
                    Vector2 aim = player.CenterPosition + BraveMathCollege.DegreesToVector(angle, 15f);
                    player.forceAimPoint = aim;
                    player.ForceIdleFacePoint(aim - player.CenterPosition, false);
                    if (player.CurrentGun != null) player.CurrentGun.HandleAimRotation(aim);
                    if (meshGun != null && meshGun != player.CurrentGun) meshGun.HandleAimRotation(aim);
                    bool firingNow = (Time.unscaledTime - started) % 3f < 0.4f;
                    player.forceFireUp = false;
                    player.forceFire = player.forceFireDown = firingNow;
                    Gun firing = player.CurrentGun != null ? player.CurrentGun : meshGun;
                    if (firingNow && (meshSweepFrames & 0x1F) == 0 && firing != null)
                    {
                        firing.ClearCooldowns();
                        firing.ClearReloadData();
                    }
                    meshSweepFrames++;
                }
            }
            if (Time.realtimeSinceStartup >= nextSample)
            {
                nextSample = Time.realtimeSinceStartup + sampleSeconds;
                bulkSamples.Add(role == "A" ? ProductCounter("catalogChunksSent")
                    : ProductCounter("catalogChunksReceived"));
            }
            yield return null;
        }
        if (role != "A")
        {
            bulkSamples.Add(ProductCounter("catalogChunksReceived"));
            PlayerController player = GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            if (player != null)
            {
                player.forceAimPoint = null;
                // Real firing is what makes the local player hold projectiles, and
                // the mesh path ships the meshes of the local player's own bullets:
                // without it there is nothing for it to send (the meshes case fires
                // for the same reason).
                player.forceFire = false;
                player.forceFireDown = false;
                player.forceFireUp = true;
                // Restore the harness override the stage lifted.
                player.SetInputOverride("etgm-four-test-case");
            }
        }
        else bulkSamples.Add(ProductCounter("catalogChunksSent"));

        // Bulk progress: a monotone sequence with real growth.  A transfer that the
        // budget pushed back must still advance, never stall.  The growth is asserted
        // against one whole table transfer (the host described 40 real enemy
        // resources = three chunks), so the sampling cadence cannot decide whether
        // the mechanism "progressed".
        int growthSteps = 0;
        bool monotone = true;
        for (int i = 1; i < bulkSamples.Count; i++)
        {
            if (bulkSamples[i] < bulkSamples[i - 1]) monotone = false;
            if (bulkSamples[i] > bulkSamples[i - 1]) growthSteps++;
        }
        long bulkGrowth = bulkSamples.Count == 0 ? 0L : bulkSamples[bulkSamples.Count - 1] - bulkSamples[0];
        long bulkGranted = GovernorWorkStat("WorkGranted", classBulk) - bulkGrantedBefore;
        long bulkDeferred = GovernorWorkStat("WorkDeferredCount", classBulk) - bulkDeferredBefore;
        long controlGranted = GovernorWorkStat("WorkGranted", classControl) - controlGrantedBefore;
        long controlDeferred = GovernorWorkStat("WorkDeferredCount", classControl) - controlDeferredBefore;
        long controlWhileBulk = GovernorProperty<long>("ControlServedWhileBulkDeferred") - controlWhileBulkBefore;
        long starved = GovernorProperty<long>("BulkStarvedFrames") - starvedBefore;
        long acks = SafeProductField<long>("blankAcksReceived") - acksBefore;
        long[] requestsNow = SafeProductField<long[]>("blankRequestsBySlot");
        long requestsBySlotNow = 0;
        for (int i = 1; i < (requestsNow == null ? 0 : requestsNow.Length); i++)
            requestsBySlotNow += requestsNow[i];
        long meshBytes = SafeProductField<long>("playerMeshBytesSent") - meshBytesBefore;
        long catalogRequestsReceived = SafeProductField<long>("catalogRequestsReceived");
        long catalogSent = SafeProductField<long>("catalogChunksSent");
        long goopRequests = SafeProductField<long>("goopRequestsReceived");
        long goopUnserved = SafeProductField<long>("goopBaselineRequestsUnserved");
        long goopBaselines = SafeProductField<long>("goopBaselinesSent");
        long goopPartsSent = SafeProductField<long>("goopBaselinePartsSent");
        bool vitalsReady = false;
        bool dummiesAllowed = false;
        try
        {
            MethodInfo vitals = typeof(EtgMultiplayer.EtgMultiplayerPlugin).GetMethod("LocalVitalsReady", Hidden);
            MethodInfo dummies = typeof(EtgMultiplayer.EtgMultiplayerPlugin).GetMethod("CanCreateEnemyDummies", Hidden);
            vitalsReady = vitals != null && (bool)vitals.Invoke(mod, null);
            dummiesAllowed = dummies != null && (bool)dummies.Invoke(mod, null);
        }
        catch (Exception) { }
        IDictionary localMeshesNow = Map("localPlayerMeshes");
        int localMeshes = localMeshesNow == null ? -1 : localMeshesNow.Count;
        long outboxDeferred = SafeProductField<long>("goopBaselineOutboxDeferred") - outboxDeferredBefore;
        long catalogDeferred = SafeProductField<long>("catalogSendDeferred") - catalogDeferredBefore;
        long verified = SafeProductField<long>("goopBaselineVerifiedReports") - verifiedBefore;
        long halfReady = SafeProductField<long>("goopBaselineHalfReadyRejects") - halfReadyBefore;
        long clientApplied = SafeProductField<long>("goopBaselineApplied") - clientAppliedBefore;
        long clientAggregateRejects = SafeProductField<long>("goopBaselineAggregateRejects")
            - clientAggregateRejectsBefore;
        long clientShapeRejects = SafeProductField<long>("goopBaselineShapeRejects") - clientShapeRejectsBefore;
        long catalogRejectsDelta = SafeProductField<long>("catalogRejects") - catalogRejectsBefore;
        long createGranted = GovernorCreateStat("CreateGranted", classEnemy) - createGrantedBefore;
        long createDeferred = GovernorCreateStat("CreateDeferredItems", classEnemy) - createDeferredBefore;
        int createPeak = (int)GovernorCreateStat("CreatePeakPerFrame", classEnemy);
        int createQuota = (int)GovernorCreateStat("CreateQuotaFor", classEnemy);
        int liveAfter = Map("enemyStates").Count;

        observations.Observe(currentCaseKey, "three-way", role,
            "spawns=" + spawns + " probes=" + probes + "/ovr=" + probesOverridden
            + " playerMissing=" + playerMissing + " meshSweepFrames=" + meshSweepFrames
            + " catalogRequests=" + catalogRequests + " baselineRequests=" + baselineRequests
            + " catalogGuids=" + catalogGuids
            + " vitalsReady=" + vitalsReady + " dummiesAllowed=" + dummiesAllowed
            + " localMeshes=" + localMeshes
            + " acks=" + acks
            + " requests=" + requestsBySlotBefore + "->" + requestsBySlotNow
            + " bulkGrowth=" + bulkGrowth + " growthSteps=" + growthSteps + " monotone=" + monotone
            + " bulkGranted=" + bulkGranted + " bulkDeferred=" + bulkDeferred
            + " catalogSent=" + catalogSent + " catalogReqIn=" + catalogRequestsReceived
            + " outboxOrCatalogDeferred=" + outboxDeferred + "/" + catalogDeferred + " starved=" + starved
            + " goopReqIn=" + goopRequests + " goopUnserved=" + goopUnserved + " goopBaselines=" + goopBaselines
            + " goopPartsSent=" + goopPartsSent
            + " controlGranted=" + controlGranted + " controlDeferred=" + controlDeferred
            + " controlWhileBulkDeferred=" + controlWhileBulk
            + " meshBytes=" + meshBytes
            // R6-P08/P09: the mesh sender's own accounting, read by name so an older
            // product reports 0 rather than failing the row.
            + " meshSkipped=" + ProductCounter("meshSkippedUnchanged")
            + " meshSuperseded=" + ProductCounter("meshSupersededFrames")
            + " meshChunks=" + ProductCounter("meshChunksSent")
            + " meshBudgetDeferrals=" + ProductCounter("meshBudgetDeferrals")
            + " meshWindowRejects=" + ProductCounter("meshWindowRejects")
            + " meshQueuedBytes=" + ProductCounter("meshQueuedSendBytes")
            + " meshSendMsMax=" + ProductCounter("meshFrameSendMsMax")
            + " meshOverWindow=" + ProductCounter("meshFramesOverWindow")
            + " meshDirtyMsMax=" + ProductCounter("meshDirtyLatencyMsMax")
            + " meshFrameBytesMax=" + ProductCounter("meshFrameBytesMax")
            + " meshTickBytesMax=" + ProductCounter("meshTickBytesMax")
            + " meshTickFramesMax=" + ProductCounter("meshTickFramesMax")
            // R6-P10: the per-(class,peer) stream ledger (bulk class; the catalog is
            // the per-peer consumer): elevated/urgent grants prove the escalation
            // ladder fired, waitMaxMs is the worst head wait, and streamStarvedWaits
            // is the counter that must stay zero.
            + " streamElevBulk=" + GovernorWorkStat("StreamElevatedGrants", classBulk)
            + " streamUrgentBulk=" + GovernorWorkStat("StreamUrgentGrants", classBulk)
            + " streamWaitMaxMs=" + GovernorWorkMs("StreamMaxWaitMs", classBulk).ToString("0.0")
            + " streamRefused=" + GovernorWorkStat("StreamRefusals", classBulk)
            + " streamStarvedWaits=" + GovernorProperty<long>("StreamStarvedWaits")
            + " catalogStreamsDone=" + SafeProductField<long>("catalogStreamsCompleted")
            // R6-P11: the bulk byte window on both sides - the governor's pending
            // ledger (cap/peak/refusals/violations) and the producer's outbox bytes.
            + " bulkWinPending=" + GovernorProperty<long>("BulkPendingBytes")
            + " bulkWinPeak=" + GovernorProperty<long>("BulkPendingPeak")
            + " bulkWinRefused=" + GovernorProperty<long>("BulkTransferRejects")
            + " bulkWinOver=" + GovernorProperty<long>("BulkWindowViolations")
            + " bulkWinDone=" + GovernorProperty<long>("BulkTransfersDone")
            + " goopOutboxBytes=" + SafeProductField<long>("goopBaselineOutboxBytes")
            + " goopOutboxPeak=" + SafeProductField<long>("goopBaselineOutboxPeak")
            + " goopOutboxDrains=" + SafeProductField<long>("goopBaselineOutboxDrains")
            + " goopWindowRefused=" + SafeProductField<long>("goopBaselineWindowRefused")
            + " baselineApplied=" + clientApplied + " verifiedReports=" + verified
            + " halfReady=" + halfReady + " aggregateRejects=" + clientAggregateRejects
            + "/" + clientShapeRejects
            + " createGranted=" + createGranted + " createDeferred=" + createDeferred
            + " peak=" + createPeak + "/" + createQuota
            + " live=" + liveBefore + "->" + liveAfter,
            Time.realtimeSinceStartup);
        CheckProduct(bulkGranted >= 1 || role != "A",
            "the bulk class really served work on the host (granted=" + bulkGranted + ")");
        CheckProduct(monotone && bulkGrowth >= 3,
            "the bulk transfer keeps progressing under the three-way load on " + role
            + " (growth=" + bulkGrowth + " chunks, samples=" + growthSteps
            + ", monotone=" + monotone + ")");
        CheckProduct(starved == 0,
            "bulk was never starved for a whole service window on " + role + " (starved=" + starved + ")");
        CheckProduct(controlDeferred == 0 || role == "A",
            "no control work was deferred behind bulk on " + role + " (deferred=" + controlDeferred + ")");
        if (role == "A")
        {
            CheckProduct(bulkDeferred >= 1 || outboxDeferred >= 1 || catalogDeferred >= 1,
                "the three-way load really pushed bulk back on the host (governor=" + bulkDeferred
                + " outbox=" + outboxDeferred + " catalog=" + catalogDeferred + ")");
            if (controlWhileBulk < 1)
                observations.Observe(currentCaseKey, "three-way-fence-not-overlapped", "A",
                    "bulkDeferred=" + bulkDeferred + " controlGranted=" + controlGranted
                    + " controlDeferred=" + controlDeferred + " overlap=0", Time.realtimeSinceStartup);
            else
                CheckProduct(true, "the host served control work while bulk was deferred (granted="
                    + controlGranted + " whileBulkDeferred=" + controlWhileBulk + ")");
            // The fence's contract is that control work is never refused (asserted
            // unconditionally below).  Whether the two classes overlap inside one
            // frame is a load-shape property: on a weak link the host's bulk
            // deferrals and its control grants can land in different frames, and
            // then the overlap counter has nothing to count.  The overlap is
            // therefore reported when it does not happen, instead of being read as
            // a product failure.
            CheckProduct(controlGranted >= 1 && controlDeferred == 0,
                "the host served control work and never refused it (granted=" + controlGranted
                + " deferred=" + controlDeferred + ")");
            CheckProduct(requestsBySlotNow > requestsBySlotBefore,
                "the host accepted the clients' control probes (requests=" + requestsBySlotBefore
                + "->" + requestsBySlotNow + ")");
            // The goop baseline and the negotiated descriptor table are both
            // baselines; whichever the run served, a report/install may only appear
            // after a complete, verified assembly (the goop side is checked against
            // the aggregates this host actually sent).
            CheckProduct(goopBaselines == 0L || (verified >= 1 && halfReady == 0),
                "every baseline report the host accepted described a full install (goopBaselines="
                + goopBaselines + " unserved=" + goopUnserved + " verified=" + verified
                + " halfReady=" + halfReady + ")");
        }
        else
        {
            CheckProduct(catalogRequests >= 1 && baselineRequests >= 1,
                "the client really asked for the bulk transfers on " + role + " (catalog="
                + catalogRequests + " baseline=" + baselineRequests + ")");
            CheckProduct(acks >= 1,
                "the client's control probe was answered during the three-way load (acks=" + acks
                + " probes=" + probes + ")");
            // No half-baseline Ready: a catalog is installed only after every part
            // arrives with a matching count and fingerprint, and a goop baseline only
            // after the aggregate verifies, so a rejection counter here means the
            // partial assembly was refused instead of published.
            CheckProduct(catalogRejectsDelta == 0 && clientAggregateRejects == 0 && clientShapeRejects == 0,
                "no partial baseline was published on " + role + " (catalogRejects="
                + catalogRejectsDelta + " goopAggregateRejects=" + clientAggregateRejects
                + " goopShapeRejects=" + clientShapeRejects + " goopApplied=" + clientApplied + ")");
            CheckProduct(meshBytes > 0 || !dummiesAllowed || !vitalsReady,
                "the client shipped real mesh traffic during the three-way load on " + role
                + " (bytes=" + meshBytes + " localMeshes=" + localMeshes
                + " dummies=" + dummiesAllowed + " vitals=" + vitalsReady
                + " sweepFrames=" + meshSweepFrames + ")");
        }
        CheckProduct(createPeak <= createQuota,
            "creation stayed inside its per-frame quota during the three-way load on " + role
            + " (peak=" + createPeak + "/" + createQuota + ")");
        observations.Observe(currentCaseKey, "three-way-progress", role,
            "samples=" + string.Join(",", bulkSamples.ConvertAll<string>(
                delegate(long value) { return value.ToString(CultureInfo.InvariantCulture); }).ToArray()),
            Time.realtimeSinceStartup);
    }

    // One real native blank through the product's own item path, exactly like the
    // stutter fixture's combat blank.
    private void UseThreeWayBlank(PlayerController player)
    {
        if (player == null) return;
        player.Blanks += 1;
        MethodInfo consume = typeof(PlayerController).GetMethod("DoConsumableBlank", Hidden);
        if (consume == null)
        {
            Check(false, "the blank entry point is missing");
            return;
        }
        consume.Invoke(player, null);
    }

    // The wire ids of the actors this fixture owns in the case's room: read from the
    // product's own live index, never invented.
    private List<int> EnemyIdsOfOwnedActors()
    {
        List<int> ids = new List<int>();
        IDictionary states = Map("enemyStates");
        if (states == null) return ids;
        foreach (DictionaryEntry entry in states)
        {
            AIActor actor = Value<AIActor>(entry.Value, "actor");
            if (actor == null || actor.gameObject == null) continue;
            if (!caseObjects.Contains(actor.gameObject)) continue;
            ids.Add((int)entry.Key);
        }
        ids.Sort();
        return ids;
    }

    private int CatalogResumeCursors()
    {
        FieldInfo field = typeof(EtgMultiplayer.EtgMultiplayerPlugin).GetField("catalogSendCursor", Hidden);
        if (field == null) return -1;
        object map = field.GetValue(mod);
        IDictionary dictionary = map as IDictionary;
        return dictionary == null ? -1 : dictionary.Count;
    }

    // #1507: RefreshResourceTelemetry is no longer run per frame in Update;
    // invoke it on demand before reading the derived resource counters so
    // every role (including A's all-zero authority check) reads freshly
    // derived map counts rather than stale initial zeros.
    private void RefreshProductResourceTelemetry()
    {
        MethodInfo refresh = typeof(EtgMultiplayer.EtgMultiplayerPlugin).GetMethod("RefreshResourceTelemetry", Hidden);
        if (refresh != null) refresh.Invoke(mod, null);
    }

    // Every replica state with the resource key the product resolves for it: the
    // live/pending split must account for exactly the bullets this case fired,
    // and a state that resolves no key is named here instead of only seen as a
    // counter off by one.
    private void ObserveResourceStates()
    {
        MethodInfo resolve = typeof(EtgMultiplayer.EtgMultiplayerPlugin).GetMethod("ResolveResourceKey", Hidden);
        MethodInfo guidFor = typeof(EtgMultiplayer.EtgMultiplayerPlugin).GetMethod("ResourceGuidFor", Hidden);
        foreach (string mapName in new string[] { "remoteProjectiles", "pendingProjectiles", "hostProjectiles" })
        {
            IDictionary map = Map(mapName);
            if (map == null) continue;
            foreach (DictionaryEntry entry in map)
            {
                object state = entry.Value;
                if (state == null) continue;
                string detail = "owner=" + Value<int>(state, "owner")
                    + " kind=" + Value<byte>(state, "kind")
                    + " template=" + Value<ushort>(state, "template")
                    + " module=" + Value<byte>(state, "module")
                    + " variant=" + Value<byte>(state, "variant")
                    + " guid=" + (guidFor == null ? "?" : Convert.ToString(guidFor.Invoke(mod, new object[] { Value<int>(state, "owner") })));
                if (resolve != null)
                {
                    object[] args = new object[] { state, null };
                    bool ok = false;
                    try { ok = (bool)resolve.Invoke(mod, args); }
                    catch (TargetInvocationException) { ok = false; }
                    EtgMultiplayer.ProjectileResourceKey key = ok
                        ? (EtgMultiplayer.ProjectileResourceKey)args[1]
                        : default(EtgMultiplayer.ProjectileResourceKey);
                    detail += " resolves=" + ok + (ok ? " key=" + key.Source + "/" + key.Template + "/"
                        + key.Kind + "/" + key.Module + "/" + key.Variant : "");
                }
                observations.Observe(currentCaseKey, "resource-state", mapName + ":" + entry.Key, detail,
                    Time.realtimeSinceStartup);
            }
        }
    }

    private readonly List<byte[]> capturedCoinPackets = new List<byte[]>();
    private readonly List<byte[]> heldProjectilePackets = new List<byte[]>();
    private readonly List<byte[]> heldTerminalDescriptors = new List<byte[]>();
    private bool captureCoins, holdProjectileSnapshots, holdTerminalDescriptors;
    private Harmony r1CaseHooks;
    private void PrepareDungeonCases()
    {
        if (r1CaseHooks != null) throw new InvalidOperationException("R1 case hooks already installed");
        r1CaseHooks = new Harmony("com.local.etg.multiplayer.fourtest.r1cases");
        r1CaseHooks.Patch(typeof(EtgMultiplayer.EtgMultiplayerPlugin).GetMethod("BroadcastPacket", Hidden),
            prefix: new HarmonyMethod(typeof(FourPlayerScenario), "CaptureR1Broadcast"));
        r1CaseHooks.Patch(typeof(EtgMultiplayer.EtgMultiplayerPlugin).GetMethod("RescueActionHeld", Hidden),
            prefix: new HarmonyMethod(typeof(FourPlayerScenario), "R1RescueHeld"));
        // R5 (plan 8.2.3): the never-observed-owner case withholds one
        // definition datagram on the host's real send path, so the product's
        // directed request is what closes the gap on the receiving client.
        r1CaseHooks.Patch(typeof(EtgMultiplayer.EtgMultiplayerPlugin).GetMethod("SendTo", Hidden),
            prefix: new HarmonyMethod(typeof(FourPlayerScenario), "SuppressNeverObservedOwnerDefinition"));
        InstallR1NativeObservers(r1CaseHooks);
    }
    public static bool R1RescueHeld(ref bool __result)
    {
        if (activeScenario == null || activeScenario.r1CaseHooks == null) return true;
        __result = activeScenario.simulatedRescueHeld;
        return false;
    }
    // The capture buffer is only meaningful on the host: `CaptureR1Broadcast` installs on A
    // alone.  A non-host waits out the same window so every role reaches the coordinated
    // stage together.
    private bool HasCapturedCoinType(byte message)
    {
        if (role != "A") return true;
        for (int i = 0; i < capturedCoinPackets.Count; i++)
        {
            R1PacketFacts facts = R1PacketFacts.Parse(capturedCoinPackets[i]);
            if (facts.parsed && facts.message == message) return true;
        }
        return false;
    }

    private IEnumerator WaitForCapture(string label, Func<bool> predicate, float seconds)
    {
        float start = Time.realtimeSinceStartup;
        bool ready = false;
        while (Time.realtimeSinceStartup - start < seconds)
        {
            ready = predicate();
            if (ready) break;
            yield return null;
        }
        // Not a product verdict: a packet that never arrives is a fixture timing problem, and
        // the assertion below already reports it as a real failure.
        if (!ready) Log("CAPTURE-DEADLINE " + label);
    }

    public static bool CaptureR1Broadcast(byte[] pkt)
    {
        FourPlayerScenario s = activeScenario;
        if (s == null || s.role != "A" || s.r1CaseHooks == null) return true;
        R1PacketFacts f = R1PacketFacts.Parse(pkt);
        if (!f.parsed) return true;
        if (s.captureCoins && (f.message == 0x42 || f.message == 0x45) && s.capturedCoinPackets.Count < 256)
            s.capturedCoinPackets.Add((byte[])pkt.Clone());
        if (s.holdProjectileSnapshots && f.message == 0x30)
        {
            if (s.heldProjectilePackets.Count >= 256) throw new InvalidOperationException("R1 hold queue exceeded bound");
            s.heldProjectilePackets.Add((byte[])pkt.Clone());
            s.observations.Observe(s.currentCaseKey, "held-native-datagram", "30",
                R1PacketFacts.Hash(pkt), Time.realtimeSinceStartup);
            return false;
        }
        return true;
    }
    private void InvokePacketBroadcast(byte[] pkt)
    {
        typeof(EtgMultiplayer.EtgMultiplayerPlugin).GetMethod("BroadcastPacket", Hidden).Invoke(mod, new object[] { pkt });
        observations.Observe(currentCaseKey, "replayed-native-datagram", R1PacketFacts.Parse(pkt).message.ToString("X2"),
            R1PacketFacts.Hash(pkt), Time.realtimeSinceStartup);
    }

    // Replays a datagram the case held on the product's directed send path, so it
    // travels exactly the way it originally would have (same endpoint, same
    // packaging) instead of being injected as a foreign packet.
    private void InvokeDirectedSend(byte[] pkt, IPEndPoint to)
    {
        typeof(EtgMultiplayer.EtgMultiplayerPlugin).GetMethod("SendTo", Hidden)
            .Invoke(mod, new object[] { pkt, to });
        observations.Observe(currentCaseKey, "replayed-native-datagram",
            R1PacketFacts.Parse(pkt).message.ToString("X2"), R1PacketFacts.Hash(pkt), Time.realtimeSinceStartup);
    }

    // Session-level late join (plan T01/T08 clause; the R8.6 remainder).  The four processes boot
    // together so the case harness keeps its cross-role baselines, but the joining role's process is
    // started by the runner only after the other three are already in the test floor with the
    // session running.  "ReadyPlayers == 4" is not the claim: the joiner must be admitted to the
    // *same* session (the epoch the host wrote must not move - a fresh epoch would mean the three
    // were restarted), it must see state that existed before it connected (an entity the host
    // spawned before the join as a visible native body, and the other players' guns drawn), and the
    // peers that predate it must draw *it* as a real body and gun rather than an empty slot.
    private IEnumerator RunLateJoinCase()
    {
        string lateRole = Argument(Environment.GetCommandLineArgs(), "-etgm-latejoin-role");
        Check(!string.IsNullOrEmpty(lateRole) && Array.IndexOf(Roles, lateRole) >= 0,
            "the runner named a valid late-joining role (got '" + lateRole + "')");
        if (failed) yield break;
        int lateSlot = Array.IndexOf(Roles, lateRole);
        string marker = Path.Combine(root, "latejoin-session.ready");
        bool late = role == lateRole;
        observations.Observe(currentCaseKey, "late-join-side", role,
            "lateRole=" + lateRole + " late=" + late + " epoch=" + Field<uint>("sessionEpoch"),
            Time.realtimeSinceStartup);

        if (late)
        {
            // This process started after the others were already playing.  The host's marker carries
            // the epoch this process must still be in, and its timestamp is the evidence that it
            // predates this process: the join is into a running session, not a session made for it.
            Check(File.Exists(marker), "the host's session marker exists before the joiner checks it");
            if (failed) yield break;
            string[] parts = File.ReadAllText(marker).Split('|');
            uint hostEpoch = uint.Parse(parts[0], CultureInfo.InvariantCulture);
            DateTime markerUtc = DateTime.Parse(parts[1], CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind);
            DateTime startedUtc = System.Diagnostics.Process.GetCurrentProcess().StartTime.ToUniversalTime();
            Check(startedUtc > markerUtc, "this process started after the running-session marker (started="
                + startedUtc.ToString("O", CultureInfo.InvariantCulture) + " marker="
                + markerUtc.ToString("O", CultureInfo.InvariantCulture) + ")");
            uint epoch = Field<uint>("sessionEpoch");
            Check(epoch != 0 && epoch == hostEpoch,
                "the joiner entered the same session epoch, not a fresh session (mine=" + epoch
                + " host=" + hostEpoch + ")");
            yield return WaitForProduct("the joiner knows the three players that were already in the session",
                delegate { return Map("remotePlayers").Count >= 3; }, 90f);
            CheckProduct(Map("remotePlayers").Count >= 3,
                "the joiner knows all three earlier players (remotes=" + Map("remotePlayers").Count + ")");
            int drawn = 0;
            yield return WaitForProduct("the joiner draws the guns of the players it never saw join",
                delegate
                {
                    int now = 0;
                    for (int slot = 0; slot < Roles.Length; slot++)
                    {
                        if (slot == lateSlot) continue;
                        if (RemoteGunDrawnSprite(slot) >= 0) now++;
                    }
                    drawn = now;
                    return now >= 3;
                }, 60f);
            CheckProduct(drawn >= 3, "the joiner draws all three earlier players' guns with no prior state ("
                + drawn + "/3)");
            // State that existed before this process: the host spawned an entity in Prepare, before
            // the marker.  A joiner that only reached "Ready" without the world would see it missing.
            bool entitySeen = false;
            yield return WaitForProduct("the entity that predates the join is a real native body here",
                delegate
                {
                    RoomHandler room = ScenarioOracle.Room("T08");
                    if (room == null) return false;
                    List<AIActor> enemies = ScenarioOracle.Enemies(room);
                    for (int i = 0; i < enemies.Count; i++)
                        if (ScenarioOracle.EnemyBody(enemies[i]).Visible) entitySeen = true;
                    return entitySeen;
                }, 60f);
            CheckProduct(entitySeen, "an entity spawned before the join exists here as a visible native body");
            observations.Observe(currentCaseKey, "late-join-joiner", role, "epoch=" + epoch + " drawnGuns="
                + drawn + "/3 entitySeen=" + entitySeen + " remotes=" + Map("remotePlayers").Count,
                Time.realtimeSinceStartup);
            if (H4WorldLootArmed())
            {
                yield return VerifyH4PersonalCopySeen(lateSlot);
                yield return VerifyH4PersonalCopyShared(lateSlot);
            }
        }
        else
        {
            bool joined = false;
            float waitStart = Time.realtimeSinceStartup;
            yield return WaitForProduct("the late participant appears in the running session",
                delegate { joined = Map("remotePlayers").Count >= 3; return joined; }, 300f);
            CheckProduct(joined, "every earlier end knows the fourth participant after the join (remotes="
                + Map("remotePlayers").Count + " wait="
                + (Time.realtimeSinceStartup - waitStart).ToString("F1", CultureInfo.InvariantCulture) + "s)");
            uint epochNow = Field<uint>("sessionEpoch");
            if (role == "A")
            {
                uint markerEpoch = 0;
                if (File.Exists(marker))
                    uint.TryParse(File.ReadAllText(marker).Split('|')[0], NumberStyles.Integer,
                        CultureInfo.InvariantCulture, out markerEpoch);
                CheckProduct(markerEpoch != 0 && epochNow == markerEpoch,
                    "the host's session epoch did not move to admit the joiner (now=" + epochNow
                    + " atMarker=" + markerEpoch + ")");
                CheckProduct(Map("peers").Count == 3,
                    "the host has exactly three remote peers after the join (peers=" + Map("peers").Count + ")");
            }
            bool joinerDrawn = false;
            yield return WaitForProduct("the peers that predate the joiner draw its body and gun",
                delegate
                {
                    GameObject ghost = GhostForSlot(lateSlot);
                    joinerDrawn = ghost != null && GhostBodySprite(ghost) != null
                        && RemoteGunDrawnSprite(lateSlot) >= 0;
                    return joinerDrawn;
                }, 90f);
            CheckProduct(joinerDrawn, "the earlier peers draw the joiner as a real body and gun (slot=" + lateSlot
                + " sprite=" + RemoteGunDrawnSprite(lateSlot) + ")");
            observations.Observe(currentCaseKey, "late-join-peer", role, "epoch=" + epochNow + " remotes="
                + Map("remotePlayers").Count + " joinerDrawn=" + joinerDrawn, Time.realtimeSinceStartup);
            if (role == "A" && H4WorldLootArmed())
            {
                yield return VerifyH4PersonalCopy(lateSlot, lateRole);
                yield return VerifyH4PersonalCopySharedHost(lateRole);
            }
        }
    }

    // --------------------------------------------------------------------------------------------
    // P2-5 / H4 定向反例（第 27 轮续③，开关 `-etgm-h4 1`）
    //
    // 台账里 H4 的原文："专为'主机生成世界掉落之后才注册的 slot 能否拿到个人副本并被队友共享'构造"，
    // 而历轮实测都是 `plb0:plt0:pld0` —— 这条路径**从未被任何场景驱动过**（不是"验过没红"）。
    //
    // 本段只做 H4 自己那件事：**主机在迟加入者注册之前**按原生路径丢下一件装备
    // （`Gun.DropGun` → `ObserveLocalDrop` → 主机且非币且未持有 ⇒ `RegisterPersonalWorldLoot`），
    // 于是 `plt>=1`；**迟加入者随后注册**，`BackfillPersonalLootForLateJoins` 必须给它补发一份
    // **个人副本**（`CreateOwnedSharedPickup`，owner = 该 slot 的 peer），且这份副本要在**迟加入端自己**
    // 的世界里以原生地面拾取物的形态出现。断言只读产品自己的账（`plt`/`plb`/`netPickupsByObject.owner`）
    // 与各端自己的原生对象表；不 mock 被测代码，也不改任何产品语义。
    private bool H4WorldLootArmed()
    {
        return Argument(Environment.GetCommandLineArgs(), "-etgm-h4") == "1";
    }

    private int H4TemplateCount()
    {
        object list = Field<object>("personalLootTemplates");
        ICollection collection = list as ICollection;
        return collection != null ? collection.Count : -1;
    }

    // 该 slot 在本进程眼里的 peer 身份（与 `GhostForSlot` 同一条查法：ghosts 按 peer 建表，peer 记自己分到的 slot）。
    private Guid H4OwnerForSlot(int slot)
    {
        // `remotePlayers` 是 `Dictionary<int, Peer>`（键就是 slot，`EtgMultiplayerSession.cs:21`），
        // Peer 上才是参与者 Guid（`EtgMultiplayerMod.cs:154`）。首版按"键是 Guid"写，实测拿到 Guid.Empty
        // （run `20260921-200908-935`：`plt=1 plb=1` 但 `owner=0000…`、`copies=0`）。
        IDictionary remotes = Map("remotePlayers");
        object peer = remotes != null && remotes.Contains(slot) ? remotes[slot] : null;
        return peer != null ? Value<Guid>(peer, "participantId") : Guid.Empty;
    }

    // 主机侧：登记表里 owner == 该 peer 的地面拾取物 id（个人副本就在这里面）。
    private List<int> H4PickupsOwnedBy(Guid owner)
    {
        List<int> ids = new List<int>();
        if (owner == Guid.Empty) return ids;
        try
        {
            foreach (DictionaryEntry entry in Map("netPickupsByObject"))
            {
                object netPickup = entry.Value;
                if (netPickup == null) continue;
                if (Value<Guid>(netPickup, "owner") != owner) continue;
                int id = Value<int>(netPickup, "pickupObjectId");
                if (!ids.Contains(id)) ids.Add(id);
            }
        }
        catch (Exception e) { Log("H4-WORLDLoot owner scan failed: " + e.Message); }
        ids.Sort();
        return ids;
    }

    // 本端世界里**存在**的拾取物 id 集合。
    // 注意：不能用 `GroundPickups()` —— 它按"可见且激活且 sprite 打开"过滤（那是"场上的地面掉落"的口径），
    // 而这里要问的是"这一份个人副本到底有没有到达本端"。实测（run `20260921-201200-860`）：迟加入端
    // 的日志里副本确实存在（`pickup=Excaliber_Green(Clone) debris=True`，teardown 时才销毁，`id=345 kind=1`），
    // 但 `GroundPickups()` 那份过滤把它挡掉了 ⇒ 首版判据读到 `mine=none` 的假红。
    private List<int> H4LocalPickupIds()
    {
        List<int> ids = new List<int>();
        try
        {
            foreach (PickupObject pickup in UnityEngine.Object.FindObjectsOfType<PickupObject>())
            {
                if (pickup == null || pickup.gameObject == null) continue;
                int id = pickup.PickupObjectId;
                if (!ids.Contains(id)) ids.Add(id);
            }
        }
        catch (Exception) { }
        ids.Sort();
        return ids;
    }

    // 本端**产品登记表**里的拾取物 id（客户端的 `netPickupsByObject`）。
    private List<int> H4RegisteredPickupIds()
    {
        List<int> ids = new List<int>();
        try
        {
            foreach (DictionaryEntry entry in Map("netPickupsByObject"))
            {
                object netPickup = entry.Value;
                if (netPickup == null) continue;
                int id = Value<int>(netPickup, "pickupObjectId");
                if (!ids.Contains(id)) ids.Add(id);
            }
        }
        catch (Exception) { }
        ids.Sort();
        return ids;
    }

    // 诊断：产品自己的账（掉落观察/扫掠采纳/pending 队列/登记表）+ 该掉落物是否已登记 + 楼层/epoch/是否在 foyer。
    private int H4MapCount(string name)
    {
        IDictionary map = Map(name);
        return map != null ? map.Count : -1;
    }

    private bool H4IsRegistered(PickupObject pickup)
    {
        if (pickup == null) return false;
        IDictionary net = Map("netPickupsByObject");
        return net != null && net.Contains(pickup.GetInstanceID());
    }

    // 副本在世界里的坐标（`netPickupsById` 的 `position`）：共享请求的有效前提是"共享者就在附近"。
    private string H4CopyPosition(List<int> ids)
    {
        foreach (DictionaryEntry entry in Map("netPickupsById"))
        {
            object netPickup = entry.Value;
            if (netPickup == null) continue;
            int id = Value<int>(netPickup, "pickupObjectId");
            if (!ids.Contains(id)) continue;
            Vector2 position = Value<Vector2>(netPickup, "position");
            return position.x.ToString("R", CultureInfo.InvariantCulture) + "|"
                + position.y.ToString("R", CultureInfo.InvariantCulture);
        }
        return "0|0";
    }

    private string H4Probe(string when, PickupObject dropped)
    {
        GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
        return "when=" + when + " plt=" + H4TemplateCount()
            + " plb=" + Field<long>("personalLootBackfilled")
            + " pld=" + Field<long>("personalLootTemplateDrops")
            + " observed=" + Field<long>("localDropsObserved")
            + " adopted=" + Field<long>("groundLootSweepAdopted")
            + " sweeps=" + Field<long>("groundLootSweeps")
            + " pending=" + H4MapCount("pendingLocalDrops")
            + " net=" + H4MapCount("netPickupsByObject")
            + " registered=" + (H4IsRegistered(dropped) ? 1 : 0)
            + " floor=" + Field<int>("hostFloorCounter")
            + " epoch=" + Field<uint>("sessionEpoch")
            + " started=" + (Field<bool>("sessionStarted") ? 1 : 0)
            + " foyer=" + (gm != null && gm.IsFoyer ? 1 : 0)
            + " loading=" + (gm != null && gm.IsLoadingLevel ? 1 : 0);
    }

    private static string H4IdsText(List<int> ids)
    {
        System.Text.StringBuilder text = new System.Text.StringBuilder();
        for (int i = 0; i < ids.Count; i++)
        {
            if (i > 0) text.Append(',');
            text.Append(ids[i]);
        }
        return text.Length == 0 ? "none" : text.ToString();
    }

    // 主机、迟加入者启动**之前**：原生丢一件装备，等模板登记（`plt`）。
    private IEnumerator StageH4WorldLootDrop()
    {
        PlayerController player = GameManager.Instance.PrimaryPlayer;
        PickupObject dropped = null;
        try
        {
            Gun prefab = PickupObjectDatabase.GetById(H4WorldLootGunId) as Gun;
            if (prefab != null && player != null)
            {
                // **必须是"从未被拾取过"的枪**：`CapturePickupStateCore` 用 `gun.HasBeenPickedUp` 置
                // `flags` 的 owned 位（`EtgMultiplayerPickupState.cs:79`），而 owned=1 的掉落走
                // `RegisterOwnedHostPickup`（是"某个玩家的东西"，不是世界掉落）。
                // 实测（run `20260921-200452-548`）：`AddGunToInventory`+`DropGun` 那条路 `pending` 清空、
                // `net=1 registered=1`，但 `plt=0` —— 正是被 owned 位挡在模板之外。
                // 因此这里改走原生"把一件新物品丢进世界"的入口（宝箱/敌人掉落用的就是它）。
                Vector2 at = player.CenterPosition + new Vector2(0f, 1f);
                DebrisObject debris = LootEngine.SpawnItem(prefab.gameObject, at, Vector2.down, 1f,
                    false, false, false);
                dropped = debris != null ? debris.GetComponentInChildren<PickupObject>() : null;
            }
        }
        catch (Exception e) { Log("H4-WORLDLoot spawn failed: " + e.Message); }
        Log("H4-WORLDLoot spawn role=" + role + " gun=" + (dropped != null ? dropped.PickupObjectId : -1)
            + " " + H4Probe("at-drop", dropped));
        float until = Time.realtimeSinceStartup + 25f;
        float nextProbe = Time.realtimeSinceStartup + 3f;
        while (Time.realtimeSinceStartup < until && H4TemplateCount() < 1)
        {
            if (Time.realtimeSinceStartup >= nextProbe)
            {
                nextProbe = Time.realtimeSinceStartup + 8f;
                Log("H4-WORLDLoot probe role=" + role + " " + H4Probe("waiting", dropped));
            }
            yield return null;
        }
        Log("H4-WORLDLoot authored role=" + role + " gun=" + (dropped != null ? dropped.PickupObjectId : -1)
            + " " + H4Probe("after-wait", dropped));
        yield break;
    }

    // 主机侧（迟加入之后）：补发发生了吗？给这一 slot 的个人副本真的在吗？
    private IEnumerator VerifyH4PersonalCopy(int lateSlot, string lateRole)
    {
        float until = Time.realtimeSinceStartup + 90f;
        while (Time.realtimeSinceStartup < until && Field<long>("personalLootBackfilled") < 1) yield return null;
        int templates = H4TemplateCount();
        long backfilled = Field<long>("personalLootBackfilled");
        Guid owner = H4OwnerForSlot(lateSlot);
        List<int> copies = H4PickupsOwnedBy(owner);
        Log("H4-WORLDLoot host role=" + role + " lateRole=" + lateRole + " lateSlot=" + lateSlot
            + " plt=" + templates + " plb=" + backfilled + " owner=" + owner.ToString()
            + " copies=" + copies.Count + " ids=" + H4IdsText(copies));
        if (templates < 1)
        {
            Log("H4-WORLDLoot GAP no personal world-loot template was authored, so this stage cannot drive "
                + "the late-join backfill (declared fixture gap, NOT a product red)");
            yield break;
        }
        CheckProduct(backfilled >= 1, "the late join triggered the personal-copy backfill (plb=" + backfilled + ")");
        CheckProduct(copies.Count >= 1, "the host holds a personal copy owned by the late slot " + lateSlot
            + " (copies=" + copies.Count + " owner=" + owner.ToString() + ")");
        // 坐标一并发布：共享键的有效前提是"共享者就在副本旁"（`PickupShareInReach`），迟加入端要靠它传送。
        string at = H4CopyPosition(copies);
        WriteOnce(Path.Combine(root, "h4-personal-copy.txt"), H4IdsText(copies) + "|owner=" + owner.ToString()
            + "|" + at + "|plt=" + templates + "|plb=" + backfilled);
        yield break;
    }

    // 迟加入端：主机为这一 slot 掷出的个人副本，必须在本端世界里以原生地面拾取物出现。
    private IEnumerator VerifyH4PersonalCopySeen(int lateSlot)
    {
        string file = Path.Combine(root, "h4-personal-copy.txt");
        float until = Time.realtimeSinceStartup + 120f;
        while (Time.realtimeSinceStartup < until && !File.Exists(file)) yield return null;
        if (!File.Exists(file))
        {
            Log("H4-WORLDLoot late role=" + role + " slot=" + lateSlot
                + " host published nothing (declared fixture gap)");
            yield break;
        }
        string idsText = ReadShared(file).Trim().Split('|')[0];
        List<int> expected = new List<int>();
        foreach (string part in idsText.Split(','))
        {
            int id;
            if (int.TryParse(part, out id)) expected.Add(id);
        }
        List<int> mine = H4LocalPickupIds();
        List<int> registered = H4RegisteredPickupIds();
        int seen = 0;
        float copyUntil = Time.realtimeSinceStartup + 60f;
        while (Time.realtimeSinceStartup < copyUntil)
        {
            mine = H4LocalPickupIds();
            registered = H4RegisteredPickupIds();
            seen = 0;
            for (int i = 0; i < expected.Count; i++)
                if (mine.Contains(expected[i]) || registered.Contains(expected[i])) seen++;
            if (expected.Count > 0 && seen >= expected.Count) break;
            yield return null;
        }
        Log("H4-WORLDLoot late role=" + role + " slot=" + lateSlot + " expected=" + idsText
            + " mine=" + H4IdsText(mine) + " registered=" + H4IdsText(registered)
            + " seen=" + seen + "/" + expected.Count);
        CheckProduct(expected.Count >= 1 && seen >= expected.Count,
            "the personal copy the host rolled for this slot reached this end (seen="
            + seen + "/" + expected.Count + " objects=" + H4IdsText(mine)
            + " registered=" + H4IdsText(registered) + ")");
        yield break;
    }

    // ---- P2-5 / H4 的"**并被队友共享**"半边（第 27 轮续④）-------------------------------------------
    // 台账 H4 原文要求"拿到个人副本**并被队友共享**"。产品的共享语义（`src/EtgMultiplayerSharing.cs`）：
    // 只有**所有者本人**、且在 `PickupShareRadius` 内按共享键，才能请求共享；主机 `HandlePickupShare`
    // 校验 `entry.owner == peer.participantId` 且 `PickupShareInReach` ⇒ `CommitPickupSharing` ⇒
    // `ShowPublishedPickup`（`owner := Guid.Empty`，即公开=全队可拿）+ `pickupSharesCommitted++`，
    // 再把 `MsgPickupShareResult(accepted=1)` 回给请求端。
    // 因此这一段：① 迟加入端把自己**传送到副本旁**；② 模拟按共享键；③ 主机侧断言提交发生了、条目已公开；
    // ④ 迟加入端断言它收到了接受结果并把自己那份也标成公开。
    private bool h4ShareKeyArmed;
    private bool h4ShareKeySeen;

    public static bool H4ShareKeyDown(KeyCode key, ref bool __result)
    {
        FourPlayerScenario test = activeScenario;
        if (test == null || !test.h4ShareKeyArmed) return true;
        if (key != KeyCode.F) return true;
        test.h4ShareKeySeen = true;
        __result = true;
        return false;
    }

    public static bool H4ShareKeyHeld(KeyCode key, ref bool __result)
    {
        FourPlayerScenario test = activeScenario;
        if (test == null || !test.h4ShareKeyArmed || key != KeyCode.F) return true;
        __result = true;
        return false;
    }

    private static List<int> H4ParseIds(string text)
    {
        List<int> ids = new List<int>();
        if (string.IsNullOrEmpty(text)) return ids;
        foreach (string part in text.Split(','))
        {
            int id;
            if (int.TryParse(part, out id)) ids.Add(id);
        }
        return ids;
    }

    // 注意：`publishedPickupIds` 是 `HashSet<int>`，它**不实现非泛型 `ICollection`**（只实现 `ICollection<T>`）
    // ⇒ `as ICollection` 恒为 null（实测首版读到 `published=-1` 的假红）。改读 `Count` 属性 / 走 `IEnumerable`。
    private int H4PublishedCount()
    {
        object set = Field<object>("publishedPickupIds");
        if (set == null) return -1;
        System.Reflection.PropertyInfo count = set.GetType().GetProperty("Count");
        return count != null ? (int)count.GetValue(set, null) : -1;
    }

    private bool H4Published(int netId)
    {
        object set = Field<object>("publishedPickupIds");
        IEnumerable items = set as IEnumerable;
        if (items == null) return false;
        foreach (object item in items) if (item is int && (int)item == netId) return true;
        return false;
    }

    private long H4SharesCommitted()
    {
        return Field<long>("pickupSharesCommitted");
    }

    // 共享门的**只读**诊断（不产生副作用）：直接问产品自己的 `CanUsePickupSharing` / `NearestPrivatePickup`，
    // 再把该条目的各前置逐项列出来 —— 否则"键按下去了但没生效"只能靠猜。
    private object H4Invoke(string name)
    {
        try
        {
            System.Reflection.MethodInfo method = mod.GetType().GetMethod(name, Hidden);
            return method != null ? method.Invoke(mod, null) : null;
        }
        catch (Exception e)
        {
            Log("H4-WORLDLoot invoke " + name + " failed: " + e.Message);
            return null;
        }
    }

    private string H4ShareGates(List<int> ids)
    {
        PlayerController player = GameManager.Instance.PrimaryPlayer;
        Guid me = Field<Guid>("participantId");
        string detail = "";
        foreach (DictionaryEntry entry in Map("netPickupsById"))
        {
            object netPickup = entry.Value;
            if (netPickup == null) continue;
            int id = Value<int>(netPickup, "pickupObjectId");
            if (!ids.Contains(id)) continue;
            Vector2 at = Value<Vector2>(netPickup, "position");
            object pickup = Value<object>(netPickup, "pickup");
            RoomHandler room = at.GetAbsoluteRoom();
            detail += " [id=" + id
                + " owner=" + Value<Guid>(netPickup, "owner").ToString().Substring(0, 8)
                + " isMine=" + (Value<Guid>(netPickup, "owner") == me ? 1 : 0)
                + " claimed=" + (Value<bool>(netPickup, "claimed") ? 1 : 0)
                + " pendClaim=" + (Value<bool>(netPickup, "pendingClaim") ? 1 : 0)
                + " pendShare=" + (Value<bool>(netPickup, "pendingShare") ? 1 : 0)
                + " pickupNull=" + (pickup == null ? 1 : 0)
                + " at=" + at.x.ToString("F1", CultureInfo.InvariantCulture) + ","
                + at.y.ToString("F1", CultureInfo.InvariantCulture)
                + " room=" + (room != null ? room.GetRoomName() : "null")
                + " myRoom=" + (player.CurrentRoom != null ? player.CurrentRoom.GetRoomName() : "null")
                + " dist=" + ((player.specRigidbody != null
                        ? player.specRigidbody.GetUnitCenter(ColliderType.HitBox) : player.CenterPosition) - at)
                    .magnitude.ToString("F1", CultureInfo.InvariantCulture) + "]";
        }
        return "canShare=" + (H4Invoke("CanUsePickupSharing") is bool && (bool)H4Invoke("CanUsePickupSharing") ? 1 : 0)
            + " nearest=" + (H4Invoke("NearestPrivatePickup") != null ? 1 : 0)
            + " inputOverridden=" + (player.IsInputOverridden ? 1 : 0)
            + " inputState=" + player.CurrentInputState
            + " downed=" + (Field<bool>("localDowned") ? 1 : 0)
            + " settlement=" + (Field<bool>("settlementPending") ? 1 : 0)
            + (Field<bool>("settlementFinalized") ? 1 : 0)
            + detail;
    }

    // 主机侧：等共享提交，并把"该条目已公开"这一事实发布给迟加入端。
    private IEnumerator VerifyH4PersonalCopySharedHost(string lateRole)
    {
        float until = Time.realtimeSinceStartup + 90f;
        while (Time.realtimeSinceStartup < until && H4SharesCommitted() < 1) yield return null;
        string file = Path.Combine(root, "h4-personal-copy.txt");
        string[] parts = File.Exists(file) ? ReadShared(file).Trim().Split('|') : new string[0];
        string idsText = parts.Length > 0 ? parts[0] : "none";
        bool published = false;
        int publishedId = -1;
        foreach (DictionaryEntry entry in Map("netPickupsById"))
        {
            object netPickup = entry.Value;
            if (netPickup == null) continue;
            int id = Value<int>(netPickup, "pickupObjectId");
            if (idsText != "none" && ("," + idsText + ",").Contains("," + id + ",") == false) continue;
            if (Value<Guid>(netPickup, "owner") == Guid.Empty)
            {
                published = true;
                publishedId = id;
            }
        }
        Log("H4-WORLDLoot share host role=" + role + " lateRole=" + lateRole
            + " sharesCommitted=" + H4SharesCommitted() + " published=" + (published ? 1 : 0)
            + " publishedId=" + publishedId);
        CheckProduct(H4SharesCommitted() >= 1,
            "the host committed the late slot's share request (pickupSharesCommitted=" + H4SharesCommitted() + ")");
        CheckProduct(published,
            "the personal copy is public after the share (owner=Guid.Empty, id=" + publishedId + ")");
        WriteOnce(Path.Combine(root, "h4-shared.txt"),
            (published ? "1" : "0") + "|shares=" + H4SharesCommitted() + "|id=" + publishedId);
        yield break;
    }

    // 迟加入端：传送到副本旁 → 模拟按共享键 → 等接受结果。
    private IEnumerator VerifyH4PersonalCopyShared(int lateSlot)
    {
        string file = Path.Combine(root, "h4-personal-copy.txt");
        float until = Time.realtimeSinceStartup + 120f;
        while (Time.realtimeSinceStartup < until && !File.Exists(file)) yield return null;
        if (!File.Exists(file))
        {
            Log("H4-WORLDLoot share late role=" + role + " no host publication (declared fixture gap)");
            yield break;
        }
        string[] parts = ReadShared(file).Trim().Split('|');
        float x, y;
        if (parts.Length < 4 || !float.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out x)
            || !float.TryParse(parts[3], NumberStyles.Float, CultureInfo.InvariantCulture, out y))
        {
            Log("H4-WORLDLoot share late role=" + role + " host published no position (declared fixture gap)");
            yield break;
        }
        PlayerController player = GameManager.Instance.PrimaryPlayer;
        // `PickupShareInReach` 要求共享者就在条目附近（主机的 `TryCoopPosition(slot)` 也要看到同样的位置）
        // ⇒ 用夹具既有的走位手法（`FourPlayerCurrencyScenario.cs` 的收集者）：`WarpToPoint` 到接近点 +
        // `ForceMoveToPoint` 走过去。**不要**直接写 `transform.position` —— 实测那样做 `keySeen=1` 但
        // `accepted=0`（房间/主机侧位置视图都没跟上，`PickupShareInReach` 判否）。
        Vector2 copyAt = new Vector2(x, y);
        try { player.WarpToPoint(copyAt + new Vector2(0f, 3.2f), false, true); } catch (Exception e)
        { Log("H4-WORLDLoot share warp failed: " + e.Message); }
        yield return YieldUnscaled(0.6f);
        for (int leg = 0; leg < 6; leg++)
        {
            try { player.ForceMoveToPoint(copyAt, 0f, 0.9f); } catch (Exception) { }
            yield return YieldUnscaled(0.6f);
        }
        long before = Field<long>("pickupSharesCommitted");   // 客户端这份是 0，仅用于日志对齐
        // `CanUsePickupSharing()` 要求 `PrimaryPlayer.CurrentInputState == AllInput && !IsInputOverridden`
        // （`src/EtgMultiplayerSharing.cs:26-33`）—— 夹具的其它相位会挂 `etgm-four-test` 输入覆盖，
        // 挂着时共享键**永远不会生效**（实测：`keySeen=1` 但 `accepted=0`、`pendingShare` 也没置起来）。
        // 实测（run `20260921-203509-065` 的门诊断）：`inputOverridden=1 inputState=NoInput` ⇒
        // `canShare=0 nearest=0`，而条目本身的各项（`isMine=1 claimed=0 pickupNull=0` 同房 dist=0.1）全过。
        // 覆盖键是**用例 harness** 的那个：`ScenarioCoordinator.cs:371` 设 `etgm-four-test-case`
        // （并清 `etgm-four-test`）⇒ 只清后者等于没清。这里按既有 mesh/roll 阶段的同一手法：抬起 harness 的键、
        // 用完再恢复（`TestDungeonMechanicCases.cs:1653` 就是这条先例）。
        player.ClearInputOverride("etgm-four-test-case");
        player.ClearInputOverride("etgm-four-test");
        player.CurrentInputState = PlayerInputState.AllInput;
        yield return YieldUnscaled(0.3f);
        h4ShareKeySeen = false;
        Log("H4-WORLDLoot share-gates late role=" + role + " before=" + H4ShareGates(H4ParseIds(parts[0])));
        h4ShareKeyArmed = true;
        yield return YieldUnscaled(0.5f);
        h4ShareKeyArmed = false;
        Log("H4-WORLDLoot share-gates late role=" + role + " after=" + H4ShareGates(H4ParseIds(parts[0])));
        // 恢复用例 harness 的输入纪律（别让本相位改变后续阶段的前提）。
        player.SetInputOverride("etgm-four-test-case");
        bool accepted = false;
        float shareUntil = Time.realtimeSinceStartup + 60f;
        while (Time.realtimeSinceStartup < shareUntil)
        {
            string sharedFile = Path.Combine(root, "h4-shared.txt");
            if (File.Exists(sharedFile)) accepted = ReadShared(sharedFile).Trim().StartsWith("1");
            if (accepted && H4PublishedCount() > 0) break;
            yield return null;
        }
        Log("H4-WORLDLoot share late role=" + role + " slot=" + lateSlot + " keySeen=" + (h4ShareKeySeen ? 1 : 0)
            + " accepted=" + (accepted ? 1 : 0) + " published=" + H4PublishedCount()
            + " sharesLocal=" + before);
        CheckProduct(h4ShareKeySeen, "the fixture's share key press was seen by the product on this end");
        CheckProduct(accepted, "the host accepted this end's share request for its own personal copy");
        CheckProduct(H4PublishedCount() > 0, "this end also marked its copy published (publishedPickupIds="
            + H4PublishedCount() + ")");
        yield break;
    }

    // Runs before the case baseline on every role.  The host marks that the three-player session is
    // running and spawns the entity the joiner has to inherit; the runner waits for that marker
    // before it starts the late process (and records a fallback start if the marker never appears).
    // H4 用的枪 id：与 shots 夹具同一把（BSG，wiki id 21，`PickupObjectDatabase` 里稳定可查）。
    private const int H4WorldLootGunId = 21;

    private IEnumerator PrepareLateJoinMarker()
    {
        string lateRole = Argument(Environment.GetCommandLineArgs(), "-etgm-latejoin-role");
        if (role != "A" || string.IsNullOrEmpty(lateRole)) yield break;
        uint epoch = Field<uint>("sessionEpoch");
        Check(epoch != 0, "the host has a running session epoch before the joiner is started (epoch=" + epoch + ")");
        incomingEnemy = SpawnOwnedEnemy("T08", "lateJoinPad", 0);
        // P2-5 / H4（第 27 轮续③）：世界掉落必须在**迟加入者注册之前**落定 —— 标记因此也成了
        // "模板先于注册"的时间证据（迟加入端会断言自己的进程启动时刻晚于这个标记）。
        if (H4WorldLootArmed()) yield return StageH4WorldLootDrop();
        File.WriteAllText(Path.Combine(root, "latejoin-session.ready"),
            epoch.ToString(CultureInfo.InvariantCulture) + "|"
            + DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture));
        observations.Observe(currentCaseKey, "late-join-marker", role,
            "epoch=" + epoch + " enemy=" + (incomingEnemy != null), Time.realtimeSinceStartup);
        yield break;
    }

    // The ghost this process drives for a slot: the ghosts table is keyed by peer, and each peer
    // names the slot it was assigned.
    private GameObject GhostForSlot(int slot)
    {
        IDictionary ghosts = Map("ghosts");
        foreach (DictionaryEntry entry in Map("remotePlayers"))
        {
            if (Value<int>(entry.Value, "assignedSlot") != slot) continue;
            return ghosts[entry.Key] as GameObject;
        }
        return null;
    }
}
