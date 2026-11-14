    void Check(bool value, string what) { checks++; if (!value) throw new Exception(what); }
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
        gun.DefaultModule.projectiles.Add(Bullet(6, 25));
        damage = DropInfoGunDamageText(gun.DefaultModule, out total);
        Check(damage == "10/6 爆炸 25" && total == 16f, "multiple projectiles and real explosion");
        Check(Near(DropInfoEstimatedDps(gun), 16f * gun.DefaultModule.GetEstimatedShotsPerSecond(2f)), "all projectiles contribute to DPS");

        Gun beam = new Gun { DefaultModule = Module(40), AdjustedReloadTime = 2f };
        beam.DefaultModule.shootStyle = ProjectileModule.ShootStyle.Beam;
        DropInfoGunDamageText(beam.DefaultModule, out total);
        Check(Near(DropInfoEstimatedDps(beam), 40f) && total == 40f,
            "beam damage is per second, not a shot cadence");
        GameManager.HasInstance = true;
        GameManager.Instance.PrimaryPlayer.stats.Rate = 2f;
        Check(Near(DropInfoEstimatedDps(beam), 80f), "beam actual rate-of-fire multiplier");
        beam.DefaultModule.projectiles.Add(Bullet(20));
        Check(Near(DropInfoEstimatedDps(beam), 60f), "random beams use average actual damage");
        GameManager.HasInstance = false;

        Gun charged = new Gun { DefaultModule = Module(0), AdjustedReloadTime = 1f };
        charged.DefaultModule.shootStyle = ProjectileModule.ShootStyle.Charged;
        charged.DefaultModule.projectiles.Clear();
        charged.DefaultModule.chargeProjectiles.Add(new ProjectileModule.ChargeProjectile { Projectile = Bullet(3) });
        charged.DefaultModule.chargeProjectiles.Add(new ProjectileModule.ChargeProjectile { Projectile = Bullet(10) });
        DropInfoGunDamageText(charged.DefaultModule, out total);
        Check(total == 10f, "charged estimate uses full charge, not every tier on every pull");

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
        Gun detailGun = new Gun { DefaultModule = Module(10), AdjustedReloadTime = 2f, trackable = new EncounterTrackable() };
        DropInfoRow row = BuildDropInfoRow(new PickupHighlightCandidate { pickup = detailGun }, 310f, 1f);
        Console.WriteLine("card stats=" + row.stats);
        Check(row.type.Contains("枪械") && row.type.Contains("点射"), "actual type and style are built");
        Check(row.stats.Contains("类别 爆炸") && row.stats.Contains("DPS 20")
            && row.stats.Contains("伤害 10") && row.stats.Contains("弹匣 4")
            && row.stats.Contains("备弹 120") && row.stats.Contains("换弹 2s")
            && row.stats.Contains("买价 65") && row.stats.Contains("售价 7"), "complete actual stats row");
        Check(row.description.Contains("摘要 等离子球") && row.description.Contains("图鉴 舰对舰作战。完整图鉴"),
            "short summary and native full entry are retained");

        nearest = new NetPickup { owner = participantId };
        GameManager.HasInstance = true;
        NetPickup selected = new NetPickup { owner = participantId, position = GameManager.Instance.PrimaryPlayer.CurrentRoom };
        netPickupsByObject = new Dictionary<int, NetPickup> { { 1, nearest }, { 2, selected } };
        selectedPickup = new PickupObject { id = 2 };
        pickupHighlightManual = true;
        Console.WriteLine("sharing manual=" + pickupHighlightManual + " selected=" + selectedPickup.GetInstanceID() + " owner=" + (selected.owner == participantId) + " claimed=" + selected.claimed + " pending=" + selected.pendingClaim + " active=" + PickupPresentationActive(selected) + " room=" + (selected.position.GetAbsoluteRoom() == GameManager.Instance.PrimaryPlayer.CurrentRoom) + " result=" + (PrivatePickupToShare() == selected));
        Check(PrivatePickupToShare() == selected, "V selection controls F sharing");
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
        Console.WriteLine("DROP-INFO-DETAILS checks=" + checks + " failures=0; no Unity or live acceptance");
    }
    public static int Main() { new DropInfoDetailChecks().Run(); return 0; }
}
