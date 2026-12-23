using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using EtgMultiplayer;
using UnityEngine;

public sealed partial class FourPlayerScenario
{
    private Projectile observedPlayerShot;
    private bool observeVisualFlight;
    private bool lostPlayerShotFlight;
    private bool lostPlayerShotEnd;
    // The lit-pixel count of the most recent projectile region check, so the charged stage can
    // put the number into its per-role row and the runner gate can require it of every process
    // instead of trusting a single in-process Check.
    private int lastPlayerShotLitPixels;
    // BSG: the weapon the user reported as invisible to teammates.  Id 21 is the wiki's Item ID
    // for BSG and the same id the product's own weapon database dump resolves it to
    // (build/four-player/r1-*/A/weapon-db.tsv line 22: `21 BSG Charged 1 1 5`).
    private const int ChargedShotGunId = 21;
    // R8.6 "beam End 丢失": armed by the beam mechanism.  A beam is carried by the mesh channel,
    // so its End is a mesh-ending datagram; the fixture drops the first few and then stops, which
    // is the loss a real link produces (the meshes case already proved the single-loss recovery on
    // its own channel, this one measures it against the held-gun presentation).
    private bool beamMeshEndArmed;
    private int beamMeshEndDropped;

    private void InstallPlayerShotTestHooks()
    {
        string scenario = Argument(Environment.GetCommandLineArgs(), "-etgm-four-scenario");
        // The beam-ending loss is a *dungeon* case (T02-03), so that hook has to exist in dungeon
        // runs too; it is inert unless the beam mechanism arms it, which is why it can share the
        // receive entry with the run's other traffic.
        if (scenario == "dungeon")
        {
            new HarmonyLib.Harmony("com.local.etg.multiplayer.fourtest.beammesh").Patch(
                typeof(EtgMultiplayerPlugin).GetMethod("HandleWorldPacket", Hidden),
                prefix: new HarmonyLib.HarmonyMethod(typeof(FourPlayerScenario).GetMethod("DropBeamMeshEnd")));
            // P2-5 / H4（第 27 轮续④）：共享键是 `Input.GetKeyDown(cfgShareKey)`（默认 `F`），而四开跑批
            // 带 `-etgm-no-desktop-input true` ⇒ 夹具必须自己"按键"。这里装一对**只在 armed 窗口内**生效的
            // 前缀，让产品的 `ReadShareKey(true/false)` 看到一次真实按下（不改产品、不模拟输入设备）。
            if (Argument(Environment.GetCommandLineArgs(), "-etgm-h4") == "1")
            {
                HarmonyLib.Harmony inputHarmony = new HarmonyLib.Harmony("com.local.etg.multiplayer.fourtest.h4share");
                inputHarmony.Patch(HarmonyLib.AccessTools.Method(typeof(UnityEngine.Input), "GetKeyDown",
                        new Type[] { typeof(KeyCode) }),
                    prefix: new HarmonyLib.HarmonyMethod(typeof(FourPlayerScenario).GetMethod("H4ShareKeyDown")));
                inputHarmony.Patch(HarmonyLib.AccessTools.Method(typeof(UnityEngine.Input), "GetKey",
                        new Type[] { typeof(KeyCode) }),
                    prefix: new HarmonyLib.HarmonyMethod(typeof(FourPlayerScenario).GetMethod("H4ShareKeyHeld")));
            }
            return;
        }
        if (scenario != "shots") return;
        // The weapon-coverage stages fire through the native input path (a charged weapon only
        // exists on release, a beam only while the trigger is held), so the shots scenario needs the
        // same one-frame input pulse consumer the meshes scenario installs.
        InstallShotClassHooks();
        new HarmonyLib.Harmony("com.local.etg.multiplayer.fourtest.playershots").Patch(
            typeof(EtgMultiplayerPlugin).GetMethod("HandleWorldPacket", Hidden),
            prefix: new HarmonyLib.HarmonyMethod(typeof(FourPlayerScenario).GetMethod("DropFirstPlayerShot")));
    }

    // Inert until the beam mechanism arms it; then the first three mesh endings are dropped.
    public static bool DropBeamMeshEnd(byte[] data)
    {
        FourPlayerScenario test = activeScenario;
        if (test == null || !test.beamMeshEndArmed) return true;
        if (data[4] == 0x7A && test.beamMeshEndDropped < 3)
        {
            test.beamMeshEndDropped++;
            test.Log("TEST DROP beam mesh ending " + test.beamMeshEndDropped);
            return false;
        }
        return true;
    }

    public static bool DropFirstPlayerShot(byte[] data)
    {
        FourPlayerScenario test = activeScenario;
        if (test == null || test.role == "A") return true;
        if (data[4] == 0x77 && !test.lostPlayerShotFlight)
        { test.lostPlayerShotFlight = true; test.Log("TEST DROP teammate flight"); return false; }
        if (data[4] == 0x78 && !test.lostPlayerShotEnd)
        { test.lostPlayerShotEnd = true; test.Log("TEST DROP teammate ending"); return false; }
        if (test.beamMeshEndArmed && data[4] == 0x7A && test.beamMeshEndDropped < 3)
        {
            test.beamMeshEndDropped++;
            test.Log("TEST DROP beam mesh ending " + test.beamMeshEndDropped);
            return false;
        }
        return true;
    }

    private void ObserveVisualShot(Projectile projectile, float scalar)
    {
        if (!observeVisualFlight) return;
        observedPlayerShot = projectile;
        // This observation flight bypasses room props. Native collision and
        // authoritative damage are exercised again by RunCombatScenario below.
        projectile.specRigidbody.CollideWithTileMap = false;
        projectile.specRigidbody.CollideWithOthers = false;
    }

    // Gun.Attack returns OnCooldown when the barrel line is blocked, and the
    // formation happens to stand next to a wall or pillar on some slots
    // (this is what failed the shots and host-resume roles).  The aim stays
    // to the right - the pixel checks project the shot's own screen position -
    // so instead nudge the player until the barrel is clear.
    private Vector2 ClearBarrelAim(PlayerController player, Gun gun)
    {
        Vector2 aim = player.CenterPosition + Vector2.right * 12f;
        Vector2[] nudges = new Vector2[]
        {
            Vector2.zero, Vector2.up, Vector2.down, Vector2.left, Vector2.right,
            new Vector2(0f, 1.5f), new Vector2(0f, -1.5f), new Vector2(-1.5f, 0f),
        };
        for (int i = 0; i < nudges.Length; i++)
        {
            if (i > 0)
            {
                player.WarpToPoint(player.CenterPosition + nudges[i] * 1.5f, false, true);
                player.specRigidbody.Velocity = Vector2.zero;
            }
            aim = player.CenterPosition + Vector2.right * 12f;
            player.forceAimPoint = aim;
            player.ForceIdleFacePoint(aim - player.CenterPosition, false);
            gun.HandleAimRotation(aim);
            if (!gun.IsGunBlocked()) break;
        }
        return aim;
    }

    private void FireVisualShot()
    {
        PlayerController player = GameManager.Instance.PrimaryPlayer;
        Gun gun = player.CurrentGun;
        ProjectileData data = new ProjectileData();
        data.SetAll(gun.DefaultModule.projectiles[0].baseData);
        data.speed = 3f; data.range = 40f;
        Vector2 aim = ClearBarrelAim(player, gun);
        gun.DefaultModule.angleVariance = 0f;
        gun.ClearCooldowns(); gun.ClearReloadData();
        observedPlayerShot = null;
        Gun.AttackResult result = gun.Attack(data);
        Log("VISUAL FIRE result=" + result + " gun=" + gun.PickupObjectId + " ammo=" + gun.ammo
            + " clip=" + gun.ClipShotsRemaining + " active=" + gun.gameObject.activeInHierarchy
            + " aim=" + aim.ToString("0.0")
            + " blocked=" + typeof(Gun).GetField("m_cachedIsGunBlocked", Hidden).GetValue(gun));
        Check(result == Gun.AttackResult.Success, "native weapon fires a teammate visual test shot");
    }

    private object VisibleTeammateShot(int slot)
    {
        foreach (object shot in Map("teammateShots").Values)
        {
            object frame = Value<object>(shot, "frame");
            tk2dSprite visual = Value<tk2dSprite>(shot, "visual");
            if (Value<int>(frame, "owner") == slot && visual != null && visual.renderer.enabled
                && visual.gameObject.activeInHierarchy) return shot;
        }
        return null;
    }

    private void WritePlayerShot(string stage, int slot, Projectile native)
    {
        int gunId, spriteId;
        Vector2 position;
        if (native != null)
        {
            gunId = native.PossibleSourceGun.PickupObjectId;
            spriteId = native.sprite.spriteId;
            position = native.sprite.transform.position;
        }
        else
        {
            object shot = VisibleTeammateShot(slot);
            object frame = Value<object>(shot, "frame");
            gunId = Value<ushort>(frame, "template");
            spriteId = Value<tk2dSprite>(shot, "visual").spriteId;
            position = Value<tk2dSprite>(shot, "visual").transform.position;
        }
        File.WriteAllText(Path.Combine(directory, stage + ".tsv"), "slot\tgun\tsprite\tx\ty\n"
            + slot + "\t" + gunId + "\t" + spriteId + "\t"
            + position.x.ToString("R", CultureInfo.InvariantCulture) + "\t"
            + position.y.ToString("R", CultureInfo.InvariantCulture) + "\n");
    }

    private IEnumerator CheckPlayerShotPixels(int slot)
    {
        yield return new WaitForEndOfFrame();
        tk2dBaseSprite sprite = slot == Field<byte>("mySlot") ? observedPlayerShot.sprite
            : Value<tk2dSprite>(VisibleTeammateShot(slot), "visual");
        Camera camera = GameManager.Instance.MainCameraController.Camera;
        Bounds bounds = sprite.renderer.bounds;
        Vector3 center = camera.WorldToScreenPoint(bounds.center);
        Texture2D screen = ScreenCapture.CaptureScreenshotAsTexture(1);
        int lit = 0;
        if (screen != null && center.z > 0f)
        {
            Color32[] pixels = screen.GetPixels32();
            int x0 = Mathf.Clamp(Mathf.FloorToInt(center.x) - 10, 0, screen.width - 1);
            int y0 = Mathf.Clamp(Mathf.FloorToInt(center.y) - 10, 0, screen.height - 1);
            for (int y = y0; y < Mathf.Min(y0 + 21, screen.height); y++)
                for (int x = x0; x < Mathf.Min(x0 + 21, screen.width); x++)
                {
                    Color32 pixel = pixels[y * screen.width + x];
                    if ((pixel.r > 190 && pixel.g > 150) || (pixel.g > 150 && pixel.g > pixel.r * 1.4f)) lit++;
                }
        }
        if (screen != null) UnityEngine.Object.Destroy(screen);
        lastPlayerShotLitPixels = lit;
        Check(lit >= 2, "slot " + slot + " has actual native-bright projectile pixels in its projected screen region");
    }

    // ---- Charged release (BSG, id 21) --------------------------------------------------
    // A charged module does not fire from Attack.  Attack arms the charge - the Charged branch
    // of HandleSpecificInitialGunShoot resets chargeTime/chargeFired and returns true
    // (decompiled/Gun.cs:3965-3981) - and the projectile is spawned on release:
    // CeaseAttack -> HandleEndGunShoot -> HandleSpecificEndGunShoot (decompiled/Gun.cs:4289-4345)
    // -> ShootSingleProjectile -> playerController.DoPostProcessProjectile (:4619), which is the
    // hook the product's 0x77 capture is attached to.  The stage therefore presses, jumps the
    // charge timer to the level it means to release (the field the native hold path advances
    // every frame, Gun.cs:4131) and releases natively, so everything under test is the game's
    // own release path.
    private static ProjectileModule ChargedModule(Gun gun)
    {
        if (gun.Volley != null && gun.Volley.projectiles.Count > 0) return gun.Volley.projectiles[0];
        return gun.DefaultModule;
    }

    private static ModuleShootData GunModuleData(Gun gun, ProjectileModule module)
    {
        FieldInfo field = typeof(Gun).GetField("m_moduleData", Hidden);
        IDictionary table = field == null ? null : field.GetValue(gun) as IDictionary;
        if (table == null) return null;
        foreach (DictionaryEntry entry in table)
            if (ReferenceEquals(entry.Key, module)) return entry.Value as ModuleShootData;
        return null;
    }

    // The level a full charge releases: the last charge entry that carries a real prefab (lower
    // entries are the growing-ball stages and may be VFX-only).
    private static ProjectileModule.ChargeProjectile FullChargeLevel(ProjectileModule module)
    {
        ProjectileModule.ChargeProjectile chosen = null;
        if (module == null || module.chargeProjectiles == null) return null;
        for (int i = 0; i < module.chargeProjectiles.Count; i++)
        {
            ProjectileModule.ChargeProjectile candidate = module.chargeProjectiles[i];
            if (candidate != null && candidate.Projectile != null) chosen = candidate;
        }
        return chosen;
    }

    private Gun GrantChargedWeapon(PlayerController player, out string detail)
    {
        detail = "id=" + ChargedShotGunId;
        Gun template = PickupObjectDatabase.GetById(ChargedShotGunId) as Gun;
        if (template == null) { detail += " missing-from-database"; return null; }
        Gun gun = player.inventory.AddGunToInventory(template, true);
        if (gun == null || gun.PickupObjectId != ChargedShotGunId) { detail += " grant-failed"; return null; }
        OwnCaseObject(gun.gameObject);
        return gun;
    }

    private bool FireChargedShot(PlayerController player, Gun gun, out string detail)
    {
        ProjectileModule module = ChargedModule(gun);
        ProjectileModule.ChargeProjectile level = FullChargeLevel(module);
        detail = "gun=" + gun.PickupObjectId + " levels="
            + (module == null || module.chargeProjectiles == null ? -1 : module.chargeProjectiles.Count);
        if (module == null || level == null) { detail += " no-charge-level"; return false; }
        ModuleShootData data = GunModuleData(gun, module);
        if (data == null) { detail += " no-module-state"; return false; }
        ProjectileData projectileData = new ProjectileData();
        projectileData.SetAll(level.Projectile.baseData);
        projectileData.speed = 3f; projectileData.range = 40f;
        Vector2 aim = ClearBarrelAim(player, gun);
        module.angleVariance = 0f;
        gun.ClearCooldowns();
        gun.ClearReloadData();
        observedPlayerShot = null;
        Gun.AttackResult pressed = gun.Attack(projectileData);
        data.chargeTime = module.LongestChargeTime + 0.01f;
        data.chargeFired = false;
        bool released = gun.CeaseAttack(true, projectileData);
        detail += " attack=" + pressed + " release=" + released + " charge="
            + data.chargeTime.ToString("0.00", CultureInfo.InvariantCulture)
            + " aim=" + aim.ToString("0.0") + " blocked=" + gun.IsGunBlocked();
        return observedPlayerShot != null;
    }

    // One row per role per slot, like the primary shots stage: the owner reports the native
    // projectile and every observer reports what it actually drew, so the runner gate can
    // compare all four processes on the same wire description.
    private void WriteChargedShot(string stage, int slot)
    {
        int gunId = -1, kind = -1, variant = -1, spriteId = -1, lit = lastPlayerShotLitPixels;
        Vector2 position = Vector2.zero;
        object frame = null;
        if (slot == Field<byte>("mySlot"))
        {
            object own = LocalPlayerShotFor(observedPlayerShot);
            if (own != null)
            {
                frame = Value<object>(own, "frame");
                spriteId = observedPlayerShot.sprite.spriteId;
                position = observedPlayerShot.sprite.transform.position;
            }
        }
        else
        {
            object other = VisibleTeammateShot(slot);
            if (other != null)
            {
                frame = Value<object>(other, "frame");
                spriteId = Value<tk2dSprite>(other, "visual").spriteId;
                position = Value<tk2dSprite>(other, "visual").transform.position;
            }
        }
        if (frame != null)
        {
            gunId = Value<ushort>(frame, "template");
            kind = Value<byte>(frame, "kind");
            variant = Value<byte>(frame, "variant");
        }
        File.WriteAllText(Path.Combine(directory, stage + ".tsv"),
            "slot\tgun\tkind\tvariant\tsprite\tlit\tx\ty\n"
            + slot + "\t" + gunId + "\t" + kind + "\t" + variant + "\t" + spriteId + "\t" + lit + "\t"
            + position.x.ToString("R", CultureInfo.InvariantCulture) + "\t"
            + position.y.ToString("R", CultureInfo.InvariantCulture) + "\n");
    }

    private object LocalPlayerShotFor(Projectile projectile)
    {
        IDictionary table = Field<IDictionary>("localPlayerShots");
        if (table == null || projectile == null) return null;
        foreach (DictionaryEntry entry in table)
            if (ReferenceEquals(entry.Key, projectile)) return entry.Value;
        return null;
    }

    private IEnumerator RunChargedShotStage(PlayerController player)
    {
        Gun previous = player.CurrentGun;
        string grant;
        Gun gun = GrantChargedWeapon(player, out grant);
        Check(gun != null, "the charged weapon (" + ChargedShotGunId + ") is granted natively: " + grant);
        if (gun == null) yield break;
        player.PostProcessProjectile += ObserveVisualShot;
        observeVisualFlight = true;
        for (int slot = 0; slot < 4; slot++)
        {
            string stage = "charged-" + slot;
            string detail = "";
            if (slot == Field<byte>("mySlot"))
                Check(FireChargedShot(player, gun, out detail), "the charged weapon releases a projectile: " + detail);
            yield return WaitFor(stage + " visible on this process", delegate
            {
                return slot == Field<byte>("mySlot") ? observedPlayerShot != null : VisibleTeammateShot(slot) != null;
            }, 10f);
            if (failed) break;
            if (slot != Field<byte>("mySlot"))
                Check((int)Value<ushort>(Value<object>(VisibleTeammateShot(slot), "frame"), "template") == ChargedShotGunId,
                    stage + " is described as the weapon that fired it");
            yield return YieldUnscaled(0.65f);
            yield return CheckPlayerShotPixels(slot);
            if (slot == Field<byte>("mySlot"))
                Check(LocalPlayerShotFor(observedPlayerShot) != null,
                    stage + " the product captured this process's own charged shot into 0x77");
            WriteChargedShot(stage, slot);
            yield return Capture(stage);
            yield return BossBarrier(stage + "-captured");
            if (slot == Field<byte>("mySlot") && observedPlayerShot != null)
                UnityEngine.Object.Destroy(observedPlayerShot.gameObject);
            yield return WaitFor(stage + " retired on every process", delegate
            {
                return slot == Field<byte>("mySlot") ? observedPlayerShot == null : VisibleTeammateShot(slot) == null;
            }, 8f);
            if (failed) break;
            yield return BossBarrier(stage + "-ended");
        }
        // The stage must not move the weapon the combat assertion above already measured.
        player.inventory.RemoveGunFromInventory(gun);
        Check(player.CurrentGun == null || player.CurrentGun.PickupObjectId != ChargedShotGunId,
            "the charged weapon leaves the inventory after its stage (restored to "
                + (previous != null ? previous.PickupObjectId.ToString(CultureInfo.InvariantCulture) : "-") + ")");
        observeVisualFlight = false;
        player.PostProcessProjectile -= ObserveVisualShot;
        yield return WaitFor("charged shot visuals are retired", delegate { return Map("teammateShots").Count == 0; }, 8f);
    }

    private IEnumerator RunPlayerShotsScenario()
    {
        yield return RunFoyerScenario();
        if (failed) yield break;
        PlayerController player = GameManager.Instance.PrimaryPlayer;
        player.PostProcessProjectile += ObserveVisualShot;
        observeVisualFlight = true;
        for (int slot = 0; slot < 4; slot++)
        {
            string stage = "shot-" + slot;
            if (slot == Field<byte>("mySlot")) FireVisualShot();
            yield return WaitFor(stage + " visible on this process", delegate
            {
                return slot == Field<byte>("mySlot") ? observedPlayerShot != null : VisibleTeammateShot(slot) != null;
            }, 10f);
            if (failed) yield break;
            if (slot != Field<byte>("mySlot"))
            {
                tk2dSprite visual = Value<tk2dSprite>(VisibleTeammateShot(slot), "visual");
                Vector2 first = visual.transform.position;
                yield return YieldUnscaled(0.5f);
                Check(visual != null && ((Vector2)visual.transform.position - first).sqrMagnitude > 0.05f,
                    stage + " the remote projectile actually moves");
                Check(visual.GetComponent<Projectile>() == null && visual.GetComponent<SpeculativeRigidbody>() == null,
                    stage + " the remote visual cannot duplicate physical damage");
            }
            yield return BossBarrier(stage + "-visible");
            if (failed) yield break;
            yield return YieldUnscaled(0.65f);
            WritePlayerShot(stage, slot, slot == Field<byte>("mySlot") ? observedPlayerShot : null);
            yield return CheckPlayerShotPixels(slot);
            yield return Capture(stage);
            yield return BossBarrier(stage + "-captured");
            if (slot == Field<byte>("mySlot") && observedPlayerShot != null)
                UnityEngine.Object.Destroy(observedPlayerShot.gameObject);
            yield return WaitFor(stage + " removed without a ghost projectile", delegate
            {
                return slot == Field<byte>("mySlot") ? observedPlayerShot == null : VisibleTeammateShot(slot) == null;
            }, 8f);
            if (failed) yield break;
            yield return BossBarrier(stage + "-ended");
        }
        FireVisualShot();
        yield return WaitFor("simultaneous shots from all three teammates", delegate
        {
            for (int slot = 0; slot < 4; slot++)
                if (slot != Field<byte>("mySlot") && VisibleTeammateShot(slot) == null) return false;
            return observedPlayerShot != null;
        }, 10f);
        if (failed) yield break;
        yield return YieldUnscaled(0.6f);
        yield return Capture("shots-simultaneous");
        yield return BossBarrier("shots-simultaneous");
        // Ground-drop cosmetics are computed per process rather than synced, so
        // every process must have ejected its own casing for the teammates'
        // shots it just displayed.
        Check(Field<long>("remoteCasingsSpawned") > 0,
            "teammate shots eject locally computed shell casings (casings="
                + Field<long>("remoteCasingsSpawned") + ")");
        if (observedPlayerShot != null) UnityEngine.Object.Destroy(observedPlayerShot.gameObject);
        observeVisualFlight = false;
        player.PostProcessProjectile -= ObserveVisualShot;
        yield return WaitFor("all observation visuals are retired", delegate { return Map("teammateShots").Count == 0; }, 8f);
        if (failed) yield break;
        yield return RunCombatScenario();
        if (failed) yield break;
        Check(Math.Abs(TotalDamage() - 60d) < 0.001d, "teammate visuals leave native four-player damage attribution unchanged");
        if (role != "A") Check(lostPlayerShotFlight && lostPlayerShotEnd, "visual recovery was exercised with missing flight and ending packets");
        // Last, so the extra weapon cannot move the damage attribution measured above.
        yield return RunChargedShotStage(player);
        if (failed) yield break;
        // After the charged stage as well: the class stages grant their own weapons and must not be
        // able to move any reading already taken.
        yield return RunShotClassStages();
        if (failed) yield break;
        yield return BossBarrier("player-shots-complete");
        // After the last barrier, so a red weapon-class reading is reported by the end that measured
        // it instead of stranding the other three on a barrier this one skipped.
        VerifyShotClassCoverage();
    }
}
