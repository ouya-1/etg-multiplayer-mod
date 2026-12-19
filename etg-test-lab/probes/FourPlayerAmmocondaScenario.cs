using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using Dungeonator;
using HarmonyLib;
using EtgMultiplayer;
using UnityEngine;

public sealed partial class FourPlayerScenario
{
    private StringBuilder ammocondaSamples;
    private int ammocondaHeadId = -1;
    private uint ammocondaLastSequence;
    private byte[] ammocondaLastPacket;
    private string ammocondaSamplePhase = "motion";
    private int ammocondaBodyContacts, ammocondaHeadContacts;

    private void InstallAmmocondaProbe()
    {
        ammocondaSamples = new StringBuilder(
            "phase\tsequence\tpart\tx\ty\tdx\tdy\tangle\tsx\tsy\theight\tsprite\tvisible\tflipX\tflipY\n");
        Harmony harmony = new Harmony("com.local.etg.multiplayer.fourtest.ammoconda");
        harmony.Patch(AccessTools.Method(typeof(EtgMultiplayerPlugin), "BroadcastWorldPacket"),
            prefix: new HarmonyMethod(typeof(FourPlayerScenario).GetMethod("ObserveAmmocondaHost")));
        harmony.Patch(AccessTools.Method(typeof(EtgMultiplayerPlugin), "TickReplicaBodyParts"),
            postfix: new HarmonyMethod(typeof(FourPlayerScenario).GetMethod("ObserveAmmocondaClient")));
    }

    private void AppendAmmocondaSprite(uint sequence, int part, tk2dBaseSprite sprite, AIActor head)
    {
        Vector3 position = sprite.transform.position;
        Vector3 offset = position - head.transform.position;
        Vector3 scale = sprite.transform.lossyScale;
        ammocondaSamples.Append(ammocondaSamplePhase).Append('\t').Append(sequence).Append('\t').Append(part);
        foreach (float value in new float[] { position.x, position.y, offset.x, offset.y,
            sprite.transform.eulerAngles.z, scale.x, scale.y, sprite.HeightOffGround })
            ammocondaSamples.Append('\t').Append(value.ToString("R", CultureInfo.InvariantCulture));
        ammocondaSamples.Append('\t').Append(sprite.spriteId)
            .Append('\t').Append(sprite.renderer.enabled && sprite.gameObject.activeInHierarchy ? 1 : 0)
            .Append('\t').Append(sprite.FlipX ? 1 : 0).Append('\t').Append(sprite.FlipY ? 1 : 0).Append('\n');
    }

    public static void ObserveAmmocondaHost(byte[] packet)
    {
        FourPlayerScenario test = activeScenario;
        if (test == null || test.role != "A" || test.ammocondaSamples == null
            || packet == null || packet.Length < BossPartsWire.HeaderSize
            || packet[4] != BossPartsWire.MsgBossParts) return;
        int id = BitConverter.ToUInt16(packet, 12);
        if (id != test.ammocondaHeadId || !test.Map("enemyStates").Contains(id)) return;
        AIActor actor = Value<AIActor>(test.Map("enemyStates")[id], "actor");
        if (actor == null) return;
        uint sequence = BitConverter.ToUInt32(packet, 8);
        int part = 0;
        BashelliskHeadController head = actor.GetComponent<BashelliskHeadController>();
        foreach (BashelliskSegment segment in head.Body)
            if (segment != null && segment != head && segment.sprite != null)
                test.AppendAmmocondaSprite(sequence, part++, segment.sprite, actor);
    }

    public static void ObserveAmmocondaClient()
    {
        FourPlayerScenario test = activeScenario;
        if (test == null || test.role == "A" || test.ammocondaSamples == null) return;
        IDictionary frames = test.Map("replicaBodyFrames");
        if (!frames.Contains(test.ammocondaHeadId) || !test.Map("enemyStates").Contains(test.ammocondaHeadId)) return;
        object frame = frames[test.ammocondaHeadId];
        uint sequence = Value<uint>(frame, "sequence");
        if (test.ammocondaLastSequence == sequence) return;
        test.ammocondaLastSequence = sequence;
        test.ammocondaLastPacket = (byte[])Value<byte[]>(frame, "packet").Clone();
        AIActor actor = Value<AIActor>(test.Map("enemyStates")[test.ammocondaHeadId], "actor");
        if (actor == null) return;
        IList parts = Value<IList>(frame, "parts");
        for (int i = 0; i < parts.Count; i++)
        {
            tk2dSprite sprite = Value<tk2dSprite>(parts[i], "sprite");
            if (sprite != null) test.AppendAmmocondaSprite(sequence, i, sprite, actor);
        }
    }

    private int AmmocondaPartCount(AIActor actor)
    {
        if (role == "A") return actor.GetComponent<BashelliskHeadController>().Body.Count - 1;
        IDictionary frames = Map("replicaBodyFrames");
        return !frames.Contains(ammocondaHeadId) ? -1
            : Value<IList>(frames[ammocondaHeadId], "parts").Count;
    }

    private List<tk2dBaseSprite> AmmocondaSprites(AIActor actor)
    {
        List<tk2dBaseSprite> sprites = new List<tk2dBaseSprite>();
        sprites.Add(actor.sprite);
        if (role == "A")
        {
            BashelliskHeadController head = actor.GetComponent<BashelliskHeadController>();
            foreach (BashelliskSegment segment in head.Body)
                if (segment != null && segment != head && segment.sprite != null) sprites.Add(segment.sprite);
        }
        else
            foreach (object part in Value<IList>(Map("replicaBodyFrames")[ammocondaHeadId], "parts"))
                sprites.Add(Value<tk2dSprite>(part, "sprite"));
        return sprites;
    }

    private IEnumerator FrameAmmocondaPose(AIActor actor)
    {
        string path = Path.Combine(root, "ammoconda-camera.tsv");
        if (role == "A")
        {
            Bounds bounds = actor.sprite.renderer.bounds;
            foreach (tk2dBaseSprite sprite in AmmocondaSprites(actor)) bounds.Encapsulate(sprite.renderer.bounds);
            Camera camera = GameManager.Instance.MainCameraController.GetComponent<Camera>();
            float halfHeight = Mathf.Max(bounds.extents.y + 2f, (bounds.extents.x + 2f) / camera.aspect);
            float zoom = Mathf.Min(1f, camera.orthographicSize / halfHeight);
            File.WriteAllText(path, bounds.center.x.ToString("R", CultureInfo.InvariantCulture) + "\t"
                + bounds.center.y.ToString("R", CultureInfo.InvariantCulture) + "\t"
                + zoom.ToString("R", CultureInfo.InvariantCulture));
        }
        yield return WaitFor("authority camera framing for visual body comparison",
            delegate { return File.Exists(path); }, 10f);
        if (failed) yield break;
        string[] values = File.ReadAllText(path).Split('\t');
        CameraController controller = GameManager.Instance.MainCameraController;
        controller.SetManualControl(true, false);
        controller.OverridePosition = new Vector3(float.Parse(values[0], CultureInfo.InvariantCulture),
            float.Parse(values[1], CultureInfo.InvariantCulture), 0f);
        controller.SetZoomScaleImmediate(float.Parse(values[2], CultureInfo.InvariantCulture));
        yield return YieldUnscaled(1f);
        Camera view = controller.GetComponent<Camera>();
        bool contained = true;
        foreach (tk2dBaseSprite sprite in AmmocondaSprites(actor))
        {
            if (sprite == null || !sprite.renderer.enabled) { contained = false; continue; }
            Bounds bounds = sprite.renderer.bounds;
            Vector3 min = view.WorldToViewportPoint(bounds.min), max = view.WorldToViewportPoint(bounds.max);
            if (min.x < 0.02f || min.y < 0.02f || max.x > 0.98f || max.y > 0.98f) contained = false;
        }
        Check(contained, "the head and every body sprite are visible in the shared comparison viewport");
        yield return BossBarrier("ammoconda-camera-framed");
    }

    private double AmmocondaDamageForSlot(int slot)
    {
        return Map("runStats").Contains(slot) ? Value<double>(Map("runStats")[slot], "damageDealt") : 0d;
    }

    private IEnumerator FireAmmocondaBody(AIActor actor, SpeculativeRigidbody target)
    {
        PlayerController player = GameManager.Instance.PrimaryPlayer;
        Gun gun = player.inventory.AddGunToInventory(PickupObjectDatabase.GetById(38) as Gun, true);
        Check(gun != null, "body-hit probe equips a native single-projectile gun");
        if (failed) yield break;
        Vector2 center = target.HitboxPixelCollider.UnitCenter;
        bool clear = false;
        for (int n = 0; n < 16; n++)
        {
            Vector2 direction = BraveMathCollege.DegreesToVector(n * 22.5f);
            Vector2 spot = center + direction * 5f;
            IntVector2 cell = spot.ToIntVector2(VectorConversions.Floor);
            Dungeon dungeon = GameManager.Instance.Dungeon;
            if (!dungeon.data.CheckInBounds(cell) || dungeon.data[cell].type != CellType.FLOOR
                || CombatLineBlocked(spot, center)
                || Vector2.Distance(spot, actor.specRigidbody.UnitCenter) < 4f) continue;
            player.WarpToPoint(spot, false, true);
            player.specRigidbody.Velocity = Vector2.zero;
            yield return null;
            AimGunAt(player, gun, center);
            if (!gun.IsGunBlocked() && !CombatLineBlocked(gun.barrelOffset.position.XY(), center))
            {
                clear = true;
                break;
            }
        }
        Check(clear, "body-hit probe has a clear native firing line away from the head");
        if (failed) yield break;
        Action<Projectile, float> observe = delegate(Projectile shot, float chance)
        {
            Log("AMMOCONDA-PROJECTILE owner=" + shot.OwnerName + " start=" + shot.transform.position
                + " damage=" + shot.baseData.damage + " gun=" + gun.PickupObjectId);
            StartCoroutine(LogCombatTrajectory(shot));
            shot.OnDestruction += delegate(Projectile projectile)
            {
                Log("AMMOCONDA-SHOT-END position=" + projectile.transform.position
                    + " bodyContacts=" + ammocondaBodyContacts + " headContacts=" + ammocondaHeadContacts);
            };
            shot.specRigidbody.OnPreRigidbodyCollision += delegate(SpeculativeRigidbody mine,
                PixelCollider mineCollider, SpeculativeRigidbody other, PixelCollider otherCollider)
            {
                Log("AMMOCONDA-PRECONTACT name=" + other.name + " layer=" + otherCollider.CollisionLayer
                    + " sharedHealth=" + (other.healthHaver == actor.healthHaver));
            };
            shot.OnHitEnemy += delegate(Projectile projectile, SpeculativeRigidbody body, bool killed)
            {
                Log("AMMOCONDA-ANY-CONTACT body=" + body.name + " sharedHealth="
                    + (body.healthHaver == actor.healthHaver));
                if (body.healthHaver != actor.healthHaver) return;
                if (body == actor.specRigidbody) ammocondaHeadContacts++;
                else ammocondaBodyContacts++;
                Log("AMMOCONDA-CONTACT body=" + body.name + " head=" + (body == actor.specRigidbody));
            };
        };
        player.PostProcessProjectile += observe;
        try
        {
            ProjectileData data = new ProjectileData();
            data.SetAll(gun.DefaultModule.projectiles[0].baseData);
            data.damage = 6f; data.force = 0f; data.speed = 25f;
            gun.DefaultModule.angleVariance = 0f;
            gun.ClearCooldowns();
            gun.ClearReloadData();
            Log("AMMOCONDA-AIM muzzle=" + gun.barrelOffset.position + " center=" + center
                + " angle=" + gun.CurrentAngle + " bodyEnabled=" + target.enabled
                + " collide=" + target.CollideWithOthers + " hittable="
                + Value<bool>(Map("enemyStates")[ammocondaHeadId], "hittable"));
            Log("AMMOCONDA-FIRE " + gun.Attack(data) + " target=" + target.name + " center=" + center);
            yield return WaitFor("native projectile physically hits an Ammoconda body segment", delegate
            {
                return ammocondaBodyContacts > 0 || ammocondaHeadContacts > 0;
            }, 5f);
        }
        finally { player.PostProcessProjectile -= observe; }
        if (ammocondaBodyContacts == 0 && ammocondaHeadContacts == 0)
        {
            Log("AMMOCONDA-MISS target=" + target.HitboxPixelCollider.UnitCenter
                + " bodyEnabled=" + target.enabled + " collide=" + target.CollideWithOthers);
            yield return Capture("ammoconda-body-miss-" + role);
        }
        Check(ammocondaBodyContacts == 1 && ammocondaHeadContacts == 0,
            "one native projectile contacts the body, never the head");
    }

    private IEnumerator VerifyAmmocondaBodyHits(AIActor actor)
    {
        List<tk2dBaseSprite> sprites = AmmocondaSprites(actor);
        SpeculativeRigidbody target = null;
        float farthest = 0f;
        int hitboxes = 0;
        for (int i = 1; i < sprites.Count; i++)
        {
            SpeculativeRigidbody body = sprites[i].GetComponent<SpeculativeRigidbody>();
            if (body == null || body.HitboxPixelCollider == null || !body.enabled
                || !body.CollideWithOthers || body.healthHaver != actor.healthHaver) continue;
            hitboxes++;
            float distance = (body.UnitCenter - actor.specRigidbody.UnitCenter).sqrMagnitude;
            if (distance > farthest) { target = body; farthest = distance; }
            if (role != "A")
                Check(body.GetComponent<BashelliskBodyController>() == null
                    && body.GetComponent<BehaviorSpeculator>() == null,
                    "replicated body hitbox does not run native body AI");
        }
        Check(hitboxes == sprites.Count - 1 && target != null && farthest > 9f,
            "every body segment has a native-shaped hitbox sharing the head health");
        if (failed) yield break;
        File.WriteAllText(Path.Combine(directory, "ammoconda-body-hits.tsv"),
            "shooter\tbefore\tafter\tcredited\tbodyContacts\theadContacts\n");
        foreach (string shooter in new string[] { "B", "C", "D", "A" })
        {
            int slot = Array.IndexOf(Roles, shooter);
            double before = AmmocondaDamageForSlot(slot);
            float healthBefore = actor.healthHaver.GetCurrentHealth();
            yield return BossBarrier("ammoconda-body-ready-" + shooter);
            if (failed) yield break;
            if (role == shooter) yield return FireAmmocondaBody(actor, target);
            if (failed) yield break;
            yield return WaitFor("body damage is credited to " + shooter + " on every peer", delegate
            {
                return AmmocondaDamageForSlot(slot) > before;
            }, 12f);
            if (failed) yield break;
            double credited = AmmocondaDamageForSlot(slot) - before;
            if (role == "A")
                Check(Math.Abs(healthBefore - actor.healthHaver.GetCurrentHealth() - credited) < 0.02,
                    shooter + " body-hit credit equals actual authority health loss");
            if (role == shooter && role != "A")
                yield return WaitFor("body-hit request is acknowledged without a duplicate application",
                    delegate { return Map("pendingEnemyHits").Count == 0; }, 6f);
            using (StreamWriter file = new StreamWriter(Path.Combine(directory, "ammoconda-body-hits.tsv"), true))
                file.WriteLine(shooter + "\t" + healthBefore.ToString("R", CultureInfo.InvariantCulture)
                    + "\t" + actor.healthHaver.GetCurrentHealth().ToString("R", CultureInfo.InvariantCulture)
                    + "\t" + credited.ToString("R", CultureInfo.InvariantCulture)
                    + "\t" + ammocondaBodyContacts + "\t" + ammocondaHeadContacts);
            yield return BossBarrier("ammoconda-body-done-" + shooter);
            if (failed) yield break;
        }
    }

    private IEnumerator RunAmmocondaNativeProfile(string key)
    {
        AIActor prefab = ResolveBossPrefab("Bashellisk");
        Check(prefab != null, "Ammoconda native prefab resolves");
        if (failed) yield break;
        string guid = prefab.EnemyGuid;
        string[] guids = { guid };
        string[] hints = { "bashellisk", "ammoconda" };
        bossCaseArenaMode = 1;
        bossCaseArenaFightSeconds = 25;
        yield return BossCaseArenaAgreeOnRoom("ammoconda", GlobalDungeonData.ValidTilesets.GUNGEON,
            hints, hints, hints, guids);
        if (failed) yield break;
        PlayerController player = GameManager.Instance.PrimaryPlayer;
        player.ClearInputOverride("etgm-four-test");
        BossCaseArenaKeepAlive();
        yield return GameplayDescend(player, delegate { BossCaseArenaArm(); });
        if (failed) yield break;
        yield return BossCaseArenaHoldFloor(2, GlobalDungeonData.ValidTilesets.GUNGEON, "ammoconda-floor2");
        if (failed) yield break;
        RoomHandler room = BossCaseArenaAuditFloor(2, GlobalDungeonData.ValidTilesets.GUNGEON, guids);
        if (failed) yield break;
        yield return BossBarrier("ammoconda-floor-ready");
        if (failed) yield break;
        yield return BossCaseArenaEnter(room, guids, "ammoconda");
        if (failed) yield break;
        AIActor actor = AlternateBossActor(guid);
        Check(actor != null && actor.GetComponent<BashelliskHeadController>() != null, "native Ammoconda head is live");
        if (failed) yield break;
        foreach (DictionaryEntry entry in Map("enemyStates"))
            if (Value<AIActor>(entry.Value, "actor") == actor) ammocondaHeadId = (int)entry.Key;
        Check(ammocondaHeadId >= 0, "native Ammoconda has a network entity ID");
        InstallAmmocondaProbe();
        yield return WaitFor("native Ammoconda body appears", delegate { return AmmocondaPartCount(actor) > 0; }, 15f);
        if (failed) yield break;
        int initialCount = AmmocondaPartCount(actor);
        yield return BossBarrier("ammoconda-motion-start");
        if (failed) yield break;
        List<float> frameMs = new List<float>();
        float until = Time.unscaledTime + 25f;
        while (Time.unscaledTime < until)
        {
            BossCaseArenaKeepAlive();
            frameMs.Add(Time.unscaledDeltaTime * 1000f);
            if (BossIsDead(actor)) break;
            yield return null;
        }
        File.WriteAllText(Path.Combine(directory, "ammoconda-motion.tsv"), ammocondaSamples.ToString());
        Check(!BossIsDead(actor), "Ammoconda stays alive throughout the motion sample");
        yield return Capture("ammoconda-moving");
        yield return BossBarrier("ammoconda-motion-done");
        if (failed) yield break;
        // Invoke the native growth operation on the authority; no client parts
        // are manufactured by this test. This isolates growth replication.
        if (role == "A")
        {
            int before = AmmocondaPartCount(actor);
            actor.GetComponent<BashelliskHeadController>().Grow();
            File.WriteAllText(Path.Combine(root, "ammoconda-grown.txt"), (before + 1).ToString());
        }
        yield return WaitFor("native growth replicates to every body", delegate
        {
            string path = Path.Combine(root, "ammoconda-grown.txt");
            return File.Exists(path) && AmmocondaPartCount(actor) == int.Parse(File.ReadAllText(path));
        }, 15f);
        if (failed) yield break;
        int grownCount = AmmocondaPartCount(actor);
        Check(grownCount > initialCount, "Ammoconda grows beyond its initial body length");
        yield return BossBarrier("ammoconda-grown");
        if (failed) yield break;
        if (role == "A")
        {
            actor.behaviorSpeculator.InterruptAndDisable();
            actor.specRigidbody.Velocity = Vector2.zero;
            actor.BehaviorVelocity = Vector2.zero;
            BashelliskHeadController head = actor.GetComponent<BashelliskHeadController>();
            head.enabled = false;
            foreach (BashelliskSegment segment in head.Body)
            {
                segment.aiAnimator.enabled = false;
                segment.spriteAnimator.enabled = false;
                segment.specRigidbody.Velocity = Vector2.zero;
            }
        }
        yield return BossBarrier("ammoconda-pose-frozen");
        ammocondaSamplePhase = "stable";
        yield return YieldUnscaled(2f);
        yield return FrameAmmocondaPose(actor);
        if (failed) yield break;
        yield return Capture("ammoconda-grown-stable");
        File.WriteAllText(Path.Combine(directory, "ammoconda-parts.tsv"), ammocondaSamples.ToString());
        yield return BossBarrier("ammoconda-pose-captured");
        if (failed) yield break;
        yield return VerifyAmmocondaBodyHits(actor);
        if (failed) yield break;
        if (role == "A")
            actor.healthHaver.ApplyDamage(1000000f, Vector2.up, "etgm-ammoconda-clear",
                CoreDamageTypes.None, DamageCategory.Unstoppable, true, null, true);
        WriteAltBossStutter(key, frameMs, guid);
        yield return WaitFor("native Ammoconda dies", delegate { return BossIsDead(AlternateBossActor(guid)); }, 30f);
        WriteAltBossStutter(key, frameMs, guid);
        if (failed) yield break;
        if (role != "A")
        {
            yield return WaitFor("Ammoconda body frame is retired after death",
                delegate { return !Map("replicaBodyFrames").Contains(ammocondaHeadId); }, 15f);
            if (ammocondaLastPacket != null)
                typeof(EtgMultiplayerPlugin).GetMethod("HandleBossParts", Hidden)
                    .Invoke(mod, new object[] { ammocondaLastPacket });
            yield return null;
            Check(!Map("replicaBodyFrames").Contains(ammocondaHeadId),
                "late body packet cannot resurrect a dead Ammoconda");
            Check(GameObject.Find("EtgmBossPart_" + ammocondaHeadId + "_0") == null,
                "Ammoconda leaves no detached body sprite after death");
        }
        yield return Capture("ammoconda-dead");
        yield return BossBarrier("ammoconda-complete");
    }
}
