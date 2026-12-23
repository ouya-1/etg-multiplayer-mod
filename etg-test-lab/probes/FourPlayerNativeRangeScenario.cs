using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using Dungeonator;
using EtgMultiplayer;
using HarmonyLib;
using UnityEngine;

public sealed partial class FourPlayerScenario
{
    private sealed class NativeRangeTrack
    {
        public Projectile Projectile;
        public Vector2 Origin;
        public float Range, Speed, Damage, Born, MaxDistance;
        public uint Id;
        public int EnemyHits;
        public bool Child, SkipBeforeCapture, PlayerHook, Destroyed, Collision, TileCollision;
    }

    private sealed class NativeRangeCase
    {
        public string Name, Shooter;
        public int Gun;
        public bool Secondary, Scanner, ManualEnd, OtherRoom, EnemyHit;
    }

    private readonly Dictionary<Projectile, NativeRangeTrack> nativeRangeTracks =
        new Dictionary<Projectile, NativeRangeTrack>();
    private bool nativeRangeArmed;
    private int nativeRangeOwner, nativeRangeFlightDrops, nativeRangeEndDrops;
    private static readonly FieldInfo NativeRangeDistance = AccessTools.Field(typeof(Projectile), "m_distanceElapsed");

    public static void ObserveNativeRangeCapture(Projectile projectile)
    {
        FourPlayerScenario test = activeScenario;
        if (test == null || !test.nativeRangeArmed || projectile == null
            || projectile.Owner != ScenarioOracle.Player() || test.nativeRangeTracks.ContainsKey(projectile)) return;
        NativeRangeTrack track = new NativeRangeTrack
        {
            Projectile = projectile, Origin = projectile.transform.position,
            Range = projectile.baseData.range, Speed = projectile.baseData.speed, Damage = projectile.baseData.damage,
            Born = Time.realtimeSinceStartup, Child = projectile.SpawnedFromOtherPlayerProjectile,
            SkipBeforeCapture = projectile.SkipDistanceElapsedCheck
        };
        test.nativeRangeTracks.Add(projectile, track);
        projectile.OnDestruction += delegate(Projectile ending) { track.Destroyed = true; };
        projectile.OnHitEnemy += delegate(Projectile shot, SpeculativeRigidbody body, bool killed)
        {
            AIActor actor = body == null ? null : body.GetComponent<AIActor>();
            if (actor != null && actor.EnemyGuid == CombatEnemyGuid) track.EnemyHits++;
        };
    }

    public static void ObserveNativeRangeDestruction(Projectile __instance, CollisionData lcr)
    {
        FourPlayerScenario test = activeScenario;
        NativeRangeTrack track;
        if (test == null || !test.nativeRangeArmed || __instance == null
            || !test.nativeRangeTracks.TryGetValue(__instance, out track)) return;
        track.MaxDistance = Mathf.Max(track.MaxDistance, (float)NativeRangeDistance.GetValue(__instance));
        track.Collision |= lcr != null;
        track.TileCollision |= lcr != null && lcr.OtherRigidbody == null;
    }

    public static void ObserveNativeRangePlayerHook(Projectile p)
    {
        ObserveNativeRangeCapture(p);
        FourPlayerScenario test = activeScenario;
        NativeRangeTrack track;
        if (test != null && p != null && test.nativeRangeTracks.TryGetValue(p, out track)) track.PlayerHook = true;
    }

    public static bool DropNativeRangePacket(byte[] data)
    {
        FourPlayerScenario test = activeScenario;
        if (test == null || !test.nativeRangeArmed || data == null || data.Length < 8
            || data[5] != test.nativeRangeOwner) return true;
        if (data[4] == 0x77 && test.nativeRangeFlightDrops == 0)
        { test.nativeRangeFlightDrops++; return false; }
        if (data[4] == 0x78 && test.nativeRangeEndDrops == 0)
        { test.nativeRangeEndDrops++; return false; }
        return true;
    }

    public static bool DropNativeRangeRelay(byte[] packet)
    {
        return DropNativeRangePacket(packet);
    }

    private static bool NativeRangeAlive(Projectile projectile)
    {
        return projectile != null && projectile.gameObject.activeInHierarchy && projectile.Owner != null;
    }

    private static Projectile NativeRangeBase(Gun gun)
    {
        return gun != null && gun.DefaultModule != null && gun.DefaultModule.projectiles != null
            && gun.DefaultModule.projectiles.Count > 0 ? gun.DefaultModule.projectiles[0] : null;
    }

    private static bool NativeRangePlain(Gun gun, Projectile projectile)
    {
        return gun != null && projectile != null && projectile.GetType() == typeof(Projectile)
            && projectile.GetComponent<BeamController>() == null
            && projectile.GetComponent<SpawnProjModifier>() == null
            && projectile.GetComponent<BounceProjModifier>() == null
            && projectile.GetComponent<HomingModifier>() == null
            && !projectile.baseData.UsesCustomAccelerationCurve && projectile.baseData.damping == 0f
            && gun.DefaultModule.shootStyle != ProjectileModule.ShootStyle.Charged
            && projectile.baseData.range >= 5f && projectile.baseData.range <= 35f
            && projectile.baseData.speed >= 3f && projectile.baseData.speed <= 35f;
    }

    private List<NativeRangeCase> NativeRangeCases()
    {
        Gun slow = null, distant = null, secondary = null;
        StringBuilder catalog = new StringBuilder("gun\tname\tprojectile\trange\tspeed\tchild\tflightCooldown\tprefabSkip\n");
        foreach (PickupObject pickup in PickupObjectDatabase.Instance.Objects)
        {
            Gun gun = pickup as Gun;
            Projectile projectile = NativeRangeBase(gun);
            if (projectile == null) continue;
            catalog.Append(gun.PickupObjectId).Append('\t').Append(gun.name).Append('\t').Append(projectile.name)
                .Append('\t').Append(RangeFmt(projectile.baseData.range)).Append('\t').Append(RangeFmt(projectile.baseData.speed))
                .Append("\t0\t0\t").Append(projectile.SkipDistanceElapsedCheck ? 1 : 0).Append('\n');
            if (NativeRangePlain(gun, projectile))
            {
                if (projectile.baseData.speed <= 12f && projectile.baseData.range / projectile.baseData.speed <= 8f
                    && (slow == null || projectile.baseData.speed < NativeRangeBase(slow).baseData.speed)) slow = gun;
                if (projectile.baseData.range >= 25f
                    && (distant == null || projectile.baseData.range > NativeRangeBase(distant).baseData.range)) distant = gun;
            }
            SpawnProjModifier spawner = projectile.GetComponent<SpawnProjModifier>();
            if (spawner == null || !spawner.spawnProjectilesInFlight || spawner.projectileToSpawnInFlight == null) continue;
            Projectile child = spawner.projectileToSpawnInFlight;
            catalog.Append(gun.PickupObjectId).Append('\t').Append(gun.name).Append('\t').Append(child.name)
                .Append('\t').Append(RangeFmt(child.baseData.range)).Append('\t').Append(RangeFmt(child.baseData.speed))
                .Append("\t1\t").Append(RangeFmt(spawner.inFlightSpawnCooldown)).Append('\t')
                .Append(child.SkipDistanceElapsedCheck ? 1 : 0).Append('\n');
            if (child.GetType() == typeof(Projectile) && child.GetComponent<BeamController>() == null
                && child.baseData.range >= 2f && child.baseData.range <= 20f && child.baseData.speed >= 3f
                && child.baseData.speed <= 25f && spawner.inFlightSpawnCooldown <= 1f
                && gun.DefaultModule.shootStyle != ProjectileModule.ShootStyle.Charged
                && (secondary == null || gun.PickupObjectId == 92)) secondary = gun;
        }
        File.WriteAllText(Path.Combine(directory, "native-range-catalog.tsv"), catalog.ToString());
        Check(slow != null && distant != null && secondary != null,
            "native database supplies slow, long-range and in-flight secondary representatives");
        if (failed) return new List<NativeRangeCase>();
        return new List<NativeRangeCase>
        {
            new NativeRangeCase { Name = "single-host", Shooter = "A", Gun = 56 },
            new NativeRangeCase { Name = "active-end", Shooter = "B", Gun = 56, ManualEnd = true },
            new NativeRangeCase { Name = "volley", Shooter = "C", Gun = 1 },
            new NativeRangeCase { Name = "slow", Shooter = "D", Gun = slow.PickupObjectId },
            new NativeRangeCase { Name = "long-other-room", Shooter = "A", Gun = distant.PickupObjectId, OtherRoom = true },
            new NativeRangeCase { Name = "secondary", Shooter = "B", Gun = secondary.PickupObjectId, Secondary = true, ManualEnd = true },
            new NativeRangeCase { Name = "scanner-native-spawn", Shooter = "C", Gun = 56, Scanner = true, ManualEnd = true }
        };
    }

    private static string RangeFmt(float value) { return value.ToString("R", CultureInfo.InvariantCulture); }

    private IEnumerator RunNativeRangeScenario()
    {
        string assets = Argument(Environment.GetCommandLineArgs(), "-etgm-native-range-assets");
        Check(!string.IsNullOrEmpty(assets) && Directory.Exists(assets), "native-range assets supplied by the runner");
        if (failed) yield break;
        TestDungeonAssets.DirectoryPath = assets;
        TestDungeonFactory.Layout = "probe";
        TestDungeonFactory.Enabled = true;
        TestDungeonFactory.DumpNativeFlow = false;
        TestDungeonFactory.TraceSink = Log;
        TestDungeonFactory.Install();
        Harmony observer = new Harmony("com.local.etg.multiplayer.fourtest.nativerange");
        observer.Patch(AccessTools.Method(typeof(EtgMultiplayerPlugin), "CaptureLocalPlayerShot"),
            prefix: new HarmonyMethod(typeof(FourPlayerScenario).GetMethod("ObserveNativeRangeCapture")));
        observer.Patch(AccessTools.Method(typeof(EtgMultiplayerPlugin), "PlayerShotCreated"),
            prefix: new HarmonyMethod(typeof(FourPlayerScenario).GetMethod("ObserveNativeRangePlayerHook")));
        observer.Patch(AccessTools.Method(typeof(Projectile), "HandleDestruction"),
            prefix: new HarmonyMethod(typeof(FourPlayerScenario).GetMethod("ObserveNativeRangeDestruction")));
        observer.Patch(AccessTools.Method(typeof(EtgMultiplayerPlugin), "HandleWorldPacket"),
            prefix: new HarmonyMethod(typeof(FourPlayerScenario).GetMethod("DropNativeRangePacket")));
        observer.Patch(AccessTools.Method(typeof(EtgMultiplayerPlugin), "RelayPlayerShotPacket"),
            prefix: new HarmonyMethod(typeof(FourPlayerScenario).GetMethod("DropNativeRangeRelay")));
        yield return RunFoyerScenario();
        if (failed) yield break;
        Check(TestDungeonFactory.Generations > 0 && ScenarioOracle.Room("T01") != null,
            "native generator produced the hash-verified 64-cell range room");
        if (failed) yield break;
        if (Argument(Environment.GetCommandLineArgs(), "-etgm-four-scenario") == "native-cleanup")
        {
            yield return RunNativeCleanupScenario();
            yield break;
        }
        List<NativeRangeCase> cases = NativeRangeCases();
        if (failed) yield break;
        foreach (NativeRangeCase item in cases)
        {
            yield return RunNativeRangeCase(item);
            if (failed) yield break;
            if (File.Exists(Path.Combine(root, "native-range-failed.txt")))
            {
                Check(false, "another process failed native-range validation");
                yield break;
            }
        }
        yield return BossBarrier("native-range-complete");
    }

    private tk2dBaseSprite NativeRangeVisual(int owner, uint id, NativeRangeTrack native,
        out Vector2 position, out float distance, out uint sequence, out float age)
    {
        position = Vector2.zero; distance = 0f; sequence = 0; age = 0f;
        if (owner == Field<byte>("mySlot"))
        {
            if (native == null || !NativeRangeAlive(native.Projectile)) return null;
            Projectile projectile = native.Projectile;
            position = projectile.transform.position;
            distance = (float)NativeRangeDistance.GetValue(projectile);
            native.MaxDistance = Mathf.Max(native.MaxDistance, distance);
            sequence = (uint)Time.frameCount;
            return ShotSprite(projectile);
        }
        ulong key = ((ulong)(uint)owner << 32) | id;
        object shot = Map("teammateShots")[key];
        if (shot == null) return null;
        object frame = Value<object>(shot, "frame");
        position = Value<Vector3>(frame, "position");
        sequence = Value<uint>(frame, "sequence");
        age = Time.unscaledTime - Value<float>(frame, "lastPacket");
        return Value<tk2dSprite>(shot, "visual");
    }

    // Two renders in one frame isolate this renderer without sending a hidden flag.
    private int NativeRangePixels(Renderer renderer)
    {
        Camera camera = GameManager.Instance.MainCameraController.Camera;
        RenderTexture savedTarget = camera.targetTexture, savedActive = RenderTexture.active;
        RenderTexture target = RenderTexture.GetTemporary(Screen.width, Screen.height, 24);
        Texture2D image = new Texture2D(Screen.width, Screen.height, TextureFormat.RGB24, false);
        bool enabled = renderer.enabled;
        try
        {
            camera.targetTexture = target;
            camera.Render();
            RenderTexture.active = target;
            image.ReadPixels(new Rect(0, 0, Screen.width, Screen.height), 0, 0);
            image.Apply();
            Color32[] visible = image.GetPixels32();
            renderer.enabled = false;
            camera.Render();
            RenderTexture.active = target;
            image.ReadPixels(new Rect(0, 0, Screen.width, Screen.height), 0, 0);
            image.Apply();
            Color32[] hidden = image.GetPixels32();
            int changed = 0;
            for (int i = 0; i < visible.Length; i++)
                if (Math.Abs(visible[i].r - hidden[i].r) + Math.Abs(visible[i].g - hidden[i].g)
                    + Math.Abs(visible[i].b - hidden[i].b) > 60) changed++;
            return changed;
        }
        finally
        {
            if (renderer != null) renderer.enabled = enabled;
            camera.targetTexture = savedTarget;
            RenderTexture.active = savedActive;
            RenderTexture.ReleaseTemporary(target);
            UnityEngine.Object.Destroy(image);
        }
    }

    private IEnumerator RunNativeRangeCase(NativeRangeCase item)
    {
        if (File.Exists(Path.Combine(root, "native-range-failed.txt")))
        {
            Check(false, "another process failed the preceding native-range case");
            yield break;
        }
        string stage = "native-range-" + item.Name;
        int owner = Array.IndexOf(Roles, item.Shooter), local = Field<byte>("mySlot");
        bool shooting = role == item.Shooter;
        RoomHandler rangeRoom = ScenarioOracle.Room("T01");
        rangeRoom.SetRoomActive(true);
        PlayerController player = ScenarioOracle.Player();
        Vector2 muzzle, point;
        string problem;
        Check(ScenarioOracle.TryAnchor("T01", "muzzle", out muzzle, out problem), "native muzzle anchor: " + problem);
        string roomId = item.OtherRoom && !shooting ? "T00HUB" : "T01";
        Check(ScenarioOracle.TryAnchor(roomId, "spawn" + local, out point, out problem), "native staging anchor: " + problem);
        if (failed) yield break;
        player.WarpToPoint(shooting ? muzzle : point, false, true);
        player.specRigidbody.Velocity = Vector2.zero;
        player.SetInputOverride("etgm-four-test");
        CameraController controller = GameManager.Instance.MainCameraController;
        controller.SetManualControl(true, false);
        controller.OverridePosition = muzzle;
        controller.SetZoomScaleImmediate(1f);
        yield return BossBarrier(stage + "-placed");
        yield return YieldUnscaled(0.3f);
        if (item.EnemyHit)
        {
            yield return SpawnNativeCleanupTarget();
            if (failed) yield break;
        }
        bool otherRoom = item.OtherRoom && !shooting && player.CurrentRoom != rangeRoom;
        Check(!item.OtherRoom || shooting || otherRoom, "cross-room receiver remains in the native hub");
        nativeRangeTracks.Clear();
        nativeRangeOwner = owner;
        nativeRangeFlightDrops = nativeRangeEndDrops = 0;
        nativeRangeArmed = true;
        yield return BossBarrier(stage + "-armed");
        NativeRangeTrack tracked = null;
        Gun gun = null;
        if (shooting)
        {
            gun = player.inventory.AddGunToInventory(PickupObjectDatabase.GetById(item.Gun) as Gun, true);
            Check(gun != null, "native weapon equipped: " + item.Gun);
            if (failed) yield break;
            AimGunAt(player, gun, item.EnemyHit ? nativeCleanupTarget.specRigidbody.UnitCenter : muzzle + Vector2.right * 100f);
            gun.ClearCooldowns();
            gun.ClearReloadData();
            yield return null;
            if (item.Scanner)
            {
                Projectile prefab = NativeRangeBase(gun);
                Check(!prefab.SkipDistanceElapsedCheck, "scanner probe starts with a natively range-limited prefab");
                if (failed) yield break;
                GameObject spawned = SpawnManager.SpawnProjectile(prefab.gameObject, gun.barrelOffset.position,
                    Quaternion.Euler(0f, 0f, gun.CurrentAngle));
                Projectile raw = spawned.GetComponent<Projectile>();
                raw.Owner = player;
                raw.Shooter = player.specRigidbody;
                raw.PossibleSourceGun = gun;
                Check(!raw.SkipDistanceElapsedCheck, "native spawn bypasses player postprocessing without changing projectile parameters");
            }
            else
            {
                Gun.AttackResult fired = gun.Attack();
                Check(fired == Gun.AttackResult.Success, "native unmodified weapon fires: " + fired);
            }
            if (failed) yield break;
            float until = Time.realtimeSinceStartup + 8f;
            while (tracked == null && Time.realtimeSinceStartup < until)
            {
                foreach (NativeRangeTrack candidate in nativeRangeTracks.Values)
                {
                    if (candidate.Child != item.Secondary || !NativeRangeAlive(candidate.Projectile)) continue;
                    object record = Map("localPlayerShots")[candidate.Projectile];
                    if (record == null) continue;
                    candidate.Id = Value<uint>(Value<object>(record, "frame"), "id");
                    tracked = candidate;
                    break;
                }
                if (tracked == null) yield return null;
            }
            Check(tracked != null, "native projectile captured through its real firing path");
            if (failed) yield break;
            File.WriteAllText(Path.Combine(root, stage + "-launch.tsv"),
                "owner\tid\tgun\trange\tspeed\tx\ty\tchild\tskipBefore\tplayerHook\tscanner\tdamage\n" + owner + "\t" + tracked.Id
                + "\t" + item.Gun + "\t" + RangeFmt(tracked.Range) + "\t" + RangeFmt(tracked.Speed)
                + "\t" + RangeFmt(tracked.Origin.x) + "\t" + RangeFmt(tracked.Origin.y) + "\t"
                + (tracked.Child ? 1 : 0) + "\t" + (tracked.SkipBeforeCapture ? 1 : 0)
                + "\t" + (tracked.PlayerHook ? 1 : 0) + "\t" + (item.Scanner ? 1 : 0)
                + "\t" + RangeFmt(tracked.Damage) + "\n");
        }
        string launchPath = Path.Combine(root, stage + "-launch.tsv");
        yield return WaitFor("native launch identity for " + item.Name, delegate { return File.Exists(launchPath); }, 12f);
        if (failed) yield break;
        string[] launch = File.ReadAllLines(launchPath)[1].Split('\t');
        uint id = uint.Parse(launch[1], CultureInfo.InvariantCulture);
        float originalRange = float.Parse(launch[3], CultureInfo.InvariantCulture);
        float originalSpeed = float.Parse(launch[4], CultureInfo.InvariantCulture);
        Vector2 origin = new Vector2(float.Parse(launch[5], CultureInfo.InvariantCulture),
            float.Parse(launch[6], CultureInfo.InvariantCulture));
        string endPath = Path.Combine(root, stage + "-end.tsv");
        float deadline = Time.realtimeSinceStartup + 30f, firstBeyond = -1f, lastBeyond = -1f;
        float maxDistance = 0f, maxAge = 0f;
        int beyondSamples = 0, missingAfterBeyond = 0, pixels = 0;
        bool captured = false, offscreen = false, unmodified = true, manualRequested = false;
        uint lastSequence = 0;
        using (StreamWriter samples = new StreamWriter(Path.Combine(directory, stage + "-samples.tsv")))
        {
            samples.WriteLine("utcTicks\tx\ty\tdistance\tpresent\tsequence\tpacketAge");
            while (Time.realtimeSinceStartup < deadline)
            {
                Vector2 position;
                float distance, age;
                uint sequence;
                tk2dBaseSprite sprite = NativeRangeVisual(owner, id, tracked, out position, out distance, out sequence, out age);
                bool present = sprite != null && sprite.gameObject.activeInHierarchy && sprite.renderer != null && sprite.renderer.enabled;
                if (!shooting) distance = Vector2.Distance(position, origin);
                if (present)
                {
                    maxDistance = Mathf.Max(maxDistance, distance);
                    maxAge = Mathf.Max(maxAge, age);
                    if (shooting)
                        unmodified &= tracked.Projectile.SkipDistanceElapsedCheck
                            && Mathf.Abs(tracked.Projectile.baseData.range - originalRange) < 0.001f
                            && Mathf.Abs(tracked.Projectile.baseData.speed - originalSpeed) < 0.001f
                            && tracked.Projectile.specRigidbody.CollideWithTileMap
                            && tracked.Projectile.specRigidbody.CollideWithOthers;
                    if (distance > originalRange + 1f)
                    {
                        if (firstBeyond < 0f) firstBeyond = Time.realtimeSinceStartup;
                        lastBeyond = Time.realtimeSinceStartup;
                        if (sequence != lastSequence) beyondSamples++;
                        lastSequence = sequence;
                        if (!captured)
                        {
                            Vector3 viewport = controller.Camera.WorldToViewportPoint(sprite.renderer.bounds.center);
                            offscreen |= viewport.x < 0f || viewport.x > 1f || viewport.y < 0f || viewport.y > 1f;
                        }
                        if (!captured && offscreen && lastBeyond - firstBeyond >= 0.3f && beyondSamples >= 4)
                        {
                            controller.OverridePosition = sprite.renderer.bounds.center;
                            yield return new WaitForEndOfFrame();
                            if (sprite != null && sprite.renderer != null)
                            {
                                pixels = NativeRangePixels(sprite.renderer);
                                yield return Capture(stage + "-beyond");
                                captured = true;
                                Mark(stage + "-beyond");
                            }
                        }
                    }
                }
                else if (firstBeyond >= 0f && !File.Exists(endPath)) missingAfterBeyond++;
                samples.WriteLine(DateTime.UtcNow.Ticks + "\t" + RangeFmt(position.x) + "\t" + RangeFmt(position.y)
                    + "\t" + RangeFmt(distance) + "\t" + (present ? 1 : 0) + "\t" + sequence + "\t" + RangeFmt(age));
                if (shooting)
                {
                    if (item.ManualEnd && NativeRangeAlive(tracked.Projectile) && AllMarked(stage + "-beyond"))
                    {
                        manualRequested = true;
                        tracked.Projectile.DieInAir();
                    }
                    if (tracked.Destroyed || !NativeRangeAlive(tracked.Projectile))
                    {
                        File.WriteAllText(endPath, "id\tcollision\ttile\tmaxDistance\tmanual\tenemyHits\n" + id + "\t"
                            + (tracked.Collision ? 1 : 0) + "\t" + (tracked.TileCollision ? 1 : 0)
                            + "\t" + RangeFmt(tracked.MaxDistance) + "\t" + (manualRequested ? 1 : 0)
                            + "\t" + tracked.EnemyHits + "\n");
                        break;
                    }
                }
                else if (File.Exists(endPath)) break;
                yield return null;
            }
        }
        Check(File.Exists(endPath), "native projectile ends within a bounded observation window");
        Check(captured && pixels >= 2 && beyondSamples >= 4 && lastBeyond - firstBeyond >= 0.3f,
            "same projectile remains rendered beyond native range: " + item.Name + " distance=" + RangeFmt(maxDistance)
            + " range=" + RangeFmt(originalRange) + " samples=" + beyondSamples + " pixels=" + pixels);
        Check(offscreen, "the projectile crosses the original gameplay viewport before spectator framing");
        Check(unmodified, "native range, speed and tile/body collisions remain unchanged");
        Check(missingAfterBeyond <= (shooting ? 1 : 0), "no premature visual removal before native destruction");
        if (shooting && item.ManualEnd) Check(manualRequested, "active destruction occurs after all four beyond-range observations");
        if (shooting && item.Secondary)
            Check(tracked.Child, "the observed projectile is a native in-flight child, not its parent");
        if (shooting && item.Scanner)
            Check(!tracked.SkipBeforeCapture && !tracked.PlayerHook,
                "the periodic scanner uncaps a native projectile without the player callback");
        if (shooting && item.EnemyHit)
            Check(tracked.EnemyHits == 1 && tracked.Collision && !tracked.TileCollision,
                "native enemy hit, not a wall or explicit destruction, ends the projectile");
        else if (shooting && !item.ManualEnd)
            Check(tracked.Collision && tracked.TileCollision, "native wall collision ends the projectile");
        yield return WaitFor("ended projectile visual removed on " + role, delegate
        {
            Vector2 p;
            float d, a;
            uint s;
            return NativeRangeVisual(owner, id, tracked, out p, out d, out s, out a) == null;
        }, 4f);
        if (!shooting) Check(nativeRangeFlightDrops == 1 && nativeRangeEndDrops == 1,
            "first flight and ending packet losses recover without a persistent visual");
        if (item.EnemyHit)
        {
            yield return VerifyNativeCleanupDamage(id, float.Parse(launch[11], CultureInfo.InvariantCulture), shooting);
            if (failed) File.WriteAllText(Path.Combine(root, "native-range-failed.txt"), role + "\t" + stage);
        }
        if (failed) File.WriteAllText(Path.Combine(root, "native-range-failed.txt"), role + "\t" + stage);
        File.WriteAllText(Path.Combine(directory, stage + ".tsv"),
            "role\towner\tid\tgun\trange\tspeed\tmaxDistance\tbeyondSamples\tbeyondSeconds\tpixels\toffscreen\totherRoom\tunmodified\tmissingAfterBeyond\tmaxPacketAge\tflightDrops\tendDrops\n"
            + role + "\t" + owner + "\t" + id + "\t" + item.Gun + "\t" + RangeFmt(originalRange) + "\t" + RangeFmt(originalSpeed)
            + "\t" + RangeFmt(maxDistance) + "\t" + beyondSamples + "\t" + RangeFmt(lastBeyond - firstBeyond) + "\t" + pixels
            + "\t" + (offscreen ? 1 : 0) + "\t" + (otherRoom ? 1 : 0) + "\t" + (unmodified ? 1 : 0)
            + "\t" + missingAfterBeyond + "\t" + RangeFmt(maxAge) + "\t" + nativeRangeFlightDrops + "\t" + nativeRangeEndDrops + "\n");
        foreach (NativeRangeTrack residual in new List<NativeRangeTrack>(nativeRangeTracks.Values))
            if (NativeRangeAlive(residual.Projectile)) residual.Projectile.DieInAir();
        yield return YieldUnscaled(1.5f);
        nativeRangeArmed = false;
        yield return BossBarrier(stage + "-complete");
    }
}
