from pathlib import Path
import re


ROOT = Path(__file__).resolve().parents[1]
FILES = {
    name: (ROOT / "src" / f"EtgMultiplayer{name}.cs").read_text(encoding="utf-8-sig")
    for name in ("GhostForm", "Lifecycle", "Vitals", "RecoveryCompletion", "Mod", "Protocol", "GhostExploration", "RoomAdmission")
}


def method(source, name):
    found = re.search(r"(?ms)^        (?:public|private) [^\n]*\b" + name + r"\([^{}]*?\)[^{}]*\{.*?^        \}", source)
    assert found, f"method missing: {name}"
    return found.group()


def entry_contract(files):
    source = files["Lifecycle"]
    entry = method(source, "ApplyCoopDowningNative")
    assert "player.IsGhost = true;" in entry
    assert "player.ClearInputOverride(CoopDownInput);" in entry
    assert "player.specRigidbody.CollideWithTileMap = true;" in entry
    assert "player.specRigidbody.CollideWithOthers = true;" in entry
    assert "MovementRestrictor += RestrictGhostMovement;" in entry
    assert "CollisionLayer.EnemyHitBox, CollisionLayer.EnemyCollider" in entry
    assert "SetImmobile(false, CoopDownInput)" in entry
    assert "player.CurrentInputState = PlayerInputState.AllInput;" in entry
    assert "player.CurrentGun.CeaseAttack(false);" in entry
    assert entry.index("player.CurrentGun.CeaseAttack(false);") < entry.index("player.IsGhost = true;")
    assert "SpriteOutlineManager.AddOutlineToSprite" in entry
    assert "player.sprite.renderer.enabled = true;" in entry
    assert 'SetLayerRecursively(LayerMask.NameToLayer("FG_Reflection"))' in entry
    assert "SpriteOutlineManager.ToggleOutlineRenderers(player.sprite, true);" in entry
    for forbidden in ("BecomeGhost(", 'Play("death_coop")', "RemoveOutlineFromSprite", "ForceSetCurrentHealth", "FullHeal"):
        assert forbidden not in entry, forbidden
    local = method(source, "ApplyLocalDowning")
    assert local.index("RecoverCoopPitFall(player);") < local.index("localDownAnchor =")
    assert "healthHaver.IsDead" in local
    assert "!player.IsGhost" in files["RoomAdmission"]
    assert "specRigidbody.Velocity = Vector2.zero" not in method(source, "TickCoopLifecycle")


def speed_contract(files):
    ghost = files["GhostForm"]
    capture = method(ghost, "GhostDownSpeedPrefix")
    for needle in ("player.stats.MovementSpeed", "player.IsInCombat", "IncreaseSpeedOutOfCombat", "enemy.IsMimicEnemy",
                   "< 40f", "Vector2.right * speed", "modifiers(ref voluntary, ref involuntary)",
                   "plugin.localGhostSpeed = voluntary.magnitude * GhostMovementMultiplier;"):
        assert needle in capture, needle
    assert "player.specRigidbody.Velocity" not in capture
    assert "GhostMovementModifiersField.GetValue(player)" in capture
    assert "MovementSpeed =" not in ghost
    assert "GhostMovementMultiplier = 1.5f;" in ghost
    hooks = method(files["Lifecycle"], "InstallLifecycleHooks")
    assert 'typeof(HealthHaver), "Die"' in hooks and '"GhostDownSpeedPrefix"' in hooks
    movement = method(ghost, "GhostMovementPrefix")
    assert "!IsNetworkGhost(player)) return true;" in movement
    assert "GhostCommandedDirectionField.GetValue(player) * Instance.localGhostSpeed" in movement
    assert "return false;" in movement
    observed = method(files["Lifecycle"], "ObserveCoopVitals")
    assert observed.count("life.ghostSpeed = ghostSpeed;") == 2
    assert "if (deaths > life.deaths)" in observed
    assert "down && deaths > life.revivedDeaths && !life.downed" in observed
    assert "localGhostSpeed = life.ghostSpeed;" in files["RecoveryCompletion"]
    assert "localGhostSpeed = completion.lifeBefore.ghostSpeed;" in files["RecoveryCompletion"]
    accepted = method(files["Vitals"], "AcceptPlayerVitals")
    assert "TryCoopPosition(slot, out position)" in accepted
    assert "CoopRevivalKind.HeroSacrifice" in accepted
    assert "ApplyHeroSacrificePause();" in accepted


def native_branch_contract(files):
    ghost = files["GhostForm"]
    hooks = method(files["Lifecycle"], "InstallLifecycleHooks")
    for name in ("GetBaseAnimationName", "HandleFlipping", "LateUpdate", "ChangeFlatColorOverride", "ChangeSpecialShaderFlag"):
        assert f'typeof(PlayerController), "{name}"' in hooks
    assert 'typeof(PlayerSpaceshipController), "Die"' in hooks
    assert 'typeof(PlayerSpaceshipController), "FireProjectiles"' in hooks
    assert "return !IsNetworkGhost(__instance);" in method(ghost, "GhostShipFirePrefix")
    assert "return player.IsGhost && !IsNetworkGhost(player);" in method(ghost, "GhostAnimationIsGhost")
    assert "actor.IsFlying &&" in method(ghost, "GhostAnimationIsFlying")
    camera = method(ghost, "GhostCameraManualControl")
    assert "camera.ManualControl || IsNetworkGhost(GameManager.Instance.PrimaryPlayer)" in camera
    assert "WarpToPoint" not in ghost and "ManualControl =" not in ghost
    transpiler = method(ghost, "GhostAnimationTranspiler")
    assert "new CodeInstruction(instruction)" in transpiler
    assert "OpCodes.Ldfld" in transpiler and "GhostAnimationIsFlying" in transpiler
    assert '"ManualControl"' in method(ghost, "GhostCameraTranspiler")
    assert '"<PitRespawn>c__Iterator13"' in hooks
    pit = method(ghost, "GhostPitRespawnTranspiler")
    assert 'called.DeclaringType != typeof(HealthHaver) || called.Name != "ApplyDamage"' in pit
    assert '"$this"' in pit and '"IsNetworkGhost"' in pit
    assert '"$PC"' in pit and "OpCodes.Ldc_I4_M1" in pit
    assert "OpCodes.Ldc_I4_0" in pit and "OpCodes.Ret" in pit
    assert "resume.labels.Add(continuation)" in pit


def exit_contract(files):
    restored = method(files["Lifecycle"], "RestoreCoopPlayerNative")
    for needle in ("player.IsGhost = false;", "RemoveCollisionLayerIgnoreOverride", "ghostSavedChargedColor",
                   "ghostSavedUnchargedColor", 'player.ToggleHandRenderers(true, "ghostliness");',
                   "player.OnOverrideColorsChanged();", "ClearGhostExploration(player);", "RecoverCoopPitFall(player);",
                   "RestoreCoopStatusLayer(player);", "Mathf.Max(2f", "Mathf.Min(1f", "TriggerInvulnerabilityPeriod(2f)"):
        assert needle in restored, needle
    assert restored.index("player.IsGhost = false;") < restored.index("player.ChangeFlatColorOverride(")
    assert "CoopResurrectInternal" not in restored and "FullHeal" not in restored and "ForceBlank" not in restored
    recovered = files["RecoveryCompletion"]
    assert "gun = player.inventory.CurrentGun, secondGun = player.inventory.CurrentSecondaryGun" in recovered
    assert "RecoveryCompletionObjectCurrent(player.inventory.CurrentGun, completion.gun)" in recovered
    assert "RecoveryCompletionObjectCurrent(player.inventory.CurrentSecondaryGun, completion.secondGun)" in recovered
    assert "left.ghostSpeed.Equals(right.ghostSpeed)" in recovered


def wire_contract(files):
    report = method(files["Vitals"], "BuildVitalsReportPacket")
    assert "new byte[20 + VitalsRecordSize]" in report
    assert "BitConverter.GetBytes(localGhostSpeed), 0, packet, 16 + VitalsRecordSize, 4" in report
    received = method(files["Vitals"], "AcceptVitalsReport")
    assert "!IsFinite(ghostSpeed) || ghostSpeed < 0f" in received
    assert "anchor, ghostSpeed);" in received
    assert "CoopLifeRecordSize = 60;" in files["Lifecycle"]
    assert "BitConverter.GetBytes(life.ghostSpeed), 0, packet, offset + 56, 4" in files["Lifecycle"]
    assert "life.ghostSpeed = BitConverter.ToSingle(packet, offset + 56);" in files["Lifecycle"]
    assert "!IsFinite(life.ghostSpeed) || life.ghostSpeed < 0f" in files["Lifecycle"]
    assert "private const int VitalsCoreSize = 56;" in files["Vitals"]
    assert "private const int VitalsRecordSize = 56 + VitalsEquipBytes;" in files["Vitals"]
    parser = method(files["Lifecycle"], "HandleCoopLife")
    assert "packet[offset + 51] > 5" in parser
    assert "SetCoopChestMode(packet[5] == 1 && chestFloor == myFloor)" in parser
    assert "public const byte Revision = 255;" in files["Protocol"]
    compatibility = re.search(r"public const int CompatibilityRevision = (\d+);", files["Protocol"])
    version = re.search(r'public const string PluginVersion = "0\.(\d+)\.\d+";', files["Mod"])
    assert compatibility and version and int(compatibility[1]) >= 265
    assert version[1] == compatibility[1]


CHECKS = (entry_contract, speed_contract, native_branch_contract, exit_contract, wire_contract)
MUTATIONS = (
    (entry_contract, "Lifecycle", "player.IsGhost = true;", "player.IsGhost = false;"),
    (entry_contract, "Lifecycle", "SetImmobile(false, CoopDownInput)", "SetImmobile(true, CoopDownInput)"),
    (entry_contract, "Lifecycle", "player.specRigidbody.CollideWithTileMap = true;", "player.specRigidbody.CollideWithTileMap = false;"),
    (speed_contract, "GhostForm", "voluntary.magnitude * GhostMovementMultiplier", "player.specRigidbody.Velocity.magnitude"),
    (speed_contract, "RecoveryCompletion", "localGhostSpeed = life.ghostSpeed;", "localGhostSpeed = 0f;"),
    (native_branch_contract, "GhostForm", "camera.ManualControl || IsNetworkGhost(GameManager.Instance.PrimaryPlayer)", "camera.ManualControl"),
    (native_branch_contract, "GhostForm", "return !IsNetworkGhost(__instance);", "return true;"),
    (native_branch_contract, "GhostForm", "yield return new CodeInstruction(OpCodes.Ret);", ""),
    (exit_contract, "RecoveryCompletion", "RecoveryCompletionObjectCurrent(player.inventory.CurrentGun, completion.gun)",
     "RecoveryCompletionObjectCurrent(player.CurrentGun, completion.gun)"),
    (wire_contract, "Vitals", "new byte[20 + VitalsRecordSize]", "new byte[16 + VitalsRecordSize]"),
)


def main():
    for check in CHECKS:
        check(FILES)
    for check, name, before, after in MUTATIONS:
        assert before in FILES[name], f"mutation target absent: {before}"
        changed = dict(FILES)
        changed[name] = changed[name].replace(before, after)
        try:
            check(changed)
        except AssertionError:
            continue
        raise AssertionError(f"negative control not rejected: {check.__name__}")
    print(f"PASS ghost form source contracts={len(CHECKS)}; negative controls={len(MUTATIONS)}; no native execution")


if __name__ == "__main__":
    main()
