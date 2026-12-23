using System;
using System.Collections;
using System.Globalization;
using System.IO;
using System.Linq;
using BepInEx.Configuration;
using Dungeonator;
using EtgMultiplayer;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Rendering;

public sealed partial class EtgLabDriver
{
    const string PoKing = "5729c8b5ffa7415bb3d01205663a33ef";
    bool poStarted;
    StatModifier poHealth;
    PlayerController poPlayer;

    // Advance() only dispatches these partials on floor 1. Keep the same
    // iterator alive across all floor transitions; never fake the floor counter.
    partial void RunOldKingPerf(EtgMultiplayerPlugin mod, PlayerController player)
    {
        if (!poStarted) StartCoroutine(PoDrive(PoAbbey(mod)));
    }

    partial void RunHighlight(EtgMultiplayerPlugin mod, PlayerController player)
    {
        if (!poStarted) StartCoroutine(PoDrive(PoHighlights(mod, player)));
    }

    IEnumerator PoDrive(IEnumerator steps)
    {
        poStarted = true;
        sweepDeadline = timeout;
        try
        {
            while (!finished)
            {
                try
                {
                    if (!steps.MoveNext()) { Done(); yield break; }
                }
                catch (Exception ex)
                {
                    EmitEvent("po_invalid", "{\"reason\":" + Quote(ex.GetBaseException().Message) + "}");
                    Failed(ex);
                    yield break;
                }
                yield return null;
            }
        }
        finally
        {
            refactorInteract = false;
            Release();
            var d = steps as IDisposable;
            if (d != null) d.Dispose();
            if (poPlayer != null && poHealth != null)
            {
                poPlayer.ownerlessStatModifiers.Remove(poHealth);
                poPlayer.stats.RecalculateStats(poPlayer, false, false);
            }
        }
    }

    void PoMeta(EtgMultiplayerPlugin mod, string mode, string receipt, int wire)
    {
        PlayerController p = GameManager.Instance.PrimaryPlayer;
        object rules = Member(mod, "activeFloorDifficultyRules");
        EmitEvent("po_start", "{\"run\":" + Quote(Env("RUN_ID")) + ",\"mode\":" + Quote(mode)
            + ",\"previousRun\":" + Quote(mode == "reload" ? Env("HIGHLIGHT_PREVIOUS") : null)
            + ",\"receipt\":" + Quote(receipt) + ",\"seed\":" + seed + ",\"wire\":" + wire
            + ",\"character\":" + Quote(p.characterIdentity.ToString())
            + ",\"gun\":" + (p.CurrentGun == null ? -1 : p.CurrentGun.PickupObjectId)
            + ",\"difficulty\":" + Quote((string)ArenaCall(rules, "ToConfigString"))
            + ",\"players\":" + Member(rules, "ActiveFloorPlayerCount")
            + ",\"preset\":" + Member(rules, "PresetId")
            + ",\"width\":" + Screen.width + ",\"height\":" + Screen.height
            + ",\"fps\":" + Application.targetFrameRate + ",\"vSync\":" + QualitySettings.vSyncCount
            + ",\"graphics\":" + SynBool(SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null)
            + ",\"gpu\":" + Quote(SystemInfo.graphicsDeviceName) + ",\"cpu\":" + Quote(SystemInfo.processorType) + "}");
    }

    static bool PoFiring(IDictionary live, int wire)
    {
        foreach (object state in live.Values)
            if ((int)Member(state, "owner") == wire && (Projectile)Member(state, "projectile") != null)
                return true;
        return false;
    }

    IEnumerator PoAbbey(EtgMultiplayerPlugin mod)
    {
        bool host = role == "host";
        var gm = GameManager.Instance;
        bool battle = Env("KING_MODE") == "battle";
        arenaMode = "abbey";
        foreach (object t in ArenaAwaitFloor(mod, "tt_castle", "f1")) yield return t;
        // Native generation and the product's floor handshake, not an enemy
        // spawned in a synthetic room. This does NOT test unlocking the Abbey.
        string[] scenes = { "tt_sewer", "tt5", "tt_cathedral" };
        for (int i = 0; i < scenes.Length; i++)
        {
            string scene = scenes[i];
            if (host)
            {
                if (gm.GetLevelDefinitionFromName(scene) == null) throw new Exception("Missing scene " + scene);
                gm.LoadCustomLevel(scene);
            }
            foreach (object t in ArenaAwaitFloor(mod, scene, "f" + (i + 2))) yield return t;
        }
        if ((int)gm.Dungeon.tileIndices.tilesetId != 8) throw new Exception("Not CATHEDRALGEON");
        var room = gm.Dungeon.data.rooms.SingleOrDefault(r => r != null && r.GetRoomName() == "OldBulletKing_Room_01");
        if (room == null) throw new Exception("Missing native Old King room");
        // Same isolated pressure fixture as RealPlayFrameTimingPair. The separate
        // battle process receives no diagnostic health. Damage stays enabled in both.
        if (!battle)
        {
            poPlayer = gm.PrimaryPlayer;
            poHealth = new StatModifier { statToBoost = PlayerStats.StatType.Health,
                modifyType = StatModifier.ModifyMethod.ADDITIVE, amount = 97f };
            poPlayer.ownerlessStatModifiers.Add(poHealth);
            poPlayer.stats.RecalculateStats(poPlayer, false, false);
            poPlayer.healthHaver.ApplyHealing(100f);
        }
        foreach (object t in ArenaGather(mod, room)) yield return t;
        QualitySettings.vSyncCount = 0;
        Application.targetFrameRate = 60;
        sweepDeadline = timeout;
        var p = gm.PrimaryPlayer;
        var states = (IDictionary)Member(mod, "enemyStates");
        var ps = Member(mod, "projectilesState");
        var live = (IDictionary)Member(ps, host ? "hostProjectiles" : "remoteProjectiles");
        ArenaEvidence proof;
        while (true)
        {
            proof = ArenaBindings(states, PoKing, null, Floor()).SingleOrDefault();
            if (proof != null && p.CurrentRoom == room && RefactorAlive(mod, p) && ArenaRendered(mod, proof.wire, proof.actor)
                && (proof.actor.behaviorSpeculator != null && proof.actor.behaviorSpeculator.enabled) == host
                && PoFiring(live, proof.wire)) break;
            yield return null;
        }
        string receipt = ArenaFloorReceipt(mod, "tt_cathedral");
        if (receipt == null || p.CurrentGun == null) throw new Exception("Missing run/gear");
        AIActor king = proof.actor;
        foreach (object t in NpcBarrier("po-king", receipt + "|" + proof.wire + "|" + SSRoomKey(room))) yield return t;
        while (!PoFiring(live, proof.wire)) yield return null;
        PoMeta(mod, battle ? "battle" : "pressure", receipt, proof.wire);
        EmitEvent("po_boss", "{\"guid\":" + Quote(king.EnemyGuid) + ",\"room\":" + Quote(room.GetRoomName())
            + ",\"ai\":" + SynBool(king.behaviorSpeculator != null && king.behaviorSpeculator.enabled)
            + ",\"wire\":" + proof.wire + ",\"firing\":" + SynBool(PoFiring(live, proof.wire))
            + ",\"healthBonus\":" + (poHealth == null ? 0 : 97)
            + ",\"maxHealth\":" + PickupNum(p.healthHaver.GetMaxHealth())
            + ",\"damageEnabled\":" + SynBool(!p.healthHaver.PreventAllDamage)
            + ",\"input\":" + Quote(battle ? "strafe70-attack" : "strafe70-no-fire")
            + ",\"tileset\":" + (int)gm.Dungeon.tileIndices.tilesetId + "}");
        foreach (object t in NpcBarrier("po-fired", receipt)) yield return t;
        Vector2 start = p.CenterPosition;
        int peer = host ? 1 : 0;
        if (battle)
        {
            int shots = 0;
            float initialHp = king.healthHaver.GetCurrentHealth();
            double next = 0;
            int first = Time.frameCount;
            while (king != null && king.healthHaver != null && !king.healthHaver.IsDead)
            {
                if (p.CurrentRoom != room || p.healthHaver.IsDead || p.IsGhost || (bool)Member(mod, "localDowned"))
                    break;
                Move(p, start + Vector2.right * (((Time.frameCount - first) / 70 % 2 == 0) ? 2f : -2f));
                if (SynNow >= next && king.specRigidbody != null && p.CurrentGun != null)
                {
                    Vector2 aim = king.specRigidbody.UnitCenter;
                    p.forceAimPoint = aim;
                    p.CurrentGun.HandleAimRotation(aim);
                    if (p.CurrentGun.ClipShotsRemaining == 0) p.CurrentGun.Reload();
                    else if (p.CurrentGun.Attack() == Gun.AttackResult.Success) shots++;
                    p.CurrentGun.CeaseAttack();
                    next = SynNow + .20;
                }
                yield return null;
            }
            Release();
            double until = SynNow + 18;
            while (room.IsSealed && SynNow < until) yield return null;
            EmitEvent("po_battle", "{\"attacks\":" + shots + ",\"initialHp\":" + PickupNum(initialHp)
                + ",\"bossGone\":" + SynBool(king == null || (king.healthHaver != null && king.healthHaver.IsDead))
                + ",\"cleared\":" + SynBool(!room.IsSealed && p.CurrentRoom == room)
                + ",\"alive\":" + SynBool(RefactorAlive(mod, p)) + "}");
            yield break;
        }

        Func<int> sampled = (Func<int>)PickupProbe("PoBegin", king, proof.wire);
        int n;
        bool connected = true;
        while ((n = sampled()) >= 0 && n < 3120)
        {
            Move(p, start + Vector2.right * ((n / 70 % 2 == 0) ? 2f : -2f));
            if (n % 60 == 0 && (!(bool)ArenaCall(mod, "CoopSlotConnected", peer)
                || !ArenaBindingCurrent(states, proof, 4) || !(bool)Member(mod, "sessionStarted")))
            { connected = false; break; }
            yield return null;
        }
        Release();
        // Continue collecting terminal observations, without extending the timed window.
        foreach (object t in NpcBarrier("po-timed", receipt)) yield return t;
        double end = SynNow + 12;
        while (SynNow < end && king != null && !p.healthHaver.IsDead) yield return null;
        string data = (string)PickupProbe("PoEnd");
        EmitEvent("po_perf", data);
        EmitEvent("po_end", "{\"connected\":" + SynBool(connected && (bool)ArenaCall(mod, "CoopSlotConnected", peer))
            + ",\"sameRoom\":" + SynBool(p.CurrentRoom == room) + ",\"receipt\":" + Quote(ArenaFloorReceipt(mod, "tt_cathedral"))
            + ",\"bound\":" + SynBool(ArenaBindingCurrent(states, proof, 4)) + "}");
    }

    // The runner deliberately destroys both isolated role runtimes. Only carry
    // the two saved UI booleans into the next isolated process, never a path or
    // an entire config. Reload through the real ConfigFile on the second run.
    string PoUi(ConfigFile config, string import)
    {
        string path = config.ConfigFilePath;
        RequirePath(path, Path.Combine(Path.Combine(Path.Combine(output, "BepInEx"), "config"), Path.GetFileName(path)));
        string[] lines = File.ReadAllLines(path);
        string[] keys = { "HighlightSelf", "HighlightTeammates" };
        string[] saved = new string[2];
        if (import != null && (import.Length != 2 || import.Any(c => c != '0' && c != '1')))
            throw new InvalidOperationException("Invalid isolated UI receipt");
        bool ui = false;
        for (int i = 0; i < lines.Length; i++)
        {
            string line = lines[i].Trim();
            if (line.StartsWith("[")) ui = line == "[UI]";
            if (!ui) continue;
            int eq = line.IndexOf('=');
            if (eq < 0) continue;
            int index = Array.IndexOf(keys, line.Substring(0, eq).Trim());
            if (index == -1) continue;
            if (saved[index] != null) throw new InvalidOperationException("Duplicate UI option");
            saved[index] = Boolean.Parse(line.Substring(eq + 1).Trim()) ? "1" : "0";
            if (import != null) lines[i] = keys[index] + " = " + (import[index] == '1' ? "true" : "false");
        }
        if (saved[0] == null || saved[1] == null) throw new InvalidOperationException("Missing persisted UI options");
        if (import != null)
        {
            File.WriteAllLines(path, lines, Utf8);
            config.Reload();
            return PoUi(config, null);
        }
        return saved[0] + saved[1];
    }

    IEnumerable PoStage(string stage, string saved = null)
    {
        foreach (object t in NpcBarrier("po-enter-" + stage, stage)) yield return t;
        double due = SynNow + (stage == "warm" ? 2.5 : .85);
        while (SynNow < due) yield return null;
        EmitEvent("po_highlight", (string)PickupProbe("PoHighlight", stage, saved));
        foreach (object t in NpcBarrier("po-sampled-" + stage, stage)) yield return t;
    }

    IEnumerator PoHighlights(EtgMultiplayerPlugin mod, PlayerController p)
    {
        bool host = role == "host";
        int other = host ? 1 : 0;
        QualitySettings.vSyncCount = 0;
        Application.targetFrameRate = 60;
        string receipt;
        var lives = (IDictionary)Member(mod, "coopLives");
        while ((receipt = ArenaFloorReceipt(mod, "tt_castle")) == null || !RefactorAlive(mod, p)
            || !(bool)ArenaCall(mod, "CoopSlotConnected", other) || !lives.Contains(0) || !lives.Contains(1)
            || !((IDictionary)Member(mod, "ghosts")).Contains(other)) yield return null;
        SSSafeRoom(p, p.CurrentRoom);
        string transfer = Env(host ? "HIGHLIGHT_HOST" : "HIGHLIGHT_CLIENT");
        bool restart = !String.IsNullOrEmpty(transfer);
        foreach (object t in NpcBarrier("po-highlight", receipt + "|" + SSRoomKey(p.CurrentRoom))) yield return t;
        PoMeta(mod, restart ? "reload" : "exercise", receipt, -1);
        var self = (ConfigEntry<bool>)Member(mod, "cfgHighlightSelf");
        var team = (ConfigEntry<bool>)Member(mod, "cfgHighlightTeammates");
        if (restart)
        {
            string restored = PoUi(mod.Config, transfer);
            foreach (object t in PoStage("reload", restored)) yield return t;
            yield break;
        }
        foreach (object t in PoStage("defaults")) yield return t;
        self.Value = host; team.Value = !host;
        foreach (object t in PoStage("reverse")) yield return t;
        self.Value = !host; team.Value = host;
        foreach (object t in PoStage("swap")) yield return t;
        self.Value = team.Value = false;
        foreach (object t in PoStage("both_off")) yield return t;
        self.Value = team.Value = true;
        foreach (object t in PoStage("both_on")) yield return t;
        foreach (object t in PoStage("warm")) yield return t;

        // Departing the foyer clears the live library. Borrow only this
        // character's shipped asset, not an unlock flag or a costume result.
        var original = p.spriteAnimator.Library;
        var savedAlt = p.AlternateCostumeLibrary;
        var alt = savedAlt;
        if (alt == null)
        {
            string path = CharacterSelectController.GetCharacterPathFromIdentity((PlayableCharacters)p.characterIdentity);
            var prefab = BraveResources.Load(path) as GameObject;
            var source = prefab == null ? null : prefab.GetComponent<PlayerController>();
            if (source != null) alt = source.AlternateCostumeLibrary;
        }
        if (p.IsUsingAlternateCostume || original == null || alt == null || alt == original)
            throw new InvalidOperationException("Missing distinct native costume libraries for " + p.characterIdentity);
        p.AlternateCostumeLibrary = alt;
        try
        {
            p.SwapToAlternateCostume();
            foreach (object t in PoStage("costume")) yield return t;
            if (!p.IsUsingAlternateCostume || p.spriteAnimator.Library != alt)
                throw new InvalidOperationException("Native costume swap failed");
        }
        finally
        {
            if (p.IsUsingAlternateCostume) p.SwapToAlternateCostume();
            p.AlternateCostumeLibrary = savedAlt;
        }
        foreach (object t in PoStage("original")) yield return t;
        if (p.IsUsingAlternateCostume || p.spriteAnimator.Library != original)
            throw new InvalidOperationException("Native costume did not restore");

        // The second peer may complete the original barrier in the sample
        // frame. The hit must be a later sample, on the same native player.
        yield return null;
        var hp = p.healthHaver;
        Func<bool> flashing = delegate { return (bool)PickupProbe("PoFlashing", hp); };
        double wait = SynNow + 8;
        while (!hp.IsVulnerable || hp.PreventAllDamage || flashing())
        {
            if (SynNow >= wait) throw new TimeoutException("Not ready for native outline hit");
            yield return null;
        }
        float health = hp.GetCurrentHealth(), armor = hp.Armor;
        hp.ApplyDamage(.5f, Vector2.right, "Lab outline", CoreDamageTypes.None,
            DamageCategory.Normal, true, null, true);
        if (hp.GetCurrentHealth() >= health && hp.Armor >= armor)
            throw new InvalidOperationException("Outline hit consumed neither health nor armor");
        wait = SynNow + 2;
        while (!flashing())
        {
            if (SynNow >= wait) throw new TimeoutException("Native FlashOnHit did not start");
            yield return null;
        }
        bool enabledBeforeHitToggle = self.Value;
        self.Value = false;
        bool disabledDuringHit = enabledBeforeHitToggle && !self.Value && flashing();
        EmitEvent("po_highlight", (string)PickupProbe("PoHighlight", "flash_off", null));
        EmitEvent("po_flash", "{\"whenDisabled\":" + SynBool(disabledDuringHit) + "}");
        wait = SynNow + 8;
        while (flashing() || !hp.IsVulnerable)
        {
            if (SynNow >= wait) throw new TimeoutException("Outline hit did not finish: flash=" + flashing()
                + " vulnerable=" + hp.IsVulnerable);
            yield return null;
        }
        sweepDeadline = SynNow + 12;
        foreach (object t in PoStage("restored")) yield return t;
        sweepDeadline = timeout;

        self.Value = true;
        p.SetIsStealthed(true, "po-lab");
        foreach (object t in PoStage("stealth")) yield return t;
        p.ToggleRenderer(false, "po-lab");
        foreach (object t in PoStage("hidden")) yield return t;
        p.ToggleRenderer(true, "po-lab");
        p.SetIsStealthed(false, "po-lab");
        foreach (object t in PoStage("revealed")) yield return t;

        // Same natural down/rescue path as the lab lifecycle case.
        if (!host)
        {
            new Harmony("etg.testlab.driver.po-rescue").Patch(AccessTools.Method(mod.GetType(), "RescueActionHeld"),
                postfix: new HarmonyMethod(typeof(EtgLabDriver), "RefactorHeld"));
            object[] args = { 0, Vector2.zero };
            while (!(bool)ArenaCall(mod, "TryCoopPosition", args)
                || ((Vector2)args[1] - p.CenterPosition).sqrMagnitude > 1.5f)
            {
                if ((Vector2)args[1] != Vector2.zero) Move(p, (Vector2)args[1]);
                yield return null;
            }
            Release();
        }
        foreach (object t in NpcBarrier("po-down", receipt)) yield return t;
        if (host)
        {
            if (p.healthHaver.Armor != 0 || !p.healthHaver.IsVulnerable)
                throw new InvalidOperationException("Cannot exercise native down");
            p.healthHaver.ForceSetCurrentHealth(.5f);
            p.healthHaver.ApplyDamage(.5f, Vector2.right, "Lab rescue", CoreDamageTypes.None,
                DamageCategory.Unstoppable, true, null, true);
        }
        wait = SynNow + 8;
        while (!(bool)Member(lives[0], "downed") || (host && !(bool)Member(mod, "localDowned")) || flashing())
        {
            if (SynNow >= wait) throw new TimeoutException("Host down or hit completion missing");
            yield return null;
        }
        foreach (object t in PoStage("down")) yield return t;
        refactorInteract = !host;
        while ((bool)Member(lives[0], "downed") || (byte)Member(lives[0], "phase") != 0
            || !RefactorAlive(mod, p)) yield return null;
        refactorInteract = false;
        foreach (object t in PoStage("revived")) yield return t;

        self.Value = host;
        team.Value = false;
        mod.Config.Save();
        string saved = PoUi(mod.Config, null);
        foreach (object t in PoStage("saved", saved)) yield return t;
    }
}
