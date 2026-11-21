from pathlib import Path
import re


ROOT = Path(__file__).resolve().parents[1]
FILES = {
    name: (ROOT / "src" / f"EtgMultiplayer{name}.cs").read_text(encoding="utf-8-sig")
    for name in ("GhostShots", "GhostDamage", "GhostShotWire", "Lifecycle", "Combat", "Mod", "World")
}


def method(source, name):
    found = re.search(r"(?ms)^        (?:public|private) [^\n]*\b" + name + r"\([^{}]*?\)[^{}]*\{.*?^        \}", source)
    assert found, f"method missing: {name}"
    return found.group()


def input_contract(files):
    source = files["GhostShots"]
    tick = method(source, "TickGhostShots")
    for needle in ("localDowned && player.IsGhost && player.AcceptingNonMotionInput", "!manager.IsPaused",
                   "!CheckpointLocalBlocked", "!BackgroundInputGuardActive()", "if (player.SuppressThisClick)",
                   "input.GetButtonUp(GungeonActions.GungeonActionType.Shoot)",
                   "input.ConsumeButtonUp(GungeonActions.GungeonActionType.Shoot)",
                   "if (!input.ActiveActions.ShootAction.IsPressed) player.SuppressThisClick = false;",
                   "input.ConsumeButtonDown(GungeonActions.GungeonActionType.Shoot)",
                   "else if (ghostShotTime >= nextLocalGhostShotAt\n"
                   "                    && (input.GetButtonDown(GungeonActions.GungeonActionType.Shoot)\n"
                   "                        || input.GetButton(GungeonActions.GungeonActionType.Shoot)))",
                   "GhostShotAimMethod.Invoke(player, null)", "Episode = localVitals.deaths",
                   "RequestSequence = ++localGhostShotSequence", "if (IsClient) SendWorldPacket",
                   "else AcceptGhostShotIntent(0, intent)", "ghostShotTime += gameDelta",
                   "ghostShotTime + GhostShotInterval"):
        assert needle in tick, needle
    assert tick.index("input.GetButtonUp(") < tick.index("else if (ghostShotTime >= nextLocalGhostShotAt")
    assert tick.count("GhostShotIntent intent = new GhostShotIntent") == 1
    accepted = method(source, "AcceptGhostShotIntent")
    for needle in ("!hosting || IsClient", "!life.downed", "life.identity != ParticipantForSlot(slot)",
                   "life.deaths != intent.Episode", "TryCoopPosition(slot, out position)",
                   "!SourceTickCodec.IsNewer(intent.RequestSequence, emitter.requestSequence)",
                   "emitter.requestSequence = intent.RequestSequence;",
                   "Id = ++nextGhostShotId", "CreateGhostShotView(shot, true)"):
        assert needle in accepted, needle
    assert "nextShotAt" not in accepted
    assert "AcceptGhostShotIntent(connection.assignedSlot, GhostShotWire.ReadIntent(packet));" in files["World"]
    assert "GhostShotInterval = 0.2f;" in source
    assert "GhostShotSpeed = 18f;" in source
    assert "GhostShotDamage = 0.1f;" in source


def physical_visual_contract(files):
    source = files["GhostShots"]
    create = method(source, "CreateGhostShotView")
    assert "GhostShotGunId = 197;" in source
    assert "GhostShotLifetime = GhostShotWire.MaxAge;" in source
    assert "GhostShotScale = 0.7f;" in source and "GhostShotAlpha = 0.7f;" in source
    assert "if (physical) shot.view = UnityEngine.Object.Instantiate(prefab.gameObject, position, rotation);" in create
    assert "tk2dBaseSprite sourceSprite = prefab.GetComponentInChildren<tk2dBaseSprite>(true);" in create
    assert "UnityEngine.Object.Instantiate(sourceSprite.gameObject)" in create
    assert "prefab.sprite" not in create
    assert "spriteView.transform.SetParent(shot.view.transform, false);" in create
    assert "shot.view.transform.localScale = prefab.transform.localScale;" in create
    assert 'shot.material.SetColor("_FlatColor", GhostFormColor);' in create
    assert "new Color(1f, 1f, 1f, GhostShotAlpha)" in create
    assert create.index("if (physical)\n") < create.index("native.enabled = false;")
    assert "UnityEngine.Object.DestroyImmediate(native);" in create
    for needle in ("shot.body.OnPreRigidbodyCollision = delegate", "shot.body.OnPreTileCollision = null;",
                   "shot.body.OnRigidbodyCollision = null;", "shot.body.OnTileCollision = null;",
                   "shot.body.OnCollision = GhostShotCollision;", "shot.body.OnTriggerCollision = delegate",
                   "shot.body.CollideWithTileMap = true;", "shot.body.CollideWithOthers = true;",
                   "shot.body.Reinitialize();", "shot.body.UpdateCollidersOnScale = true;", "CollisionLayer.PlayerHitBox",
                   'shot.sprite.transform.Find("light").gameObject'):
        assert needle in create, needle
    assert "!other.aiActor.IsNormalEnemy || other.aiActor.CompanionOwner != null" in create
    assert "PhysicsEngine.SkipCollision = true;" in create
    assert create.index('shot.sprite.transform.Find("light")') < create.index("if (physical)\n")
    assert "CreateGhostShotView(shot, false);" in method(source, "HandleGhostShotState")
    for forbidden in (".Owner =", "baseData.", "PostProcessProjectile", "HandleDamage(", "DieInAir(",
                      "SpawnManager.SpawnProjectile", "ApplyKnockback", "Critical", "PierceProjModifier", "Split"):
        assert forbidden not in source, forbidden
    collision = method(source, "GhostShotCollision")
    assert "if (!ghostShotBodies.TryGetValue(collision.MyRigidbody, out shot)) return;" in collision
    assert "collision.MyRigidbody.Position.UnitPosition" in collision
    assert "PhysicsEngine.PixelToUnit(collision.NewPixelsToMove)" in collision
    assert "PhysicsEngine.HaltRemainingMovement = true;" in collision


def final_damage_contract(files):
    collision = method(files["GhostShots"], "GhostShotCollision")
    assert "if (before > 0f && !collision.OtherRigidbody.ReflectProjectiles" in collision
    assert collision.index("if (before > 0f") < collision.index("health.ApplyDamage(")
    assert "!collision.OtherRigidbody.spriteAnimator.QueryInvulnerabilityFrame()" in collision
    assert "health.ApplyDamage(GhostShotDamage, shot.velocity.normalized, GhostDamageSource," in collision
    assert "finally { ghostDamageTarget = null; }" in collision
    gate = method(files["GhostDamage"], "GhostFinalDamageAllowed")
    assert "if (plugin == null || !plugin.IsGhostDamage(health, source)) return true;" in gate
    assert "if (!(currentHealth > damage)) return false;" in gate
    assert "remainingHealth = currentHealth - damage;" in gate
    assert "BraveMathCollege.QuantizeFloat(remainingHealth, health.quantizedIncrement)" in gate
    assert "Mathf.Clamp(remainingHealth, health.minimumHealth, health.GetMaxHealth()) > 0f" in gate
    assert gate.index("currentHealth > damage") < gate.index("QuantizeFloat") < gate.index("Mathf.Clamp")
    transpiler = method(files["GhostDamage"], "GhostFinalDamageTranspiler")
    assert 'AccessTools.Field(typeof(HealthHaver), "NextDamageIgnoresArmor")' in transpiler
    for needle in ("instruction.opcode != OpCodes.Stfld", "OpCodes.Ldarg_1", "OpCodes.Ldarg_3",
                   '"GhostFinalDamageAllowed"', "OpCodes.Brtrue", "OpCodes.Ret", "resume.labels.Add(continuation)"):
        assert needle in transpiler, needle
    hooks = method(files["Lifecycle"], "InstallLifecycleHooks")
    assert 'AccessTools.Method(typeof(HealthHaver), "ApplyDamageDirectional")' in hooks
    assert '"GhostFinalDamageTranspiler"' in hooks
    for forbidden in ("ForceSetCurrentHealth", "FullHeal", "minimumHealth =", "damage = 0"):
        assert forbidden not in files["GhostDamage"] + files["GhostShots"], forbidden


def attribution_contract(files):
    matching = method(files["GhostDamage"], "IsGhostDamage")
    assert "ghostDamageTarget == health && source == GhostDamageSource" in matching
    observed = method(files["Combat"], "BeforeEnemyDamage")
    assert "if (IsGhostDamage(health, source)) return true;" in observed
    assert observed.index("if (IsGhostDamage(health, source)) return true;") < observed.index("TryFindEnemy(")
    hook = method(files["Mod"], "HealthHaverDamageHook")
    assert "if (inst.IsGhostDamage(__instance, sourceName)) return;" in hook
    assert hook.index("inst.IsGhostDamage(") < hook.index("inst.RecordDamageCause(")
    assert "if (observation == null) { Instance.damagePostfixNoState++; return; }" in method(files["Combat"], "NetworkDamagePostfix")
    for forbidden in ("NoteEnemyDeathCredit(", "RecordRoomHit(", "QueueEnemyHit(", "deathParticipant",
                      "applyingHitSlot", "applyingEffectSlot", "EnvironmentAttributionSlot(", "kills++"):
        assert forbidden not in files["GhostShots"] + files["GhostDamage"], forbidden


def lifecycle_contract(files):
    source = files["GhostShots"]
    tick = method(source, "TickGhostShots")
    for needle in ("!CoopSlotConnected(shot.frame.Slot)", "!life.downed", "life.identity != shot.identity",
                   "life.deaths != shot.frame.Episode", "shot.floor != floor", "shot.frame.Age >= GhostShotLifetime",
                   "EndGhostShot(shot, GhostShotWire.Cleared)", "EndGhostShot(shot, GhostShotWire.Expired)"):
        assert needle in tick, needle
    for name in ("PrepareCoopFloorLoad", "ResetCoopSession"):
        assert "ClearGhostShots();" in method(files["Lifecycle"], name), name
    shutdown = re.search(r"if \([^{}]+gameOverRequested[^{}]+\)\s*\{([^{}]+)\}", tick)
    assert shutdown and "ClearGhostShots();" in shutdown[1] and "return;" in shutdown[1]
    assert "ClearGhostShots(IsClient ? mySlot : 0);" in method(files["Lifecycle"], "RestoreCoopPlayerNative")
    assert "ClearGhostShots();" in method(files["Mod"], "ClearGhosts")
    ended = method(source, "EndGhostShot")
    for needle in ("ghostShotBodies.Remove(shot.body)", "shot.body.enabled = false;",
                   "shot.view.SetActive(false);", "UnityEngine.Object.Destroy(shot.material);",
                   "ghostShots.Remove(shot.frame.Id)", "GhostShotWire.BuildEnd(", "SampleSequence = ++ghostShotSampleSequence"):
        assert needle in ended, needle
    state = method(source, "HandleGhostShotState")
    assert "sequence != receivedGhostShotSequence && !SourceTickCodec.IsNewer(sequence, receivedGhostShotSequence)" in state
    assert "!SourceTickCodec.IsNewer(sequence, shot.sampleSequence)" in state
    terminal = method(source, "HandleGhostShotEnd")
    assert "if (SourceTickCodec.IsNewer(terminal.SampleSequence, receivedGhostShotSequence))" in terminal
    assert "if (!ghostShots.TryGetValue(terminal.Id, out shot)) return;" in terminal
    assert "EndGhostShot(shot, terminal.Outcome);" in terminal
    assert "if (!SourceTickCodec.IsNewer(terminal.SampleSequence" not in terminal
    broadcast = method(source, "BroadcastGhostShotState")
    assert "frames.Count == GhostShotWire.MaxStateRecords" in broadcast
    assert "frames.Clear();" in broadcast
    assert not re.search(r"\bnextGhostShotId\s*=\s*0", source)


CHECKS = (input_contract, physical_visual_contract, final_damage_contract, attribution_contract, lifecycle_contract)
MUTATIONS = (
    (input_contract, "GhostShots", "localDowned && player.IsGhost", "localDowned"),
    (input_contract, "GhostShots", "input.GetButtonDown(GungeonActions.GungeonActionType.Shoot)\n"
     "                        || input.GetButton(GungeonActions.GungeonActionType.Shoot)",
     "input.GetButton(GungeonActions.GungeonActionType.Shoot)"),
    (input_contract, "GhostShots", "input.GetButtonDown(GungeonActions.GungeonActionType.Shoot)\n"
     "                        || input.GetButton(GungeonActions.GungeonActionType.Shoot)",
     "input.ActiveActions.ShootAction.IsPressed"),
    (input_contract, "GhostShots", "if (player.SuppressThisClick)", "if (false)"),
    (input_contract, "GhostShots", "input.ConsumeButtonUp(GungeonActions.GungeonActionType.Shoot);", ""),
    (input_contract, "GhostShots", "!SourceTickCodec.IsNewer(intent.RequestSequence, emitter.requestSequence)", "false"),
    (input_contract, "World", "AcceptGhostShotIntent(connection.assignedSlot,", "AcceptGhostShotIntent(packet[5],"),
    (physical_visual_contract, "GhostShots", "GhostShotGunId = 197;", "GhostShotGunId = 674;"),
    (physical_visual_contract, "GhostShots", "prefab.GetComponentInChildren<tk2dBaseSprite>(true)", "prefab.sprite"),
    (physical_visual_contract, "GhostShots", "CreateGhostShotView(shot, false);", "CreateGhostShotView(shot, true);"),
    (physical_visual_contract, "GhostShots", "UnityEngine.Object.DestroyImmediate(native);", ""),
    (physical_visual_contract, "GhostShots", "shot.body.OnCollision = GhostShotCollision;", ""),
    (physical_visual_contract, "GhostShots", "PhysicsEngine.SkipCollision = true;", ""),
    (physical_visual_contract, "GhostShots", 'UnityEngine.Object.DestroyImmediate(shot.sprite.transform.Find("light").gameObject);', ""),
    (final_damage_contract, "GhostShots", "before > 0f && !collision.OtherRigidbody.ReflectProjectiles", "health.IsAlive"),
    (final_damage_contract, "GhostDamage", "currentHealth > damage", "currentHealth > GhostShotDamage"),
    (final_damage_contract, "GhostDamage", "BraveMathCollege.QuantizeFloat(remainingHealth, health.quantizedIncrement)", "remainingHealth"),
    (final_damage_contract, "Lifecycle", '"GhostFinalDamageTranspiler"', '"MissingGate"'),
    (attribution_contract, "Combat", "if (IsGhostDamage(health, source)) return true;", ""),
    (attribution_contract, "Mod", "if (inst.IsGhostDamage(__instance, sourceName)) return;", ""),
    (lifecycle_contract, "GhostShots", "life.deaths != shot.frame.Episode", "false"),
    (lifecycle_contract, "GhostShots", "gameOverRequested || settlementPending", "settlementPending"),
    (lifecycle_contract, "Lifecycle", "ClearGhostShots(IsClient ? mySlot : 0);", ""),
    (lifecycle_contract, "GhostShots", "ghostShotBodies.Remove(shot.body);", ""),
)


if __name__ == "__main__":
    for check in CHECKS:
        check(FILES)
    for check, name, before, after in MUTATIONS:
        assert before in FILES[name], f"mutation target absent: {before}"
        changed = dict(FILES)
        changed[name] = changed[name].replace(before, after, 1)
        try:
            check(changed)
        except AssertionError:
            continue
        raise AssertionError(f"negative control not rejected: {before}")
    print(f"PASS ghost-shots source contracts={len(CHECKS)}; actual-source negative controls={len(MUTATIONS)}; runtime unverified")
