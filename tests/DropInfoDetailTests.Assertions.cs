    void Check(bool value, string what) { checks++; if (!value) { Console.Error.WriteLine("FAIL: " + what); throw new Exception(what); } }
    static bool Near(float a, float b) { return Math.Abs(a - b) < .0001f; }
    static Projectile Bullet(float damage, float explosion = 0f)
    {
        Projectile p = new Projectile { baseData = new ProjectileData { damage = damage } };
        if (explosion > 0f) p.explosive = new ExplosiveModifier {
            doExplosion = true, explosionData = new ExplosionData { doDamage = true, damage = explosion } };
        return p;
    }
    static ProjectileModule Module(float damage, float cooldown = .5f)
    {
        return new ProjectileModule { cooldownTime = cooldown,
            projectiles = new List<Projectile> { Bullet(damage) } };
    }
    void Run()
    {
        participantId = Guid.NewGuid();
        Gun gun = new Gun { DefaultModule = Module(10), AdjustedReloadTime = 2f };
        float total;
        string damage = DropInfoGunDamageText(gun.DefaultModule, out total);
        Check(damage == "10" && total == 10f, "actual projectile damage");
        Check(Near(DropInfoEstimatedDps(gun), 20f), "semi-auto DPS");
        gun.DefaultModule.numberOfShotsInClip = 4;
        gun.DefaultModule.shootStyle = ProjectileModule.ShootStyle.Burst;
        float burstDps = DropInfoEstimatedDps(gun);
        Console.WriteLine("burst actual=" + burstDps + " native=" + (10f * gun.DefaultModule.GetEstimatedShotsPerSecond(2f)));
        Check(Near(burstDps, 10f * gun.DefaultModule.GetEstimatedShotsPerSecond(2f)), "native burst plus reload DPS");

        // `projectiles` 是原生 GetCurrentProjectile 的**变体池**：每次射击只取一个，
        // 所以单发伤害/DPS 取平均，不能把每个变体都累计成一次齐射。
        gun.DefaultModule.projectiles.Add(Bullet(6, 25));
        damage = DropInfoGunDamageText(gun.DefaultModule, out total);
        Check(damage == "10/6 爆炸 12.5" && total == 20.5f,
            "variant pool averages impact and explosion instead of summing every variant");
        Check(Near(DropInfoEstimatedDps(gun), 20.5f * gun.DefaultModule.GetEstimatedShotsPerSecond(2f)),
            "variant-pool DPS uses the average projectile");

        Gun beam = new Gun { DefaultModule = Module(40), AdjustedReloadTime = 2f };
        beam.DefaultModule.shootStyle = ProjectileModule.ShootStyle.Beam;
        DropInfoGunDamageText(beam.DefaultModule, out total);
        Check(Near(DropInfoEstimatedDps(beam), 40f) && total == 40f,
            "beam damage is per second, not a shot cadence");
        GameManager.HasInstance = true;
        GameManager.Instance.PrimaryPlayer.stats.Rate = 2f;
        Check(Near(DropInfoEstimatedDps(beam), 40f),
            "ground weapon estimate does not borrow a live player rate-of-fire buff");
        beam.DefaultModule.projectiles.Add(Bullet(20));
        Check(Near(DropInfoEstimatedDps(beam), 30f), "beam variant pool uses average damage");
        GameManager.HasInstance = false;

        Gun charged = new Gun { DefaultModule = Module(0), AdjustedReloadTime = 1f };
        charged.DefaultModule.shootStyle = ProjectileModule.ShootStyle.Charged;
        charged.DefaultModule.projectiles.Clear();
        Projectile chargedLow = Bullet(3);
        chargedLow.baseData.speed = 20f; chargedLow.baseData.range = 10f; chargedLow.baseData.force = 2f;
        Projectile chargedFull = Bullet(10);
        chargedFull.baseData.speed = 40f; chargedFull.baseData.range = 90f; chargedFull.baseData.force = 10f;
        charged.DefaultModule.chargeProjectiles.Add(new ProjectileModule.ChargeProjectile { Projectile = chargedLow, ChargeTime = .2f });
        charged.DefaultModule.chargeProjectiles.Add(new ProjectileModule.ChargeProjectile { Projectile = chargedFull, ChargeTime = 1f });
        DropInfoGunDamageText(charged.DefaultModule, out total);
        Check(total == 10f, "charged estimate uses full charge, not every tier on every pull");
        Check(Near(DropInfoEstimatedDps(charged),
            10f / (1f / charged.DefaultModule.GetEstimatedShotsPerSecond(1f) + 1f)),
            "charged DPS includes the full charge time in the cycle");
        StringBuilder chargedStats = new StringBuilder();
        AppendDropInfoGunStats(chargedStats, charged);
        Check(chargedStats.ToString().Contains("弹速 40") && chargedStats.ToString().Contains("射程 90")
            && chargedStats.ToString().Contains("击退 10"), "charged stats read the full-charge projectile");

        Gun volley = new Gun { DefaultModule = Module(3), AdjustedReloadTime = 1f,
            Volley = new ProjectileVolleyData() };
        volley.Volley.projectiles.Add(volley.DefaultModule);
        volley.DefaultModule.numberOfShotsInClip = 1;
        ProjectileModule secondModule = Module(4, 1f);
        secondModule.numberOfShotsInClip = 1;
        volley.Volley.projectiles.Add(secondModule);
        Console.WriteLine("volley actual=" + DropInfoEstimatedDps(volley));
        Check(Near(DropInfoEstimatedDps(volley), 3f * volley.DefaultModule.GetEstimatedShotsPerSecond(1f)
            + 4f * secondModule.GetEstimatedShotsPerSecond(1f)), "parallel volley includes every module");
        // 多模块一次射击同时发射：伤害行要给合计，否则“伤害 3 / DPS 4.6”自相矛盾。
        StringBuilder volleyStats = new StringBuilder();
        AppendDropInfoGunStats(volleyStats, volley);
        Console.WriteLine("volley stats=" + volleyStats.ToString().Replace("\n", " / "));
        Check(volleyStats.ToString().Contains("伤害 7"), "multi-module damage row shows the per-shot total");
        volley.Volley.ModulesAreTiers = true;
        Check(Near(DropInfoEstimatedDps(volley), 3f * volley.DefaultModule.GetEstimatedShotsPerSecond(1f)), "tiered volley uses active default only");
        Check(DropInfoNumber(34.80f) == "34.8", "no fake precision");
        Check(DropInfoNumber(1.005f) == "1" || DropInfoNumber(1.005f) == "1.01", "runtime numeric formatting");

        Check(DropInfoTextLabel(DropInfoLabel.Damage) == "伤害", "builtin labels");
        current = new DropInfoTextDocument();
        Check(DropInfoTextLabel(DropInfoLabel.Magazine) == "弹匣", "old JSON missing labels uses builtin");
        current.labels = new string[(int)DropInfoLabel.Damage + 1];
        current.labels[(int)DropInfoLabel.Damage] = "DMG";
        Check(DropInfoTextLabel(DropInfoLabel.Damage) == "DMG"
            && DropInfoTextLabel(DropInfoLabel.Reload) == "换弹", "short partial arrays are valid");
        current.labels[(int)DropInfoLabel.Damage] = "";
        Check(DropInfoTextLabel(DropInfoLabel.Damage) == "伤害", "empty label field falls back");
        Check(DropInfoTextLabel(DropInfoLabel.Synergy) == "协同"
            && DropInfoTextLabel(DropInfoLabel.SynergyActive) == "已激活", "synergy labels are in the label table");
        Check(DropInfoTextBuiltin().labels.Length == (int)DropInfoLabel.SynergyActive + 1,
            "builtin label array stays aligned with the enum");
        Check(DropInfoTextBuiltin().noteKeys.Length == 0 && DropInfoTextBuiltin().noteTexts.Length == 0,
            "per-item notes default to an empty editable table");

        Gun detailGun = new Gun { DefaultModule = Module(10), AdjustedReloadTime = 2f, trackable = new EncounterTrackable() };
        detailGun.DefaultModule.numberOfShotsInClip = 4;
        DropInfoRow row = BuildDropInfoRow(new PickupHighlightCandidate { pickup = detailGun }, 310f, 1f);
        Console.WriteLine("card stats=" + row.stats);
        Check(row.type.Contains("枪械") && row.type.Contains("点射"), "actual type and style are built");
        Check(row.stats.Contains("类别 爆炸") && row.stats.Contains("DPS 10")
            && row.stats.Contains("伤害 10") && row.stats.Contains("弹匣 4")
            && row.stats.Contains("弹药上限 120") && row.stats.Contains("换弹 2s")
            && row.stats.Contains("买价 65") && row.stats.Contains("售价 7"), "complete actual stats row");
        Check(!row.stats.StartsWith("\n") && !row.stats.Contains("\n\n"),
            "stats never start with a blank line and have no empty rows");

        // 原生 `ClipCapacity` 在 `numberOfShotsInClip <= 0`（多数光束）时回退成总上限：
        // 此时不能再写“弹匣”，否则同一个数字出现两次且标签是错的。
        Gun beamNoClip = new Gun { DefaultModule = Module(40), AdjustedReloadTime = 2f };
        beamNoClip.DefaultModule.shootStyle = ProjectileModule.ShootStyle.Beam;
        StringBuilder beamStats = new StringBuilder();
        AppendDropInfoGunStats(beamStats, beamNoClip);
        Console.WriteLine("beam stats=" + beamStats.ToString().Replace("\n", " / "));
        Check(!beamStats.ToString().Contains("弹匣"), "no-clip gun omits the magazine field");
        Check(beamStats.ToString().Contains("弹药上限 120"), "no-clip gun still shows the total ammo cap");

        // 无限弹且无独立弹匣：不能把原生容量回退值 int.MaxValue 当作弹匣。
        Gun infinite = new Gun { DefaultModule = Module(10), AdjustedReloadTime = 2f, InfiniteAmmo = true };
        StringBuilder infiniteStats = new StringBuilder();
        AppendDropInfoGunStats(infiniteStats, infinite);
        Console.WriteLine("infinite stats=" + infiniteStats.ToString().Replace("\n", " / "));
        Check(!infiniteStats.ToString().Contains("弹匣") && !infiniteStats.ToString().Contains("2147483647"),
            "infinite-ammo gun never prints int.MaxValue");
        infinite.DefaultModule.numberOfShotsInClip = 15; // Gunther (338): infinite reserve, finite magazine.
        infiniteStats.Length = 0;
        AppendDropInfoGunStats(infiniteStats, infinite);
        Check(infiniteStats.ToString().Contains("弹匣 15 | 弹药上限 无限"), "infinite reserve does not hide a real magazine");
        foreach (PickupObject.ItemQuality quality in new[] { PickupObject.ItemQuality.SPECIAL, PickupObject.ItemQuality.EXCLUDED })
        {
            detailGun.quality = quality;
            detailGun.priceReads = 0;
            DropInfoGunStatsSignature(detailGun);
            DropInfoRow special = BuildDropInfoRow(new PickupHighlightCandidate { pickup = detailGun }, 310f, 1f);
            Check(detailGun.priceReads == 0 && !special.stats.Contains("买价") && special.stats.Contains("售价 3"),
                "signature and row must not request the unsupported base price: " + quality);
        }
        detailGun.quality = PickupObject.ItemQuality.B;
        int priceSignature = DropInfoGunStatsSignature(detailGun);
        detailGun.price++;
        Check(DropInfoGunStatsSignature(detailGun) != priceSignature, "a normal gun's changed price still invalidates its card");
        Check(row.description.Contains("摘要 等离子球") && row.description.Contains("图鉴 舰对舰作战。完整图鉴"),
            "short summary and native full entry are retained");

        PlayerItem rechargeable = new PlayerItem { consumable = false, roomCooldown = 2, timeCooldown = 5f, damageCooldown = 300f };
        DropInfoRow rechargeableRow = BuildDropInfoRow(new PickupHighlightCandidate { pickup = rechargeable }, 310f, 1f);
        Check(rechargeableRow.stats.EndsWith("\n房间冷却 2 | 时间冷却 5s | 所需伤害 300"),
            "damage recharge uses dealt-damage units while timed cooldown keeps seconds");

        PlayerItem[] activeItems = {
            new PlayerItem { consumable = false, numberOfUses = 500, damageCooldown = 300f }, // Knife Shield, 65
            new PlayerItem { consumable = false, numberOfUses = 0, damageCooldown = 750f },   // Black Hole, 155
            new PlayerItem { consumable = false, numberOfUses = 1, timeCooldown = 1.5f },     // Eitr Shield, 447
            new PlayerItem { consumable = false, numberOfUses = 1 },                          // Jetpack, 106
            new PlayerItem { numberOfUses = 1 },                                              // Medkit, 63
            new PlayerItem { numberOfUses = 3, timeCooldown = 1f },                           // Iron Coin, 272
            new PlayerItem { consumable = false, UsesNumberOfUsesBeforeCooldown = true,
                numberOfUses = 3, damageCooldown = 150f }                                     // Folding Table, 644
        };
        string[] activeLines = { "\n所需伤害 300", "\n所需伤害 750", "\n时间冷却 1.5s", "",
            "\n使用次数 1", "\n使用次数 3 | 时间冷却 1s", "\n使用次数 3 | 所需伤害 150" };
        for (int i = 0; i < activeItems.Length; i++)
        {
            activeItems[i].roomCooldown = 0; // Serialized value for all seven, not the class default of one room.
            DropInfoRow card = BuildDropInfoRow(new PickupHighlightCandidate { pickup = activeItems[i] }, 310f, 1f);
            Check(card.stats == "买价 65 | 售价 7" + activeLines[i], "active item counter and cooldown row " + i);
        }

        // 协同来自原生 AdvancedSynergyDatabase：名称走 GetSynergyString，搭配物分开必需/可选，
        // 是否激活同时看 ActiveExtraSynergies 与原生 SynergyIsActive（手持判定）。
        Gun voidCannon = new Gun { PickupObjectId = 10, EncounterNameOrDisplayName = "真空核心大炮" };
        Gun voidRifle = new Gun { PickupObjectId = 20, EncounterNameOrDisplayName = "虚空突击步枪" };
        Gun voidShotgun = new Gun { PickupObjectId = 21, EncounterNameOrDisplayName = "虚空霰弹枪" };
        PickupObject ductTape = new PassiveItem { PickupObjectId = 30, EncounterNameOrDisplayName = "胶带" };
        PickupObjectDatabase.Items[10] = voidCannon;
        PickupObjectDatabase.Items[20] = voidRifle;
        PickupObjectDatabase.Items[21] = voidShotgun;
        PickupObjectDatabase.Items[30] = ductTape;
        StringTableManager.SynergyNames["#SYN_VOIDCORPS"] = "虚空军团";
        StringTableManager.SynergyNames["#SYN_TAPE"] = "胶带组合";
        AdvancedSynergyEntry corps = new AdvancedSynergyEntry {
            NameKey = "#SYN_VOIDCORPS",
            ActivationStatus = SynergyEntry.SynergyActivation.ACTIVE,
            MandatoryGunIDs = new List<int> { 10 },
            OptionalGunIDs = new List<int> { 20, 21 },
        };
        AdvancedSynergyEntry taped = new AdvancedSynergyEntry {
            NameKey = "#SYN_TAPE",
            ActivationStatus = SynergyEntry.SynergyActivation.ACTIVE,
            MandatoryGunIDs = new List<int> { 10 },
            MandatoryItemIDs = new List<int> { 30 },
        };
        AdvancedSynergyEntry demo = new AdvancedSynergyEntry {
            NameKey = "#SYN_DEMO",
            ActivationStatus = SynergyEntry.SynergyActivation.DEMO,
            MandatoryGunIDs = new List<int> { 10 },
        };
        GameManager.HasInstance = true;
        GameManager.Instance.SynergyManager = new AdvancedSynergyDatabase {
            synergies = new AdvancedSynergyEntry[] { corps, taped, demo } };
        GameManager.Instance.PrimaryPlayer.ActiveExtraSynergies.Clear();
        GameManager.Instance.PrimaryPlayer.ActiveExtraSynergies.Add(0);
        GameManager.Instance.PrimaryPlayer.CurrentGun = voidRifle;
        string synergy = DropInfoSynergyText(voidCannon);
        Console.WriteLine("synergy=" + synergy.Replace("\n", " / "));
        Check(synergy.Contains("协同 虚空军团") && synergy.Contains("任选 虚空突击步枪 / 虚空霰弹枪"),
            "native synergy name and optional pool are shown separately");
        Check(synergy.Contains("已激活"), "held companion gun marks the synergy active");
        Check(synergy.Contains("协同 胶带组合") && synergy.Contains("胶带"), "mandatory companion is listed");
        Check(!synergy.Contains("SYN_DEMO") && !synergy.Contains("DEMO"), "demo synergy is hidden");
        GameManager.Instance.PrimaryPlayer.CurrentGun = null;
        Check(!DropInfoSynergyText(voidCannon).Contains("已激活"),
            "owned but unequipped synergy is not marked active");
        GameManager.Instance.PrimaryPlayer.CurrentGun = voidRifle;
        GameManager.Instance.SynergyManager = null;
        Check(DropInfoSynergyText(voidCannon) == "", "missing synergy database yields no fabricated rows");

        // 超过上限时只列前 6 条，其余计数；不把整页撑爆。
        AdvancedSynergyEntry[] many = new AdvancedSynergyEntry[8];
        for (int i = 0; i < many.Length; i++)
        {
            many[i] = new AdvancedSynergyEntry { NameKey = "#SYN_MANY", ActivationStatus = SynergyEntry.SynergyActivation.ACTIVE,
                MandatoryGunIDs = new List<int> { 10 } };
        }
        StringTableManager.SynergyNames["#SYN_MANY"] = "多重协同";
        GameManager.Instance.SynergyManager = new AdvancedSynergyDatabase { synergies = many };
        string capped = DropInfoSynergyText(voidCannon);
        Check(capped.Contains("更多协同 2"), "synergy list is capped with a hidden count");
        GameManager.Instance.SynergyManager = null;
        GameManager.HasInstance = false;

        nearest = new NetPickup { owner = participantId };
        GameManager.HasInstance = true;
        NetPickup selected = new NetPickup { owner = participantId, position = GameManager.Instance.PrimaryPlayer.CurrentRoom };
        netPickupsByObject = new Dictionary<int, NetPickup> { { 1, nearest }, { 2, selected } };
        selectedPickup = new PickupObject { id = 2 };
        pickupHighlightManual = true;
        shareUsable = true;
        Console.WriteLine("sharing manual=" + pickupHighlightManual + " selected=" + selectedPickup.GetInstanceID() + " owner=" + (selected.owner == participantId) + " claimed=" + selected.claimed + " pending=" + selected.pendingClaim + " active=" + PickupPresentationActive(selected) + " room=" + (selected.position.GetAbsoluteRoom() == GameManager.Instance.PrimaryPlayer.CurrentRoom) + " result=" + (PrivatePickupToShare() == selected));
        Check(PrivatePickupToShare() == selected, "V selection controls F sharing");
        shareUsable = false;
        Check(PrivatePickupToShare() == null && DropInfoShareHintText(selectedPickup) == "",
            "downed/paused gate hides the share prompt for a manual selection");
        shareUsable = true;
        selected.position = new Room();
        Check(PrivatePickupToShare() == null, "manual selection preserves same-room restriction");
        selected.position = GameManager.Instance.PrimaryPlayer.CurrentRoom;
        Check(DropInfoShareHintText(selectedPickup) == "F 共享", "share prompt describes selected item");
        selectedPickup.id = 1;
        Check(DropInfoShareHintText(selectedPickup) == "", "other item does not leave a stale prompt");
        pickupHighlightManual = false;
        Check(PrivatePickupToShare() == nearest, "automatic sharing keeps nearest");
        selectedPickup.id = 2;
        selected.pendingShare = true;
        pickupHighlightManual = true;
        Check(DropInfoShareHintText(selectedPickup) == "共享中", "pending state retained");
        DropInfoRow pendingRow = BuildDropInfoRow(new PickupHighlightCandidate { pickup = selectedPickup }, 310f, 1f);
        Check(pendingRow.note == "我的掉落物" && pendingRow.shareHint == "共享中",
            "pending operation appears only in the live hint, not the ownership body");
        selected.pendingShare = false;
        DropInfoRow ownedRow = BuildDropInfoRow(new PickupHighlightCandidate { pickup = selectedPickup }, 310f, 1f);
        Check(ownedRow.note == "我的掉落物" && ownedRow.shareHint == "F 共享",
            "default ownership body has no duplicate share instruction");
        shareUsable = false;
        Check(ownedRow.note == "我的掉落物" && DropInfoShareHintText(ownedRow.pickup) == "",
            "cached ownership stays descriptive when the live sharing gate closes");
        current.ownerMineShared = "我的掉落物 · {0} 共享";
        current.ownerPendingShare = "我的掉落物 · 共享中";
        DropInfoRow legacyBlockedRow = BuildDropInfoRow(new PickupHighlightCandidate { pickup = selectedPickup }, 310f, 1f);
        Check(legacyBlockedRow.note == "我的掉落物" && legacyBlockedRow.shareHint == "",
            "legacy JSON operation templates cannot leak into blocked ownership text");
        shareUsable = true;
        Check(DropInfoShareHintText(selectedPickup) == "我的掉落物 · F 共享",
            "legacy share template is retained only in the live operation box");
        selected.pendingShare = true;
        Check(DropInfoOwnerNote(selectedPickup) == "我的掉落物"
            && DropInfoShareHintText(selectedPickup) == "我的掉落物 · 共享中",
            "legacy pending template stays out of the ownership body");
        current.ownerMine = "本人物品";
        Check(DropInfoOwnerNote(selectedPickup) == "本人物品", "pure ownership text remains configurable");
        selected.pendingShare = false;
        selected.owner = Guid.Empty;
        Check(DropInfoOwnerNote(selectedPickup) == "已共享 · 任何人都能捡" && DropInfoShareHintText(selectedPickup) == "",
            "published pickup keeps shared ownership and no private operation hint");
        selected.owner = Guid.NewGuid();
        Check(DropInfoOwnerNote(selectedPickup) == "队友掉落物" && DropInfoShareHintText(selectedPickup) == "",
            "teammate pickup keeps its ownership text and no local share hint");
        Console.WriteLine("DROP-INFO-DETAILS checks=" + checks + " failures=0; no Unity or live acceptance");
    }
    public static int Main() { new DropInfoDetailChecks().Run(); return 0; }
}
