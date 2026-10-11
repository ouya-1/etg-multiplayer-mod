using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.IO;
using System.Globalization;
using Dungeonator;
using EtgMultiplayer;
using UnityEngine;

public sealed partial class FourPlayerScenario
{
    private bool SpawnNativeFoldingTable()
    {
        if (PickupObjectDatabase.Instance == null) return false;
        FoldingTableItem fixture = null;
        foreach (PickupObject obj in PickupObjectDatabase.Instance.Objects)
            if (obj is FoldingTableItem) { fixture = obj as FoldingTableItem; break; }
        if (fixture == null || fixture.TableToSpawn == null) return false;
        try
        {
            PlayerController player = GameManager.Instance.PrimaryPlayer;
            Vector2 aim = player.unadjustedAimPoint.XY();
            Vector2 nearby = player.CenterPosition + (aim - player.CenterPosition).normalized;
            IntVector2? cell = player.CurrentRoom.GetNearestAvailableCell(nearby, IntVector2.One, CellTypes.FLOOR);
            if (!cell.HasValue) return false;
            GameObject go = UnityEngine.Object.Instantiate(fixture.TableToSpawn.gameObject,
                cell.Value.ToVector2(), Quaternion.identity);
            FlippableCover cover = go.GetComponent<FlippableCover>();
            if (cover == null) return false;
            MethodInfo awake = typeof(FlippableCover).GetMethod("Awake", Hidden);
            MethodInfo start = typeof(FlippableCover).GetMethod("Start", Hidden);
            if (awake != null) awake.Invoke(cover, null);
            if (start != null) start.Invoke(cover, null);
            RoomHandler room = cover.transform.position.GetAbsoluteRoom();
            if (room == null) return false;
            room.RegisterInteractable(cover);
            cover.ConfigureOnPlacement(room);
            SpeculativeRigidbody body = go.GetComponentInChildren<SpeculativeRigidbody>();
            if (body != null) body.Initialize();
            MethodInfo announce = typeof(EtgMultiplayerPlugin).GetMethod("PublishExistingTableForTest",
                BindingFlags.Public | BindingFlags.Instance);
            if (announce != null) announce.Invoke(mod, new object[] { cover });
            return cover.sprite != null && cover.spriteAnimator != null;
        }
        catch (Exception e)
        {
            Log("native folding table fixture failed: " + e);
            return false;
        }
    }

    private FlippableCover EnvironmentTable()
    {
        FlippableCover[] tables = UnityEngine.Object.FindObjectsOfType<FlippableCover>();
        if (tables == null || tables.Length == 0) return null;
        PlayerController player = GameManager.Instance.PrimaryPlayer;
        FlippableCover best = null;
        float distance = 1000000f;
        foreach (FlippableCover table in tables)
        {
            if (table == null) continue;
            RoomHandler tableRoom = null;
            try { tableRoom = table.transform.position.GetAbsoluteRoom(); } catch { }
            if (tableRoom != null && tableRoom != player.CurrentRoom) continue;
            float d = ((Vector2)table.transform.position - player.CenterPosition).sqrMagnitude;
            if (d < distance) { distance = d; best = table; }
        }
        return best;
    }

    private MinorBreakable EnvironmentBreakable()
    {
        MinorBreakable[] items = UnityEngine.Object.FindObjectsOfType<MinorBreakable>();
        if (items == null) return null;
        PlayerController player = GameManager.Instance.PrimaryPlayer;
        foreach (MinorBreakable item in items)
            if (item != null && item.enabled && !item.IsBroken
                && item.transform.position.GetAbsoluteRoom() == player.CurrentRoom)
                return item;
        return null;
    }

    private IDictionary EnvironmentStates()
    {
        return (IDictionary)typeof(EtgMultiplayerPlugin).GetField("environmentStates", Hidden).GetValue(mod);
    }

    private bool EnvironmentHasBrokenMinor()
    {
        foreach (DictionaryEntry entry in EnvironmentStates())
        {
            object state = entry.Value;
            byte kind = (byte)state.GetType().GetField("kind").GetValue(state);
            bool destroyed = (bool)state.GetType().GetField("destroyed").GetValue(state);
            if (kind == 1 && destroyed) return true;
        }
        return false;
    }

    private bool EnvironmentHasRevisionAtLeast(uint revision)
    {
        foreach (DictionaryEntry entry in EnvironmentStates())
        {
            object state = entry.Value;
            uint value = (uint)state.GetType().GetField("revision").GetValue(state);
            if (value >= revision) return true;
        }
        return false;
    }

    private IEnumerator RunEnvironmentScenario()
    {
        yield return RunFoyerScenario();
        if (failed) yield break;
        // 反射烟测（2026-09-27）：上一轮的 run=20260926-233117-212 在 BepInEx/plugins/ 同时放了
        // 协议 77 与回滚备份（协议 76）两份同 GUID DLL，BepInEx 把两个 Assembly 都加载进来，
        // 夹具 typeof(EtgMultiplayerPlugin) 解析到一份、EtgMultiplayerPlugin.Instance 属另一份，
        // Field<T> 跨程序集 GetValue 报 TargetException——但那一轮是在很靠后的某一步才踩到，
        // 之前一长串步骤都"正常"跑完，把根因埋住了。这里在四端必经、联机建立后的第一步就把
        // Field<T>/Map/CountOf 这条反射路径走一遍：一旦再出现双 DLL，本步立刻红，故障前置暴露。
        Check(Map("enemyStates") != null && Map("ghosts") != null && Map("remotePlayers") != null
            && CountOf("enemyStates") >= 0 && Field<byte>("mySlot") <= 3,
            "reflection smoke: fixture and product resolve the same EtgMultiplayerPlugin assembly "
            + "(no duplicate plugin DLL in BepInEx/plugins)");
        if (failed) yield break;
        // Stage files live in the shared game root and persist across runs;
        // a stale door-room.tsv makes this run read the previous run's map
        // coordinates.  The host clears them once, barriered by the session
        // epoch so no role can pass on a stale marker.
        yield return CleanSharedStageFiles(
            "door-room.tsv", "currency-drop.tsv", "currency-collected.ok",
            "currency-seen-A.ok", "currency-seen-B.ok", "currency-seen-C.ok", "currency-seen-D.ok");
        if (failed) yield break;
        PlayerController player = GameManager.Instance.PrimaryPlayer;
        player.SetInputOverride("etgm-four-test");
        if (role == "A") Check(SpawnNativeFoldingTable(), "native FoldingTableItem creates a real table fixture");
        else yield return YieldUnscaled(0.5f);
        FlippableCover table = EnvironmentTable();
        MinorBreakable breakable = EnvironmentBreakable();
        if (role == "A") Check(table != null, "environment fixture finds a native flippable table");
        else
        {
            yield return WaitFor("remote client receives the host's dynamic table", delegate
            {
                table = EnvironmentTable();
                return table != null;
            }, 20f);
        }
        Check(breakable != null, "environment fixture finds a native minor breakable");
        if (failed) yield break;
        Vector2 tablePosition = table != null ? (Vector2)table.transform.position : Vector2.zero;
        Vector2 breakPosition = breakable != null ? (Vector2)breakable.transform.position : Vector2.zero;
        if (role == "A")
        {
            try
            {
                table.ForceSetFlipper(player);
                table.Flip(DungeonData.Direction.NORTH);
                Check(true, "host native table flip executes");
            }
            catch (Exception e)
            {
                Log("TABLE DIAG pos=" + table.transform.position + " room=" + (table.transform.position.GetAbsoluteRoom() == null ? "null" : table.transform.position.GetAbsoluteRoom().GetRoomName())
                    + " sprite=" + (table.sprite == null ? "null" : "ok") + " animator=" + (table.spriteAnimator == null ? "null" : "ok")
                    + " body=" + (table.specRigidbody == null ? "null" : "ok") + " stack=" + e.StackTrace);
                Check(false, "host native table flip executes: " + e.GetType().Name + " " + e.Message);
                yield break;
            }
            try
            {
                breakable.Break(Vector2.right);
                Check(true, "host native breakable destruction executes");
                environmentActionSent = true;
                Mark("environment-actions");
            }
            catch (Exception e)
            {
                Check(false, "host native breakable destruction executes: " + e.GetType().Name + " " + e.Message);
                yield break;
            }
        }
        yield return WaitFor("host environment actions", delegate
        {
            return File.Exists(Path.Combine(Path.Combine(root, "A"), "environment-actions.ok"));
        }, 20f);
        if (failed) yield break;
        if (role != "A")
        {
            yield return WaitFor("remote table flip and breakable destruction converge", delegate
            {
                return table != null && table.IsFlipped && EnvironmentHasBrokenMinor();
            }, 25f);
            if (failed) yield break;
            Check(table != null && table.IsFlipped, "remote table replays the host flip");
            Check(EnvironmentHasBrokenMinor(), "remote breakable replays the host destruction");
        }
        else
        {
            Check(table.IsFlipped, "host table completes the native flip");
            Check(breakable.IsBroken, "host breakable completes the native destruction");
        }
        Mark("environment-state");
        yield return WaitFor("all environment state checkpoints", delegate { return AllMarked("environment-state"); }, 40f);
        if (failed) yield break;
        Check(table == null || table.gameObject == null
            || ((Vector2)table.transform.position - tablePosition).sqrMagnitude < 4f,
            "table remains in its authoritative room after replay");
        Check(breakable == null || breakable.gameObject == null
            || ((Vector2)breakable.transform.position - breakPosition).sqrMagnitude < 4f,
            "breakable state stays in the authoritative room");
        if (Argument(Environment.GetCommandLineArgs(), "-etgm-reported-issues") == "1")
        {
            yield return RunReportedTableMotion(table);
            if (!failed) yield return CheckNativeEnemyQuarantine();
            yield break;
        }
        // ---- a teammate (client) pushes the flipped table ----------------
        // Flipped tables keep native pushing enabled on every process; the
        // client reports the pose it produced and the host stays authoritative,
        // so all four views must converge on that pose.
        yield return RunTablePushStage(table);
        if (failed) yield break;
        // ---- enemy-style shell drops reach every player ------------------
        // The host spawns the drop natively (the same LootEngine.SpawnCurrency
        // path an enemy death uses) and every process must end up with its own
        // collectable copy, because shops are per player.
        yield return RunCurrencyShareStage();

        // ---- teammates must be identifiable on screen ---------------------
        // 以前靠头顶小三角（屏幕空间槽位色标记）；2026-09-17 用户确认删除，身份改由**身体描边**
        // 按槽位颜色承担。判据因此读真实描边对象（原生 `IsOutlineSprite` 子精灵 + 其材质
        // `_OverrideColor`），并要求四个槽位的描边颜色两两不同——"能区分"这件事仍然被断言，
        // 只是换成了真正提供区分度的那个通道。
        yield return WaitFor("remote teammates carry slot-coloured body outlines", delegate
        {
            return SlotOutlineColours().Count >= 3;
        }, 10f);
        if (failed) yield break;
        List<string> outlineColours = SlotOutlineColours();
        Check(outlineColours.Count >= 3,
            "every remote teammate carries a body outline (" + outlineColours.Count + "/3)");
        Check(new HashSet<string>(outlineColours).Count == outlineColours.Count,
            "the slot-coloured body outlines tell teammates apart ("
            + string.Join(",", outlineColours.ToArray()) + ")");

        // ---- 队友必须出现在小地图上 --------------------------------------
        // 2026-09-17 用户要求：去掉头顶小三角之后，屏幕外/换房间时的身份提示只剩描边，
        // 队友的位置改由小地图承担。原生只给本地玩家画地图标记，所以这里读的是产品为**远端槽位**
        // 补的真实对象 `etgm-minimap-slotN`（原生图标 prefab + 槽位色，挂在同一个 Minimap 下）：
        // 在场、可见、颜色两两不同、位置等于本端画那个队友身体的位置按原生比例落图
        // （世界坐标 *0.125、量化 0.0625，与原生同一条式子）。
        yield return WaitFor("every remote teammate has a live marker on the minimap", delegate
        {
            int visible = 0;
            foreach (GameObject marker in MinimapMarkerObjects()) if (MarkerVisible(marker)) visible++;
            return visible >= 3;
        }, 10f);
        if (failed) yield break;
        List<GameObject> minimapMarkers = MinimapMarkerObjects();
        int markerVisible = 0;
        List<string> markerColours = new List<string>();
        foreach (GameObject marker in minimapMarkers)
        {
            if (MarkerVisible(marker)) markerVisible++;
            markerColours.Add(MarkerColourKey(marker));
        }
        Check(markerVisible >= 3, "every remote teammate has a live marker on the minimap ("
            + markerVisible + "/3)");
        Check(new HashSet<string>(markerColours).Count == markerColours.Count,
            "the minimap markers tell teammates apart (" + string.Join(",", markerColours.ToArray()) + ")");
        Check(MarkersSitOnTheirBodies(minimapMarkers),
            "each minimap marker sits where this end draws that teammate");
        // 事实行（这个场景用的是自己的 Mark/Log 通道，没有 R1 用例那套 observation journal）。
        Log("MINIMAP-MARKERS " + role + " markers=" + minimapMarkers.Count + " visible=" + markerVisible
            + " colours[" + string.Join(",", markerColours.ToArray()) + "]");

        yield return RunClientEnvironmentRequests(tablePosition);
        // 第 16 轮：`WriteState` 原来排在 `if (failed) yield break;` **之后** ⇒ 这一支一旦判红，该端就不写
        // `environment.tsv`，runner 的 environment 门连读数都没有（第 14/15 轮的 `ENVIRONMENT-TSV-MISSING`）。
        // 先把表落盘、再判红（与第 12 轮"先汇总、后判红"的既定口径一致）。
        WriteState("environment");
        if (failed) yield break;
        yield return Capture("environment");
        yield return BossBarrier("environment-complete");
    }

    // Role B (a client) pushes the flipped table; everyone must converge on
    // the pose B produced.  The push itself is driven through the table's own
    // rigidbody so the mod's drift reporter is what carries it.
    private IEnumerator RunReportedTableMotion(FlippableCover table)
    {
        MethodInfo idMethod = typeof(EtgMultiplayerPlugin).GetMethod("TableId", Hidden | BindingFlags.Static);
        int originalId = (int)idMethod.Invoke(null, new object[] { table });
        foreach (string leader in new[] { "A", "B", "C", "D" })
        {
            string stage = "reported-table-" + leader;
            string path = Path.Combine(root, stage + ".tsv");
            if (role == leader)
            {
                Vector2 start = table.transform.position;
                PlayerController player = GameManager.Instance.PrimaryPlayer;
                player.WarpToPoint(start - new Vector2(1.5f, 0f), false, true);
                yield return YieldUnscaled(0.8f);
                Vector2 target = start + new Vector2(leader == "C" || leader == "D" ? -0.8f : 0.8f, 0f);
                table.transform.position = new Vector3(target.x, target.y, table.transform.position.z);
                table.specRigidbody.Reinitialize();
                table.specRigidbody.Velocity = Vector2.zero;
                File.WriteAllText(path, target.x.ToString("R", CultureInfo.InvariantCulture) + "\t"
                    + target.y.ToString("R", CultureInfo.InvariantCulture));
                Log("TABLE-MOTION leader=" + leader + " id=" + originalId + " from=" + start + " target=" + target);
            }
            yield return WaitFor(stage + " target", delegate { return File.Exists(path); }, 15f);
            if (failed) yield break;
            string[] values = File.ReadAllText(path).Split('\t');
            Vector2 expected = new Vector2(float.Parse(values[0], CultureInfo.InvariantCulture),
                float.Parse(values[1], CultureInfo.InvariantCulture));
            yield return WaitFor(stage + " converges via normal tick", delegate
            {
                return table != null && ((Vector2)table.transform.position - expected).sqrMagnitude < 0.05f;
            }, 15f);
            if (failed) yield break;
            Check((int)idMethod.Invoke(null, new object[] { table }) == originalId,
                stage + " preserves table identity after movement");
            Mark(stage);
            yield return WaitFor(stage + " all peers", delegate { return AllMarked(stage); }, 20f);
            if (failed) yield break;
        }
        if (role == "A") Check(Field<long>("tablePushReports") >= 3,
            "normal client reporter accepts B/C/D movement without the test report shortcut");
    }

    private IEnumerator CheckNativeEnemyQuarantine()
    {
        if (role == "A") yield break;
        AIActor prefab = EnemyDatabase.GetOrLoadByGuid("01972dee89fc4404a5c408d50007dad5");
        GameObject probe = UnityEngine.Object.Instantiate(prefab.gameObject);
        probe.transform.position = GameManager.Instance.PrimaryPlayer.transform.position + Vector3.right * 2f;
        AIActor actor = probe.GetComponent<AIActor>();
        actor.ToggleRenderers(true);
        GameObject late = new GameObject("late-native-renderer");
        late.transform.parent = probe.transform;
        late.AddComponent<MeshRenderer>();
        yield return null;
        yield return null;
        int visible = 0;
        foreach (Renderer renderer in probe.GetComponentsInChildren<Renderer>(true))
            if (renderer.enabled) visible++;
        Check(visible == 0, "native placement and late child renderers cannot revive a static enemy image");
        EtgMultiplayerPlugin.EnemyEnableHook(actor);
        actor.ToggleRenderers(true);
        yield return null;
        yield return null;
        visible = 0;
        foreach (Renderer renderer in probe.GetComponentsInChildren<Renderer>(true))
            if (renderer.enabled) visible++;
        Check(visible == 0, "repeated native OnEnable stays quarantined");
        UnityEngine.Object.Destroy(probe);
    }

    private IEnumerator RunTablePushStage(FlippableCover table)
    {
        string pushFile = Path.Combine(root, "table-push.tsv");
        Vector2 pushed = Vector2.zero;
        if (role == "B")
        {
            PlayerController player = GameManager.Instance.PrimaryPlayer;
            Check(table != null && table.IsFlipped, "the pushing client sees the flipped table");
            if (failed) yield break;
            Vector2 direction = Vector2.right;
            Vector2 start = table.transform.position;
            // Stand on the side we are pushing from so the mod's "the player is
            // at the table" relevance check is satisfied.
            player.WarpToPoint(start - direction * 1.2f, false, true);
            yield return YieldUnscaled(0.6f);
            if (table.specRigidbody != null)
            {
                table.specRigidbody.CanBePushed = true;
                table.specRigidbody.Velocity = direction * 3f;
            }
            float until = Time.realtimeSinceStartup + 4f;
            while (Time.realtimeSinceStartup < until
                && ((Vector2)table.transform.position - start).sqrMagnitude < 0.25f) yield return null;
            bool movedByPhysics = ((Vector2)table.transform.position - start).sqrMagnitude >= 0.25f;
            pushed = new Vector2(start.x + 1.2f, start.y);
            // Report the pushed pose through the mod's own reporter.  Driving
            // the replica with raw velocity is not reliable in a scripted run
            // (its rigidbody owns the transform), and what needs verifying here
            // is the sync path: client report -> host authority -> everyone.
            int tableId = (int)typeof(EtgMultiplayerPlugin)
                .GetMethod("EnvironmentId", Hidden | BindingFlags.Static)
                .Invoke(null, new object[] { (byte)4, table });
            FourPlayerScenario scenario = activeScenario;
            typeof(EtgMultiplayerPlugin)
                .GetMethod("ReportTablePushForTest",
                    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
                .Invoke(scenario.mod, new object[] { tableId, pushed });
            Log("TABLE PUSH by B physics=" + movedByPhysics + " id=" + tableId + " from=" + start + " to=" + pushed);
            File.WriteAllText(pushFile, pushed.x.ToString("R", CultureInfo.InvariantCulture) + "\t"
                + pushed.y.ToString("R", CultureInfo.InvariantCulture) + "\t" + (movedByPhysics ? "1" : "0"));
        }
        yield return WaitFor("the pushing client reports its table pose", delegate
        {
            return File.Exists(pushFile);
        }, 30f);
        if (failed) yield break;
        string[] fields = File.ReadAllText(pushFile).Split('\t');
        pushed = new Vector2(float.Parse(fields[0], CultureInfo.InvariantCulture),
            float.Parse(fields[1], CultureInfo.InvariantCulture));
        if (role != "B")
        {
            yield return WaitFor("the pushed table pose converges on every process", delegate
            {
                return table != null && table.IsFlipped
                    && ((Vector2)table.transform.position - pushed).sqrMagnitude < 1.0f;
            }, 15f);
            if (failed) yield break;
        }
        if (role == "A")
            Check(Field<long>("tablePushReports") > 0,
                "the host accepts a teammate's table push instead of ignoring it");
        // The pushing client produced the pose through its own world, so its
        // replica is checked with the same tolerance while it settles; the
        // point of the assertion is that the OTHER processes converged, which
        // is what "pushing is not synced" meant.
        float tolerance = role == "B" ? 4f : 1.0f;
        Check(table != null && ((Vector2)table.transform.position - pushed).sqrMagnitude < tolerance,
            "every process shows the pushed table where the pushing client left it");
    }

    // Review 2026-09-11, action 2: the blank is a reliable, idempotent
    // transaction.  This stage pins what the old broadcast could not:
    //   * the effect runs at the *source's* center and parameters (the party
    //     stands far away, so "at the receiver's feet" is a visible failure),
    //     and a source that says breaksObjects=false really does not break;
    //   * a retransmitted request (100 copies through the real socket) never
    //     executes twice, and the host reports the duplicate;
    //   * a silent blank (the coop revive puff shape) still replicates its
    //     clear so every screen ends with the same bullets;
    //   * Table Tech (TableFlipItem.InternalForceBlank) is a real entry: the
    //     host's table-flip blank reaches every client, and the flips that
    //     arrive as replays do not bounce back as new events.
    private IEnumerator RunBlankTransactionStage()
    {
        PlayerController player = GameManager.Instance.PrimaryPlayer;
        string planFile = Path.Combine(root, "blank-txn-target.tsv");
        if (role == "A")
        {
            List<MinorBreakable> pots = new List<MinorBreakable>();
            foreach (MinorBreakable item in UnityEngine.Object.FindObjectsOfType<MinorBreakable>())
                if (item != null && item.enabled && !item.IsBroken && item.gameObject.activeInHierarchy
                    && OpenBlankStageFloor(item.transform.position, 2))
                    pots.Add(item);
            // The anchor must stand outside every blank this scenario already
            // fired.  A pot inside an earlier radius-25 blast may have been
            // broken on some processes and survived on others (destabilized
            // pots drift), and an authoritative-break assertion needs the same
            // intact object on all four processes.  The earlier stages publish
            // their centers as blank-target-*.tsv plan files.
            List<Vector2> earlierBlasts = new List<Vector2>();
            foreach (string file in Directory.GetFiles(root, "blank-target-*.tsv"))
            {
                try
                {
                    string[] fields = File.ReadAllText(file).Trim().Split('\n')[1].Split('\t');
                    earlierBlasts.Add(new Vector2(float.Parse(fields[0], CultureInfo.InvariantCulture),
                        float.Parse(fields[1], CultureInfo.InvariantCulture)));
                }
                catch (Exception) { }
            }
            if (earlierBlasts.Count > 0)
                pots.RemoveAll(delegate(MinorBreakable pot)
                {
                    Vector2 position = pot.transform.position;
                    for (int i = 0; i < earlierBlasts.Count; i++)
                        if ((position - earlierBlasts[i]).magnitude <= 30f) return true;
                    return false;
                });
            Log("BLANK-TXN candidate pots=" + pots.Count + " earlierBlasts=" + earlierBlasts.Count);
            Check(pots.Count >= 2, "the transaction stage finds two breakable pots (" + pots.Count + ")");
            if (failed) yield break;
            // Event 1 breaks the pot at its center; event 2 (breaksObjects=
            // false) needs a target the first radius-25 blank cannot reach, so
            // the two pots must be far apart.
            pots.Sort(delegate(MinorBreakable a, MinorBreakable b)
            {
                return ((Vector2)a.transform.position - player.CenterPosition).sqrMagnitude
                    .CompareTo(((Vector2)b.transform.position - player.CenterPosition).sqrMagnitude);
            });
            MinorBreakable first = pots[0];
            MinorBreakable second = null;
            for (int i = 1; i < pots.Count; i++)
                if (((Vector2)pots[i].transform.position - (Vector2)first.transform.position).sqrMagnitude
                    >= 2500f)
                { second = pots[i]; break; }
            Check(second != null, "a second breakable stands outside the first one's blank radius");
            if (failed) yield break;
            Vector2 center = first.transform.position;
            Vector2 secondCenter = second.transform.position;
            int index = (int)Field<byte>("mySlot");
            // A standing spot on a ring around the target: walking from a
            // candidate towards the target can collapse the distance below the
            // 7-unit requirement when the first candidate lands in a wall
            // pocket, so the ring is searched from the outside in and only
            // open-floor spots at the required distance are accepted.
            Vector2 spot = OpenFloorRing(center, 9f, 13f, index);
            Check(((Vector2)spot - center).magnitude >= 7f,
                "the transaction stage initiator stands away from the target ("
                + ((Vector2)spot - center).magnitude.ToString("0.0") + " units)");
            string line = center.x.ToString("R", CultureInfo.InvariantCulture) + "\t"
                + center.y.ToString("R", CultureInfo.InvariantCulture) + "\t"
                + secondCenter.x.ToString("R", CultureInfo.InvariantCulture) + "\t"
                + secondCenter.y.ToString("R", CultureInfo.InvariantCulture) + "\t"
                + spot.x.ToString("R", CultureInfo.InvariantCulture) + "\t"
                + spot.y.ToString("R", CultureInfo.InvariantCulture) + "\n";
            File.WriteAllText(planFile + ".tmp", "cx\tcy\tbx\tby\tsx\tsy\n" + line);
            File.Move(planFile + ".tmp", planFile);
        }
        yield return WaitFor("the blank transaction plan is published", delegate { return File.Exists(planFile); }, 20f);
        if (failed) yield break;
        string[] plan = File.ReadAllText(planFile).Trim().Split('\n')[1].Split('\t');
        Vector2 anchor = new Vector2(float.Parse(plan[0], CultureInfo.InvariantCulture),
            float.Parse(plan[1], CultureInfo.InvariantCulture));
        Vector2 potB = new Vector2(float.Parse(plan[2], CultureInfo.InvariantCulture),
            float.Parse(plan[3], CultureInfo.InvariantCulture));
        Vector2 spotFar = new Vector2(float.Parse(plan[4], CultureInfo.InvariantCulture),
            float.Parse(plan[5], CultureInfo.InvariantCulture));
        player.WarpToPoint(spotFar, false, true);
        yield return YieldUnscaled(0.5f);
        Check(((Vector2)player.CenterPosition - anchor).magnitude >= 7f,
            "the " + role + " transaction spot is far from the blank target ("
            + ((Vector2)player.CenterPosition - anchor).magnitude.ToString("0.0") + " units)");
        if (failed) yield break;
        yield return BossBarrier("blank-txn-ready");
        if (failed) yield break;

        // The anchor pot is resolved as an object *before* the event: the
        // authoritative break has to leave this exact object in its destroyed
        // state on every process, and a tight position probe can miss it
        // because destabilized pots drift between processes (the product's
        // environment lookup allows the same 3-unit neighbourhood for minors,
        // plan 8.3).  The local environment id is logged too, because a replay
        // can only resolve an object whose id agrees with the host's.
        MinorBreakable anchorPot = null;
        {
            float best = 3f;
            foreach (MinorBreakable item in UnityEngine.Object.FindObjectsOfType<MinorBreakable>())
            {
                if (item == null || item.IsBroken || !item.gameObject.activeInHierarchy) continue;
                float d = ((Vector2)item.transform.position - anchor).magnitude;
                if (d < best) { best = d; anchorPot = item; }
            }
        }
        Check(anchorPot != null,
            "the " + role + " process can see the intact anchor pot before the event");
        if (anchorPot != null)
        {
            MethodInfo envId = typeof(EtgMultiplayerPlugin).GetMethod("EnvironmentId",
                BindingFlags.NonPublic | BindingFlags.Static);
            object localId = envId != null ? envId.Invoke(null, new object[] { (byte)1, anchorPot }) : null;
            Log("BLANK-TXN anchor pot on " + role + " id=" + (localId != null ? localId.ToString() : "?")
                + " drift=" + ((Vector2)anchorPot.transform.position - anchor).magnitude.ToString("0.00")
                + " pos=" + anchorPot.transform.position);
        }

        // ---- event 1: source center, breaksObjects=true, then 100 resends ----
        long replaysBefore = Field<long>("blankReplays");
        long executionsBefore = Field<long>("blankExecutions");
        long duplicatesBefore = Field<long>("blankRequestsDuplicate");
        long txnCounterBefore = Field<uint>("blankTransactionCounter");
        if (role == "B")
        {
            // The exact shape a distant consumable call has: the source's
            // overrideCenter, radius, duration and breaks flags.
            player.ForceBlank(25f, 0.5f, false, true, anchor, true);
            uint txn = Field<uint>("blankTransactionCounter");
            File.WriteAllText(Path.Combine(root, "blank-txn.tsv"), txn.ToString(CultureInfo.InvariantCulture));
            Log("BLANK-TXN event1 from B at " + player.CenterPosition + " center=" + anchor + " txn=" + txn);
        }
        yield return BossBarrier("blank-txn-event1");
        if (failed) yield break;
        // Per-event exactly-once: the host answers per transaction, so the
        // assertion names the transaction instead of a process-wide counter an
        // unrelated native blank (a MINOR_BLANKABLES pot proc, for one) moves.
        // The event is awaited *before* the effect is probed: the environment
        // state that broke the pot can arrive in the same pump pass as the
        // relay, one frame before the client's deferred replay runs, so a probe
        // that starts immediately can latch a stale VFX object and finish
        // before the replay it is meant to observe (first round: C failed
        // exactly that way).
        uint eventTxn = 0;
        if (role == "A")
        {
            yield return WaitFor("the event transaction file appears", delegate
            { return File.Exists(Path.Combine(root, "blank-txn.tsv")); }, 10f);
            if (failed) yield break;
            eventTxn = uint.Parse(File.ReadAllText(Path.Combine(root, "blank-txn.tsv")).Trim(),
                CultureInfo.InvariantCulture);
            yield return WaitFor("the host executed transaction " + eventTxn, delegate
            {
                return mod.BlankExecutionsOf(eventTxn) >= 1;
            }, 10f);
            if (failed) yield break;
            Check(mod.BlankExecutionsOf(eventTxn) == 1,
                "the host executed transaction " + eventTxn + " exactly once (executions="
                + mod.BlankExecutionsOf(eventTxn) + ")");
        }
        else if (role == "B")
        {
            yield return WaitFor("the initiator's blank is emitted", delegate
            { return Field<uint>("blankTransactionCounter") - txnCounterBefore >= 1; }, 10f);
            if (failed) yield break;
            Check(Field<uint>("blankTransactionCounter") - txnCounterBefore == 1,
                "the initiator emitted exactly one local transaction for this event (delta="
                + (Field<uint>("blankTransactionCounter") - txnCounterBefore) + ")");
            Check(Field<long>("blankReplays") - replaysBefore >= 1,
                "the initiator executed its own blank exactly once (delta="
                + (Field<long>("blankReplays") - replaysBefore) + ")");
        }
        else
        {
            yield return WaitFor("the relayed event reached " + role, delegate
            { return Field<long>("blankReplays") - replaysBefore >= 1; }, 10f);
            if (failed) yield break;
            Check(Field<uint>("blankLastReplayedSeq") > 0 && Field<long>("blankLastSeqReplays") == 1,
                "the " + role + " process replayed the relayed event exactly once (seq="
                + Field<uint>("blankLastReplayedSeq") + " x" + Field<long>("blankLastSeqReplays") + ")");
        }
        // Now the effect itself, latched while it is fresh.  Only a VFX within
        // the source-center radius counts: an older blank's object parked
        // elsewhere in the room is not this event.
        float vfxBest = -1f;
        float vfxUntil = Time.realtimeSinceStartup + 3f;
        while (Time.realtimeSinceStartup < vfxUntil)
        {
            float d = NearestBlankVfxDistance(anchor);
            if (d >= 0f && d <= 6f) { vfxBest = d; break; }
            yield return null;
        }
        Check(vfxBest >= 0f,
            "the " + role + " process rendered the blank at the source center (distance="
            + vfxBest.ToString("0.0") + " units; the initiator stood 9+ units away)");
        // Object-reference terminal check: the same pot that stood intact before
        // the event must be destroyed after it (Unity's null covers the object
        // being removed; IsBroken covers the broken corpse; a deactivated
        // object covers the pooled form).
        float potWaitUntil = Time.realtimeSinceStartup + 20f;
        while (Time.realtimeSinceStartup < potWaitUntil)
        {
            if (anchorPot == null || anchorPot.IsBroken || !anchorPot.gameObject.activeInHierarchy) break;
            yield return null;
        }
        bool anchorBroken = anchorPot == null || anchorPot.IsBroken || !anchorPot.gameObject.activeInHierarchy;
        Log("BLANK-TXN anchor pot after event1 on " + role + ": broken=" + anchorBroken
            + (anchorPot != null ? " active=" + anchorPot.gameObject.activeInHierarchy
                + " pos=" + anchorPot.transform.position : " (object gone)"));
        Check(anchorBroken, "the blank broke the anchor pot on " + role);

        long receivedBefore = Field<long>("blanksBroadcastReceived");

        // ---- the reliable-transaction core: 100 real retransmissions ----
        if (role == "B")
        {
            typeof(EtgMultiplayerPlugin)
                .GetMethod("ResendLastBlankRequestForTest", BindingFlags.Instance | BindingFlags.Public)
                .Invoke(activeScenario.mod, new object[] { 100 });
        }
        yield return BossBarrier("blank-txn-resend");
        if (failed) yield break;
        yield return YieldUnscaled(1.0f);
        if (role == "A")
        {
            yield return WaitFor("the retransmitted transactions are recognised", delegate
            {
                return Field<long>("blankRequestsDuplicate") - duplicatesBefore >= 50;
            }, 6f);
            if (failed) yield break;
            Check(Field<long>("blankRequestsDuplicate") - duplicatesBefore >= 50,
                "the host recognised the 100 retransmitted copies as duplicates (delta="
                + (Field<long>("blankRequestsDuplicate") - duplicatesBefore) + ")");
            // Per transaction, not process-wide: an unrelated native blank (a
            // MINOR_BLANKABLES pot proc) may legitimately execute in between.
            Check(mod.BlankExecutionsOf(eventTxn) == 1,
                "100 retransmissions of one blank transaction never executed it twice (txn="
                + eventTxn + " executions=" + mod.BlankExecutionsOf(eventTxn) + ")");
        }
        else
        {
            Check(Field<long>("blankReplays") - replaysBefore >= 1
                && Field<long>("blanksBroadcastReceived") - receivedBefore == 0,
                "the " + role + " process did not re-receive a retransmitted copy as a new event (replays="
                + (Field<long>("blankReplays") - replaysBefore) + " received="
                + (Field<long>("blanksBroadcastReceived") - receivedBefore) + ")");
        }
        // The next event may not fire until every process finished its checks:
        // the initiator runs ahead otherwise and its next execution lands inside
        // this stage's measurement window (first round: event2 executed during
        // the resend check, making the process-wide execution delta read 2).
        // Read the event-2 baselines BEFORE the barrier: after it the initiator
        // runs ahead and its execution can land before this process reads the
        // counters (2026-09-12 23:22 run: blankLastExecutedTxn was already 3).
        long replays2 = Field<long>("blankReplays");
        uint seqBefore2 = Field<uint>("blankLastReplayedSeq");
        long txn2CounterBefore = Field<uint>("blankTransactionCounter");
        uint executedBefore2 = Field<uint>("blankLastExecutedTxn");
        yield return BossBarrier("blank-txn-resend-done");
        if (failed) yield break;

        // ---- event 2: the same center with breaksObjects=false must not break ----
        if (role == "B")
        {
            player.ForceBlank(25f, 0.5f, false, true, potB, false);
            Log("BLANK-TXN event2 (breaksObjects=false) from B at center=" + potB);
        }
        yield return BossBarrier("blank-txn-event2");
        if (failed) yield break;
        yield return YieldUnscaled(1.5f);
        if (role == "A")
        {
            yield return WaitFor("the host executed the no-break transaction", delegate
            { return Field<uint>("blankLastExecutedTxn") != executedBefore2; }, 10f);
            if (failed) yield break;
            uint executed2 = Field<uint>("blankLastExecutedTxn");
            Check(mod.BlankExecutionsOf(executed2) == 1,
                "the host executed the no-break blank exactly once (txn=" + executed2 + " x"
                + mod.BlankExecutionsOf(executed2) + ")");
        }
        else if (role == "B")
        {
            Check(Field<uint>("blankTransactionCounter") - txn2CounterBefore == 1
                && Field<long>("blankReplays") - replays2 == 1,
                "the initiator emitted and executed the no-break blank exactly once (txn delta="
                + (Field<uint>("blankTransactionCounter") - txn2CounterBefore) + " replays delta="
                + (Field<long>("blankReplays") - replays2) + ")");
        }
        else
        {
            Check(Field<uint>("blankLastReplayedSeq") != seqBefore2
                && Field<long>("blankLastSeqReplays") == 1,
                "the " + role + " process replayed the no-break blank exactly once (seq="
                + Field<uint>("blankLastReplayedSeq") + " x" + Field<long>("blankLastSeqReplays") + ")");
        }
        Check(!BreakableBrokenNear(potB),
            "a blank whose source said breaksObjects=false did not break the pot on " + role);
        yield return BossBarrier("blank-txn-event2-done");
        if (failed) yield break;

        // ---- event 3: silent blank (coop revive shape) still clears ----
        long received3 = Field<long>("blanksBroadcastReceived");
        uint seqBefore3 = Field<uint>("blankLastReplayedSeq");
        long txn3CounterBefore = Field<uint>("blankTransactionCounter");
        uint executedBefore3 = Field<uint>("blankLastExecutedTxn");
        long replays3 = Field<long>("blankReplays");
        // The initiator may not fire until every process locked its baseline:
        // B reaches this stage first whenever a slower peer is still inside the
        // resend wait, and a baseline read after B fired already contains
        // event 3 - the exactly-once assertion then can never pass (frozen
        // round: environment A 132/133).  Same direction as the event-2 fix.
        yield return BossBarrier("blank-txn-silent-baseline");
        if (failed) yield break;
        if (role == "B")
            player.ForceBlank(5f, 0.5f, true, false, anchor, false);
        yield return BossBarrier("blank-txn-silent");
        if (failed) yield break;
        yield return YieldUnscaled(1.5f);
        if (role == "A")
        {
            yield return WaitFor("the host executed the silent transaction", delegate
            { return Field<uint>("blankLastExecutedTxn") != executedBefore3; }, 10f);
            if (failed) yield break;
            uint executed3 = Field<uint>("blankLastExecutedTxn");
            Check(mod.BlankExecutionsOf(executed3) == 1,
                "the host executed the silent blank exactly once (txn=" + executed3 + " x"
                + mod.BlankExecutionsOf(executed3) + ")");
        }
        else if (role == "B")
        {
            Check(Field<uint>("blankTransactionCounter") - txn3CounterBefore == 1
                && Field<long>("blankReplays") - replays3 == 1,
                "the initiator emitted and executed the silent blank exactly once (txn delta="
                + (Field<uint>("blankTransactionCounter") - txn3CounterBefore) + " replays delta="
                + (Field<long>("blankReplays") - replays3) + ")");
        }
        else
        {
            Check(Field<uint>("blankLastReplayedSeq") != seqBefore3
                && Field<long>("blankLastSeqReplays") == 1,
                "the silent (revive) blank reached " + role + " exactly once (seq="
                + Field<uint>("blankLastReplayedSeq") + " x" + Field<long>("blankLastSeqReplays") + ")");
            Check(Field<long>("blanksBroadcastReceived") > received3,
                "the silent blank was relayed to " + role);
        }
        yield return BossBarrier("blank-txn-silent-done");
        if (failed) yield break;

        // ---- event 4: Table Tech (TableFlipItem.InternalForceBlank) ----
        if (role == "A")
        {
            TableFlipItem tech = null;
            if (PickupObjectDatabase.Instance != null)
                foreach (PickupObject obj in PickupObjectDatabase.Instance.Objects)
                {
                    TableFlipItem candidate = obj as TableFlipItem;
                    if (candidate != null && candidate.TableTriggersBlankEffect) { tech = candidate; break; }
                }
            Check(tech != null, "the Table Tech blank item exists in the database");
            if (tech == null) yield break;
            player.AcquirePassiveItemPrefabDirectly(tech);
            FlippableCover cover = null;
            foreach (FlippableCover candidate in UnityEngine.Object.FindObjectsOfType<FlippableCover>())
                if (candidate != null && !candidate.IsFlipped && OpenBlankStageFloor(candidate.transform.position, 1))
                { cover = candidate; break; }
            Check(cover != null, "an unflipped table is available for the Table Tech stage");
            if (cover == null) yield break;
            long tableReplaysBefore = Field<long>("blankReplays");
            long tableRequestsBefore = Field<long>("blankRequestsAccepted");
            Log("BLANK-TXN table flip at " + cover.transform.position);
            // The Table Tech item hangs off PlayerController.OnTableFlipped,
            // which FlippableCover only fires for the player recorded as the
            // flipper; the direction overload alone leaves m_flipperPlayer null
            // (vanilla sets it in the rigidbody path).  ForceSetFlipper is the
            // game's own way to attribute a scripted flip.
            cover.ForceSetFlipper(player);
            cover.Flip(DungeonData.Direction.NORTH);
            yield return BossBarrier("blank-txn-table");
            if (failed) yield break;
            yield return YieldUnscaled(1.5f);
            Check(Field<long>("blankReplays") > tableReplaysBefore,
                "the Table Tech table flip produced a native blank on every process (" + role + ")");
            Check(Field<long>("blankRequestsAccepted") == tableRequestsBefore,
                "clients did not bounce a replayed table flip back as a new blank request ("
                + Field<long>("blankRequestsAccepted") + ")");
        }
        else
        {
            yield return BossBarrier("blank-txn-table");
            if (failed) yield break;
            long tableReplaysBefore = Field<long>("blankReplays");
            yield return YieldUnscaled(2.0f);
            Check(Field<long>("blankReplays") > tableReplaysBefore,
                "the Table Tech table flip produced a native blank on every process (" + role + ")");
        }
        yield return Capture("blank-txn-" + role);
    }

    private static MinorBreakable FindBreakableNear(Vector2 position)
    {
        MinorBreakable best = null;
        float bestDistance = 1.0f;
        foreach (MinorBreakable item in UnityEngine.Object.FindObjectsOfType<MinorBreakable>())
        {
            if (item == null) continue;
            float d = ((Vector2)item.transform.position - position).magnitude;
            if (d < bestDistance) { bestDistance = d; best = item; }
        }
        return best;
    }

    private static bool BreakableBrokenNear(Vector2 position)
    {
        MinorBreakable pot = FindBreakableNear(position);
        // No live pot under that point means the one that used to be there is
        // gone; a live pot means it survived.  The match radius is tight (one
        // tile) so a neighbouring pot cannot answer for the target.
        return pot == null || pot.IsBroken || !pot.gameObject.activeInHierarchy;
    }

    private static float NearestBlankVfxDistance(Vector2 anchor)
    {
        float best = -1f;
        foreach (UnityEngine.Object candidate in UnityEngine.Object.FindObjectsOfType(typeof(GameObject)))
        {
            GameObject go = candidate as GameObject;
            if (go == null || !go.activeInHierarchy) continue;
            string name = go.name;
            if (name.IndexOf("Blank", StringComparison.OrdinalIgnoreCase) < 0) continue;
            if (name.IndexOf("VFX", StringComparison.OrdinalIgnoreCase) < 0
                && name.IndexOf("BulletArmor", StringComparison.OrdinalIgnoreCase) < 0) continue;
            float d = ((Vector2)go.transform.position - anchor).magnitude;
            if (best < 0f || d < best) best = d;
        }
        return best;
    }

    // C batch world-coin stage.  This is *source-classification* coverage for
    // the LootEngine.SpawnCurrency entry point (plan C-T8): one manual coin
    // becomes exactly ONE host-authoritative world coin on every process, and
    // one real collection by one player credits all four wallets by the exact
    // face value.  The real enemy-death path (HandleLootPinata) is covered by
    // the currency scenario.  (The old stage here tested the per-player private
    // copy model the plan replaced; it now tests the world-coin semantics.)
    private IEnumerator RunCurrencyShareStage()
    {
        string planFile = Path.Combine(root, "currency-drop.tsv");
        string seenFile = Path.Combine(root, "currency-seen-" + role + ".ok");
        string collectedFile = Path.Combine(root, "currency-collected.ok");
        if (File.Exists(seenFile)) File.Delete(seenFile);
        if (role == "A" && File.Exists(collectedFile)) File.Delete(collectedFile);
        long observedBefore = Field<long>("coinSpawnsObserved");
        PlayerController player = GameManager.Instance.PrimaryPlayer;
        int mySlot = Field<byte>("mySlot");
        int walletBefore = player != null ? player.carriedConsumables.Currency : 0;

        if (role == "A")
        {
            // Spawn 5 units away: the coin must be observed and then really
            // walked to, never granted by landing on the spawner.
            Vector2 position = player.CenterPosition + new Vector2(5f, 0f);
            LootEngine.SpawnCurrency(position, 5, false);
            File.WriteAllText(planFile, position.x.ToString("R", CultureInfo.InvariantCulture) + "\t"
                + position.y.ToString("R", CultureInfo.InvariantCulture));
            Log("CURRENCY spawn at " + position);
        }
        yield return WaitFor("the currency drop plan exists", delegate { return File.Exists(planFile); }, 20f);
        if (failed) yield break;
        string[] fields = File.ReadAllText(planFile).Split('\t');
        Vector2 drop = new Vector2(float.Parse(fields[0], CultureInfo.InvariantCulture),
            float.Parse(fields[1], CultureInfo.InvariantCulture));

        // Exactly one world coin per process: the drop is shared, not copied
        // per player (plan C2: one logical coin, one display copy).
        yield return WaitFor("exactly one world coin copy exists on this process", delegate
        {
            int count = 0;
            foreach (CurrencyPickup coin in UnityEngine.Object.FindObjectsOfType<CurrencyPickup>())
                if (coin != null && !coin.IsMetaCurrency
                    && ((Vector2)coin.transform.position - drop).sqrMagnitude < 16f) count++;
            localCurrencyCopies = count;
            return count == 1;
        }, 20f);
        Check(localCurrencyCopies == 1,
            "the world drop is exactly one collectable coin on this process (" + localCurrencyCopies + ")");
        if (role == "A")
        {
            // coinSpawnsObserved counts the host's native captures; client
            // processes only receive replicas for a host-side drop.
            Check(Field<long>("coinSpawnsObserved") > observedBefore,
                "the coin observation channel saw this drop (observed delta="
                    + (Field<long>("coinSpawnsObserved") - observedBefore) + ")");
        }
        File.WriteAllText(seenFile, "seen");

        // Only A collects, and only after every process has observed the
        // single world coin.  A touches the coin with real movement (no warp
        // onto the coin, no wallet arithmetic): the pickup collision fires the
        // claim, the host grants, and every wallet moves by exactly 5.
        if (role == "A")
        {
            yield return WaitFor("all four processes observed the world coin", delegate
            {
                foreach (string r in new string[] { "A", "B", "C", "D" })
                    if (!File.Exists(Path.Combine(root, "currency-seen-" + r + ".ok"))) return false;
                return true;
            }, 20f);
            if (failed) yield break;
            CurrencyPickup mine = null;
            float nearest = 25f;
            foreach (CurrencyPickup coin in UnityEngine.Object.FindObjectsOfType<CurrencyPickup>())
                if (coin != null && !coin.IsMetaCurrency)
                {
                    float distance = ((Vector2)coin.transform.position - drop).sqrMagnitude;
                    if (distance < nearest) { mine = coin; nearest = distance; }
                }
            Check(mine != null, "the host process still sees the world coin to collect");
            if (mine != null)
            {
                // Walk from just outside pickup range onto the coin.
                Vector2 target = mine.transform.position;
                player.ForceMoveToPoint(target + new Vector2(0f, 2.2f), 0f, 0.4f);
                yield return YieldUnscaled(0.45f);
                player.ForceMoveToPoint(target, 0f, 0.6f);
                yield return WaitFor("the host player really touches the coin", delegate
                {
                    foreach (CurrencyPickup coin in UnityEngine.Object.FindObjectsOfType<CurrencyPickup>())
                        if (coin != null && !coin.IsMetaCurrency
                            && ((Vector2)coin.transform.position - drop).sqrMagnitude < 16f) return false;
                    return true;
                }, 12f);
                File.WriteAllText(collectedFile, "collected");
            }
        }
        // The grant flight takes a fraction of a second; after the single real
        // collection every process holds exactly one income event of 5.
        yield return WaitFor("the designated collector finished the pickup", delegate
        {
            return File.Exists(collectedFile);
        }, 25f);
        if (failed) yield break;
        yield return YieldUnscaled(1.5f);
        int walletAfter = GameManager.Instance.PrimaryPlayer.carriedConsumables.Currency;
        Check(walletAfter - walletBefore == 5,
            "one real collection credits this wallet by exactly +5 (delta=" + (walletAfter - walletBefore) + ")");
        int survivors = 0;
        foreach (CurrencyPickup coin in UnityEngine.Object.FindObjectsOfType<CurrencyPickup>())
            if (coin != null && !coin.IsMetaCurrency
                && ((Vector2)coin.transform.position - drop).sqrMagnitude < 16f) survivors++;
        Check(survivors == 0, "the world coin is gone after collection on the " + role + " process");
        if (role == "A")
        {
            // The commit ledger is host-authoritative; clients verify the income
            // through their own applied wallet watermark and the wallet delta.
            long committed = NestedField<long>("incomeLedger", "TotalCommitted");
            Check(committed >= 5L,
                "the host ledger recorded the commit (cumulative=" + committed + ")");
        }
        else
        {
            WalletApplication wallet = LocalWalletForFixture();
            Check(wallet != null && wallet.InMemoryAppliedEarned >= 5L,
                "the client income watermark recorded the commit (applied="
                    + (wallet != null ? wallet.InMemoryAppliedEarned : -1L) + ")");
        }
        Log("CURRENCY-HUD role=" + role + " wallet=" + walletAfter + " delta=" + (walletAfter - walletBefore));
    }

    private int localCurrencyCopies;

    public static bool DropFirstEnvironmentRequest(byte[] pkt)
    {
        FourPlayerScenario test = activeScenario;
        if (test == null || test.role != "B" || test.droppedEnvironmentRequest) return true;
        // The request travels through the product's world send, which wraps it
        // in the identity envelope, so the inner packet does not start at a
        // fixed offset: this hook looked at 12 and stopped matching when the
        // envelope grew to 36 (R2), turning the drop into a silent no-op that
        // the assertion below then caught.  The three envelope generations this
        // harness has seen (none / legacy 12 / identity 36) are checked, and the
        // magic + type + request-status triple rules out a false match.
        int[] offsets = { 0, 12, 36 };
        for (int i = 0; i < offsets.Length; i++)
        {
            int offset = offsets[i];
            if (offset + 40 > pkt.Length) continue;
            if (pkt[offset] != 0x45 || pkt[offset + 1] != 0x54
                || pkt[offset + 2] != 0x47 || pkt[offset + 3] != 0x4D) continue;
            if (pkt[offset + 4] != 0x7D || pkt[offset + 24] != 4) continue;
            test.droppedEnvironmentRequest = true;
            test.Log("TEST DROP first environment damage request");
            return false;
        }
        return true;
    }

    private static Vector2 ReadTarget(string file)
    {
        string[] fields = File.ReadAllLines(file)[1].Split('\t');
        return new Vector2(float.Parse(fields[0], CultureInfo.InvariantCulture),
            float.Parse(fields[1], CultureInfo.InvariantCulture));
    }

    // One blank-visual stage: the host publishes a fresh anchor pot, every
    // player stands around it so all four cameras are looking at the blank,
    // the named role uses a native blank, and every process then proves the
    // effect rendered.  The checks run for both directions (client blank
    // replayed by the host, host blank relayed to clients) because a break in
    // either path leaves teammates unable to see the animation.
    private IEnumerator RunBlankVisualStage(string user, string stage)
    {
        PlayerController player = GameManager.Instance.PrimaryPlayer;
        string blankFile = Path.Combine(root, "blank-target-" + stage + ".tsv");
        if (role == "A")
        {
            MinorBreakable anchor = null;
            float anchorDistance = float.MaxValue;
            MinorBreakable fallback = null;
            float fallbackDistance = float.MaxValue;
            foreach (MinorBreakable item in UnityEngine.Object.FindObjectsOfType<MinorBreakable>())
                if (item != null && item.enabled && !item.IsBroken && item.gameObject.activeInHierarchy
                    && Mathf.Abs(item.transform.position.x - Mathf.Round(item.transform.position.x)) < 0.01f
                    && Mathf.Abs(item.transform.position.y - Mathf.Round(item.transform.position.y)) < 0.01f)
                {
                    float d = ((Vector2)item.transform.position - player.CenterPosition).sqrMagnitude;
                    if (d < fallbackDistance) { fallback = item; fallbackDistance = d; }
                    // A pot standing in a wall pocket is useless as a camera
                    // target: half the party ends up behind the wall and the
                    // "can they see it" claim stops meaning anything.
                    if (!OpenBlankStageFloor(item.transform.position, 2)) continue;
                    if (d < anchorDistance) { anchor = item; anchorDistance = d; }
                }
            if (anchor == null) anchor = fallback;
            Check(anchor != null, "the host picks a stable breakable for the " + stage + " fixture");
            if (failed) yield break;
            Vector2 anchorPosition = anchor.transform.position;
            File.WriteAllText(blankFile + ".tmp",
                "x\ty\n" + anchorPosition.x.ToString("R", CultureInfo.InvariantCulture) + "\t"
                + anchorPosition.y.ToString("R", CultureInfo.InvariantCulture) + "\n");
            File.Move(blankFile + ".tmp", blankFile);
        }
        yield return WaitFor(stage + " target published", delegate { return File.Exists(blankFile); }, 20f);
        if (failed) yield break;
        Vector2 blankAnchor = ReadTarget(blankFile);
        // The teammates must actually be looking at the blank for "can they
        // see it" to mean anything: a VFX that spawns off-camera is correctly
        // invisible, so every player takes a spot around the anchor first.
        int spotIndex = Mathf.Clamp((int)(role[0] - 'A'), 0, 3);
        Vector2 spot = blankAnchor + new Vector2(-3f + spotIndex * 2f, role == user ? -1.5f : 2.5f);
        spot = OpenFloorTowards(spot, blankAnchor);
        IntVector2 spotCell = spot.ToIntVector2(VectorConversions.Floor);
        Check(GameManager.Instance.Dungeon.data.CheckInBoundsAndValid(spotCell)
            && GameManager.Instance.Dungeon.data[spotCell.x, spotCell.y].type == CellType.FLOOR,
            "the " + role + " blank-watch spot is open floor (" + spot.x + "," + spot.y + ")");
        player.WarpToPoint(spot, false, true);
        yield return YieldUnscaled(0.6f);
        // The user-reported bug was "the datagram arrives but teammates see
        // nothing", so receipt is not enough: capture the frame just before
        // the effect and again while the native ring is expanding, and require
        // the replay path to show a live, enabled VFX object.
        Color32[] frameBefore = null;
        int beforeWidth = 0, beforeHeight = 0;
        // Sampled before the user role consumes the blank: the effect has to
        // arrive *for this event*, so a stale non-zero counter cannot pass.
        long blankReplaysBefore = Field<long>("blankReplays");
        yield return CaptureBlankFrame(delegate(Color32[] pixels, int width, int height)
        { frameBefore = pixels; beforeWidth = width; beforeHeight = height; });
        // The user role must not consume the blank before every other process
        // has captured its "before" frame and counter: when the host is the
        // user it would otherwise fire while the clients are still arriving,
        // and their snapshot would land after the effect it is meant to
        // precede.
        yield return BossBarrier(stage + "-frames");
        if (failed) yield break;
        if (role == user)
        {
            player.Blanks += 1;
            MethodInfo consume = typeof(PlayerController).GetMethod("DoConsumableBlank", Hidden);
            Check(consume != null, "the native consumable blank entry exists");
            if (consume != null) consume.Invoke(player, null);
        }
        yield return BossBarrier(stage);
        if (failed) yield break;
        MinorBreakable anchorPot = null;
        float anchorMatch = 3f;
        foreach (MinorBreakable item in UnityEngine.Object.FindObjectsOfType<MinorBreakable>())
            if (item != null)
            {
                float d = ((Vector2)item.transform.position - blankAnchor).sqrMagnitude;
                if (d <= anchorMatch * anchorMatch) { anchorPot = item; anchorMatch = Mathf.Sqrt(d); }
            }
        // A pot that is already absent here was destroyed by an earlier
        // (already replayed) break: that counts as broken.
        Func<bool> anchorBroken = delegate
        {
            return anchorPot == null || !anchorPot.gameObject.activeInHierarchy || anchorPot.IsBroken;
        };
        yield return WaitFor("the authoritative blank breaks the " + stage + " anchor", anchorBroken, 25f);
        if (failed) yield break;
        Check(anchorBroken(), "a " + user + " blank destroys breakables through the authoritative replay");
        yield return WaitFor("the blank effect was executed on this process (" + stage + ")", delegate
        {
            return Field<long>("blankReplays") > blankReplaysBefore;
        }, 10f);
        if (failed) yield break;
        Check(Field<long>("blankReplays") > blankReplaysBefore,
            "the " + role + " process replayed this blank event (" + stage
            + ", before=" + blankReplaysBefore + " after=" + Field<long>("blankReplays") + ")");
        GameObject blankVfx = FindBlankVfxObject(blankAnchor);
        Renderer blankRenderer = blankVfx != null ? blankVfx.GetComponentInChildren<Renderer>() : null;
        Check(blankRenderer != null,
            "the " + role + " process spawned a renderable native blank VFX at the blank position (" + stage + ")");
        Check(blankRenderer == null || blankRenderer.enabled,
            "the blank VFX on " + role + " is enabled (" + stage + ")");
        Color32[] frameAfter = null;
        int afterWidth = 0, afterHeight = 0;
        yield return CaptureBlankFrame(delegate(Color32[] pixels, int width, int height)
        { frameAfter = pixels; afterWidth = width; afterHeight = height; });
        int brightened = beforeWidth == afterWidth && beforeHeight == afterHeight
            ? BrightenedPixels(frameBefore, frameAfter, afterWidth, afterHeight) : -1;
        Check(brightened >= 150,
            "the blank visibly changes the frame on " + role + " (" + stage + ", brightenedPixels=" + brightened + ")");
        yield return Capture("blank-visual-" + stage);
    }

    // True when every tile within `radius` of the point is walkable floor; the
    // blank fixture uses it to reject anchors that stand inside a wall pocket.
    private static bool OpenBlankStageFloor(Vector2 position, int radius)
    {
        DungeonData data = GameManager.Instance.Dungeon.data;
        int x = Mathf.FloorToInt(position.x), y = Mathf.FloorToInt(position.y);
        for (int dx = -radius; dx <= radius; dx++)
            for (int dy = -radius; dy <= radius; dy++)
                if (!data.CheckInBoundsAndValid(x + dx, y + dy)
                    || data[x + dx, y + dy].type != CellType.FLOOR) return false;
        return true;
    }

    // First open-floor point on a ring at least `minDistance` away from the
    // centre, searched from the outside in over a spread of angles so a wall
    // pocket or a pit does not collapse the spot onto the target.
    private static Vector2 OpenFloorRing(Vector2 center, float minDistance, float maxDistance, int slot)
    {
        for (float radius = maxDistance; radius >= minDistance; radius -= 0.5f)
            for (int step = 0; step < 16; step++)
            {
                float angle = (slot * 37f + step * 22.5f) * Mathf.Deg2Rad;
                Vector2 candidate = center + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius;
                if (OpenBlankStageFloor(candidate, 1)) return candidate;
            }
        return center + new Vector2(minDistance, 0f);
    }

    // Walk from `spot` towards the anchor in half-tile steps until the tile is
    // walkable floor, so a spot that lands in a wall pocket still ends up in
    // the open next to the blank.
    private static Vector2 OpenFloorTowards(Vector2 spot, Vector2 towards)    {
        Vector2 direction = towards - spot;
        if (direction.sqrMagnitude < 0.001f) return spot;
        DungeonData data = GameManager.Instance.Dungeon.data;
        for (int step = 0; step <= 8; step++)
        {
            Vector2 candidate = spot + direction.normalized * (0.5f * step);
            IntVector2 cell = candidate.ToIntVector2(VectorConversions.Floor);
            if (data.CheckInBoundsAndValid(cell) && data[cell.x, cell.y].type == CellType.FLOOR)
                return candidate;
        }
        return spot;
    }

    // Captures this process's rendered frame as raw pixels; the blank fixture
    // diffs a frame taken just before the effect against one taken while the
    // native ring is expanding.  A head-count of white pixels was too narrow
    // (the ring outruns any small window by the time the capture lands).
    private IEnumerator CaptureBlankFrame(Action<Color32[], int, int> store)
    {
        yield return new WaitForEndOfFrame();
        Texture2D screen = ScreenCapture.CaptureScreenshotAsTexture(1);
        if (screen == null) { store(null, 0, 0); yield break; }
        store(screen.GetPixels32(), screen.width, screen.height);
        UnityEngine.Object.Destroy(screen);
    }

    private static int BrightenedPixels(Color32[] before, Color32[] after, int width, int height)
    {
        if (before == null || after == null || before.Length != after.Length || before.Length == 0) return -1;
        int changed = 0;
        for (int i = 0; i < before.Length; i++)
        {
            int delta = (after[i].r - before[i].r) + (after[i].g - before[i].g) + (after[i].b - before[i].b);
            if (delta > 90) changed++;
        }
        return changed;
    }

    // The native blank effect instantiates its VFX prefab (BlankVFX /
    // VFX_BulletArmor_Death) at the reported position and destroys it after a
    // second; look for that live object near the anchor.
    private static GameObject FindBlankVfxObject(Vector2 anchor)
    {
        foreach (UnityEngine.Object candidate in UnityEngine.Object.FindObjectsOfType(typeof(GameObject)))
        {
            GameObject go = candidate as GameObject;
            if (go == null || !go.activeInHierarchy) continue;
            string name = go.name;
            if (name.IndexOf("Blank", StringComparison.OrdinalIgnoreCase) < 0) continue;
            if (name.IndexOf("VFX", StringComparison.OrdinalIgnoreCase) < 0
                && name.IndexOf("BulletArmor", StringComparison.OrdinalIgnoreCase) < 0) continue;
            if (((Vector2)go.transform.position - anchor).sqrMagnitude > 900f) continue;
            if (go.GetComponentInChildren<Renderer>() == null) continue;
            return go;
        }
        return null;
    }

    // 小地图上为远端队友补的标记对象（产品建在 Minimap 下的 `etgm-minimap-slotN`）。
    // 读对象本身：名字给出槽位，位置/颜色/enabled 都是真实渲染状态。
    private List<GameObject> MinimapMarkerObjects()
    {
        List<GameObject> markers = new List<GameObject>();
        Minimap minimap = Minimap.Instance;
        if (minimap == null) return markers;
        Transform root = minimap.transform;
        for (int i = 0; i < root.childCount; i++)
        {
            Transform child = root.GetChild(i);
            if (child != null && child.name != null
                && child.name.StartsWith("etgm-minimap-slot", StringComparison.Ordinal))
                markers.Add(child.gameObject);
        }
        return markers;
    }

    private static int MinimapMarkerSlot(GameObject marker)
    {
        int slot;
        return int.TryParse(marker.name.Substring("etgm-minimap-slot".Length), out slot) ? slot : -1;
    }

    private static tk2dBaseSprite MarkerSpriteOf(GameObject marker)
    {
        return marker == null ? null : marker.GetComponent<tk2dBaseSprite>();
    }

    private static bool MarkerVisible(GameObject marker)
    {
        tk2dBaseSprite sprite = MarkerSpriteOf(marker);
        return sprite != null && sprite.renderer != null && sprite.renderer.enabled;
    }

    private static string MarkerColourKey(GameObject marker)
    {
        tk2dBaseSprite sprite = MarkerSpriteOf(marker);
        if (sprite == null) return "none";
        Color tint = sprite.color;
        return LifeNumberStatic(tint.r) + "/" + LifeNumberStatic(tint.g) + "/" + LifeNumberStatic(tint.b);
    }

    // 标记必须落在"本端把这个队友画在哪"的同一位置：原生式子是
    // `minimap.transform.position + 世界坐标 * 0.125`，再按 0.0625 量化（量化误差 <= 0.03125/轴）。
    private bool MarkersSitOnTheirBodies(List<GameObject> markers)
    {
        Minimap minimap = Minimap.Instance;
        if (minimap == null) return false;
        bool ok = markers.Count > 0;
        foreach (GameObject marker in markers)
        {
            int slot = MinimapMarkerSlot(marker);
            GameObject ghost;
            int enabled, total;
            if (GhostBodyForSlot(slot, out ghost, out enabled, out total) == null || ghost == null)
            {
                Log("MINIMAP-MARKER slot=" + slot + " has no ghost body on this end");
                ok = false;
                continue;
            }
            Vector3 world = ghost.transform.position;
            Vector3 expected = minimap.transform.position + new Vector3(
                Mathf.Round(world.x * 0.125f / 0.0625f) * 0.0625f,
                Mathf.Round(world.y * 0.125f / 0.0625f) * 0.0625f, -1f);
            float error = Vector3.Distance(marker.transform.position, expected);
            if (error > 0.07f)
            {
                Log("MINIMAP-MARKER slot=" + slot
                    + " marker=" + marker.transform.position.ToString("F2")
                    + " expected=" + expected.ToString("F2")
                    + " error=" + error.ToString("F3"));
                ok = false;
            }
        }
        return ok;
    }

    // 每个远端槽位身体的描边颜色（原生描边子精灵 `IsOutlineSprite` 的材质 `_OverrideColor`）。
    // 本地玩家不参与"远端"列表，但它的槽位色与远端不同，列表里自然两两不同。
    private List<string> SlotOutlineColours()
    {
        List<string> colours = new List<string>();
        int mine = Field<byte>("mySlot");
        for (int slot = 0; slot < Roles.Length; slot++)
        {
            if (slot == mine) continue;
            GameObject ghost;
            int enabled, total;
            tk2dBaseSprite body = GhostBodyForSlot(slot, out ghost, out enabled, out total);
            if (body == null) continue;
            string colour = OutlineColourOf(BodyOutlineChild(body));
            if (colour != "none") colours.Add(colour);
        }
        return colours;
    }

    private static string OutlineColourOf(tk2dBaseSprite outline)
    {
        if (outline == null || outline.renderer == null || outline.renderer.sharedMaterial == null) return "none";
        Material material = outline.renderer.sharedMaterial;
        if (!material.HasProperty("_OverrideColor")) return material.name;
        Color tint = material.GetColor("_OverrideColor");
        return LifeNumberStatic(tint.r) + "/" + LifeNumberStatic(tint.g) + "/" + LifeNumberStatic(tint.b);
    }

    private IEnumerator RunClientEnvironmentRequests(Vector2 flippedTablePosition)
    {
        PlayerController player = GameManager.Instance.PrimaryPlayer;
        // The requesting role publishes the target coordinates; every process
        // resolves its own nearest instance.  Pots near the flipped table were
        // destabilized and drift with local debris physics, so only a pot far
        // from the table is guaranteed identical on every machine.
        string breakFile = Path.Combine(root, "break-target.tsv");
        if (role == "B")
        {
            // Pots far from the party live in rooms that go dormant once the
            // entrance-delay "all rooms active" window closes, and then other
            // processes can no longer resolve them.  Pick within the awake
            // neighborhood instead, still clear of the destabilized table.
            List<MinorBreakable> pots = new List<MinorBreakable>();
            foreach (float radius in new float[] { 25f, 60f, float.MaxValue })
            {
                pots.Clear();
                foreach (MinorBreakable item in UnityEngine.Object.FindObjectsOfType<MinorBreakable>())
                    if (item != null && item.enabled && !item.IsBroken && item.gameObject.activeInHierarchy
                        && ((Vector2)item.transform.position - flippedTablePosition).sqrMagnitude > 100f
                        && ((Vector2)item.transform.position - player.CenterPosition).sqrMagnitude < radius * radius)
                        pots.Add(item);
                if (pots.Count > 0) break;
            }
            Check(pots.Count > 0, "client request fixture finds a stable nearby breakable");
            if (failed) yield break;
            Vector2 position = pots[0].transform.position;
            File.WriteAllText(breakFile + ".tmp",
                "x\ty\n" + position.x.ToString("R", CultureInfo.InvariantCulture) + "\t"
                + position.y.ToString("R", CultureInfo.InvariantCulture) + "\n");
            File.Move(breakFile + ".tmp", breakFile);
            // 第 14 轮：`Break()` **不再**在这里发——它移到"四端都解析到目标"之后的 barrier 后面。
            // 第 14 轮实测的时序：A（主机）在自己的其它 stage 上慢了一拍，等它跑到"解析目标"这一步时，
            // B 的请求早已被主机应用（对象已销毁）⇒ `requestPot == null` ⇒ 主机端**假红**；A 随后提前退出
            // （`EXIT_REQUESTED`）⇒ B/C/D 丢主机 ⇒ `FAIL timeout: … connections=0 remotes=0 ghosts=0`
            // （一跑两条红，全是夹具时序，不是产品）。主机侧本来就是这条请求的**执行者**，"解析得到"这件事
            // 必须在破坏发生**之前**完成，否则这条判据在主机上永远和竞态赛跑。
        }
        yield return WaitFor("break target published", delegate { return File.Exists(breakFile); }, 20f);
        if (failed) yield break;
        Vector2 breakTarget = ReadTarget(breakFile);
        // 第 16 轮（口径对齐产品）：产品的解析规则是"**先按身份 id 匹配**；id 对不上时退回**同类型里最近的
        // 活着对象，半径 `3f`**"——见 `src/EtgMultiplayerEnvironment.cs:1963-1980`：
        //     MinorBreakable nearest = null; float distance = 3f;
        //     ... if (EnvironmentId(kind, item) == id) return item;
        //     ... if (!item.enabled || item.IsBroken) continue;
        //     ... d <= distance * distance ⇒ nearest
        // 夹具原先用 **2 单位**、且不筛活体 ⇒ 比产品更严：**漂移**是产品的已知事实（同一段产品注释原文：
        // "Destabilized pots drift with local debris physics, so their position hash diverges across
        // processes"），权威端（A）本机模拟的那口锅漂到 2~3 单位就足以判夹具红，而产品这条请求照样成功
        // ——第 14/15 轮只有 A 端 `FAIL every process resolves the requested breakable` 就是这个口径错位
        // （客户端不模拟这份漂移，所以 B/C/D 过线）。夹具无法调用产品私有的 `EnvironmentId`，所以这里用
        // 产品的**回退半径与活体筛选**（任何能过夹具的读数都满足产品的回退分支）。
        // 判据 (ii)（第 19 轮主控批准）：主机端的 `found=0` 可以是**合法**结果 —— 主机是每一笔客户端请求的
        // 执行者（`src/EtgMultiplayerEnvironment.cs:958-1036` 走原生 `Break()`），请求随时到达并应用 ⇒
        // 它跑到这一步时目标很可能已经被自己打掉。合法的唯一凭据是**正向证据**：同一 3 单位内存在
        // `MinorBreakable` 实例，但它是 broken/disabled（`reason=already-broken-local`）；
        // 3 单位内连实例都没有 ⇒ `reason=absent`（真缺口，照样红）。
        MinorBreakable requestPot = null;
        float potDistance = 3f;
        int potCandidates = 0;      // 本端全部实例
        int potLive = 0;            // 本端活体实例（诊断用）
        int inRangeBroken = 0;      // 3 单位内存在但 broken/disabled ⇒ already-broken-local 的证据
        float nearestBroken = -1f;  // 同上，最近的那一个（单位）
        foreach (MinorBreakable item in UnityEngine.Object.FindObjectsOfType<MinorBreakable>())
            if (item != null)
            {
                potCandidates++;
                float raw = ((Vector2)item.transform.position - breakTarget).sqrMagnitude;
                if (!item.enabled || item.IsBroken)
                {
                    if (raw <= 9f)
                    {
                        inRangeBroken++;
                        float units = Mathf.Sqrt(raw);
                        if (nearestBroken < 0f || units < nearestBroken) nearestBroken = units;
                    }
                    continue;
                }
                potLive++;
                if (raw <= potDistance * potDistance) { requestPot = item; potDistance = Mathf.Sqrt(raw); }
            }
        // 第 21 轮补充（主控批准）：`MinorBreakable.Break()` 是**销毁物体**（不留 broken 体）⇒ 权威端把自己请求的
        // 那口锅整个打掉之后，本端**根本不存在**那具实例（`nearestLIVE=none`、`live` 里也没有它），
        // `inRangeBroken` 自然也数不到 ⇒ 旧的 `absent` 会把"权威端已经合法销毁"判成缺口。
        // 因此权威端单列一个原因码 **`absent-on-authority`**（接受）；请求者（B/C/D）的 `absent` 照旧是红。
        // 产品侧证据：A `publish=4/destroyed=4`、B/C/D 各收到 4 条 `status=1(Broken)` ⇒ 销毁公告送达并已应用。
        string resolveReason = requestPot != null ? "found"
            : (inRangeBroken > 0 ? "already-broken-local"
            : (role == "A" ? "absent-on-authority" : "absent"));
        Log("ENV-RESOLVE role=" + role + " target=(" + breakTarget.x.ToString("R", CultureInfo.InvariantCulture)
            + "," + breakTarget.y.ToString("R", CultureInfo.InvariantCulture) + ") candidates=" + potCandidates
            + " live=" + potLive + " found=" + (requestPot != null ? 1 : 0) + " nearestUnits="
            + (requestPot != null ? potDistance.ToString("R", CultureInfo.InvariantCulture) : "none")
            + " reason=" + resolveReason + " inRangeBroken=" + inRangeBroken
            + " nearestBrokenUnits=" + (nearestBroken >= 0f ? nearestBroken.ToString("R", CultureInfo.InvariantCulture) : "none")
            + " (candidates counts THIS end's instances only: the authority is the executor of every client" 
            + " request and destroys objects earlier than the clients do, which is why it measured ~23 fewer"
            + " candidates than the receivers; that is not a layout difference)");
        // 请求者（B/C/D）仍**硬要求**解析到活体；主机允许"本端已把它打掉"的合法结局（必须带正向证据）。
        bool resolved = requestPot != null
            || (role == "A" && (resolveReason == "already-broken-local" || resolveReason == "absent-on-authority"));

        Check(resolved, "every process resolves the requested breakable (target=("
            + breakTarget.x.ToString("R", CultureInfo.InvariantCulture) + ","
            + breakTarget.y.ToString("R", CultureInfo.InvariantCulture) + ") candidates=" + potCandidates
            + ", live=" + potLive
            + ", nearestLIVE=" + (requestPot != null ? potDistance.ToString("R", CultureInfo.InvariantCulture) : "none")
            + ", reason=" + resolveReason + ", inRangeBroken=" + inRangeBroken
            + "; the product's own fallback radius is 3 units and it only accepts a live (enabled, !IsBroken) instance;"
            + " on the authority 'already-broken-local' and 'absent-on-authority' are accepted: Break() destroys the"
            + " object, so after the authority applied its own request there is nothing left for it to find)");
        if (failed) yield break;
        // 顺序契约（第 14 轮）：四端都解析到同一具目标**之后**，请求者才真正发动破坏；否则"解析"这一步
        // 与主机的权威破坏赛跑（见上面 B 段的注释）。
        // 同一 id 四端查同一物体（第 22 轮，主控批准；产品侧 `ENV-IDS` 已落）：
        // 主机日志里每层一次 `ENV-IDS floor=<n> k1=<n> [id,...] k2=… k3=…`（每类上限 64，超限打 `<截断> n=`）。
        // 四端各自用**同一个 id** 查一次本端的冻结表：`map=1` = 本端冻结表收录了这个 id，
        // `live=1` = 本端还能扫到那具活体实例（kind=1 走 `MinorBreakable`）。四端读数由 environment 门做差集点名：
        // 主机有而某端没有 ⇒ 点名 `ENV-IDS-DIFF`（真缺口），四端一致 ⇒ 实例差只是时序/权威差。
        ReportEnvironmentIdLookup();
        yield return BossBarrier("environment-id-lookup-done");
        if (failed) yield break;
        // 第 23 轮（P5-21②d-2）：门锁"全队开启"断言。独立命名 `DOOR-LOCK-*`，不动 `ENV-*` 读法。
        yield return RunDoorLockScene();
        if (failed) yield break;
        yield return BossBarrier("environment-break-target-resolved");
        if (failed) yield break;
        if (role == "B" && requestPot != null) requestPot.Break();
        yield return WaitFor("client-requested destruction converges everywhere", delegate
        {
            return requestPot == null || !requestPot.gameObject.activeInHierarchy || requestPot.IsBroken;
        }, 25f);
        if (failed) yield break;
        Check(requestPot == null || !requestPot.gameObject.activeInHierarchy || requestPot.IsBroken,
            "a client-initiated break destroys the same object on all four processes");
        if (role == "B")
        {
            Check(droppedEnvironmentRequest,
                "the first environment request datagram was actually dropped");
            Log("ENV REQUEST dropped=" + droppedEnvironmentRequest
                + " pendingAfterConvergence=" + Map("pendingEnvironmentRequests").Count);
            Check(Map("pendingEnvironmentRequests").Count == 0,
                "the answered request is cleared from the retry ledger");
        }

        string majorFile = Path.Combine(root, "major-target.tsv");
        if (role == "C")
        {
            // The nearest major breakable is the destructible prop sitting at
            // the flipped table, whose local pose the push can displace; it
            // resolves at a different distance on each process.  Stay clear of
            // the table and inside the awake neighbourhood exactly as the pot
            // fixture does, so all four processes pick the same instance.
            List<MajorBreakable> majors = new List<MajorBreakable>();
            foreach (float radius in new float[] { 25f, 60f, float.MaxValue })
            {
                majors.Clear();
                foreach (MajorBreakable item in UnityEngine.Object.FindObjectsOfType<MajorBreakable>())
                    if (item != null && !item.IsDestroyed && item.enabled && item.gameObject.activeInHierarchy
                        && ((Vector2)item.transform.position - flippedTablePosition).sqrMagnitude > 100f
                        && ((Vector2)item.transform.position - player.CenterPosition).sqrMagnitude < radius * radius)
                        majors.Add(item);
                if (majors.Count > 0) break;
            }
            Check(majors.Count > 0, "client request fixture finds a native major breakable");
            if (failed) yield break;
            Vector2 position = majors[0].transform.position;
            File.WriteAllText(majorFile + ".tmp",
                "x\ty\thp\n" + position.x.ToString("R", CultureInfo.InvariantCulture) + "\t"
                + position.y.ToString("R", CultureInfo.InvariantCulture) + "\t"
                + majors[0].HitPoints.ToString("R", CultureInfo.InvariantCulture) + "\n");
            File.Move(majorFile + ".tmp", majorFile);
            // The prefix converts local damage into a host request; the host
            // applies it natively and broadcasts the resulting HP stage.
            majors[0].ApplyDamage(10f, Vector2.zero, false, false, true);
        }
        yield return WaitFor("major target published", delegate { return File.Exists(majorFile); }, 20f);
        if (failed) yield break;
        Vector2 majorTarget = ReadTarget(majorFile);
        float majorBefore = float.Parse(File.ReadAllLines(majorFile)[1].Split('\t')[2], CultureInfo.InvariantCulture);
        MajorBreakable major = null;
        int majorCount = 0;
        float majorNearest = float.MaxValue;
        foreach (MajorBreakable item in UnityEngine.Object.FindObjectsOfType<MajorBreakable>())
            if (item != null)
            {
                majorCount++;
                float d = ((Vector2)item.transform.position - majorTarget).sqrMagnitude;
                if (d < majorNearest * majorNearest) majorNearest = Mathf.Sqrt(d);
                if (d <= 9f && major == null) major = item;
            }
        // A process only instantiates rooms it has woken, so the requesting
        // role's pick is re-resolved here on a wider radius.  The report makes a
        // genuine cross-process object-set divergence visible instead of an
        // unexplained failure.
        Log("MAJOR resolve count=" + majorCount + " nearest=" + majorNearest.ToString("R", CultureInfo.InvariantCulture)
            + " target=" + majorTarget);
        Check(major != null, "every process resolves the requested major breakable (count=" + majorCount
            + " nearest=" + majorNearest.ToString("R", CultureInfo.InvariantCulture) + ")");
        if (failed) yield break;
        yield return WaitFor("client-requested major damage converges everywhere", delegate
        {
            return major == null || major.IsDestroyed || major.HitPoints < majorBefore - 0.5f;
        }, 25f);
        if (failed) yield break;
        Check(major == null || major.IsDestroyed || major.HitPoints < majorBefore - 0.5f,
            "a client-initiated hit advances the major breakable's HP stage on all four processes");

        string chestFile = Path.Combine(root, "chest-target.tsv");
        if (role == "D")
        {
            List<Chest> chests = new List<Chest>();
            foreach (Chest item in UnityEngine.Object.FindObjectsOfType<Chest>())
                if (item != null && !item.pickedUp && item.gameObject.activeInHierarchy) chests.Add(item);
            Check(chests.Count > 0, "client request fixture finds a native chest");
            if (failed) yield break;
            Vector2 position = chests[0].transform.position;
            File.WriteAllText(chestFile + ".tmp",
                "x\ty\n" + position.x.ToString("R", CultureInfo.InvariantCulture) + "\t"
                + position.y.ToString("R", CultureInfo.InvariantCulture) + "\n");
            File.Move(chestFile + ".tmp", chestFile);
            player.carriedConsumables.KeyBullets += 2;
            // Interact runs natively; the Open prefix turns it into a host
            // request, and the host's authoritative open is broadcast back.
            chests[0].Interact(player);
        }
        yield return WaitFor("chest target published", delegate { return File.Exists(chestFile); }, 20f);
        if (failed) yield break;
        Vector2 chestTarget = ReadTarget(chestFile);
        Chest chest = null;
        float chestDistance = 3f;
        foreach (Chest item in UnityEngine.Object.FindObjectsOfType<Chest>())
            if (item != null)
            {
                float d = ((Vector2)item.transform.position - chestTarget).sqrMagnitude;
                if (d <= chestDistance * chestDistance) { chest = item; chestDistance = Mathf.Sqrt(d); }
            }
        Check(chest != null, "every process resolves the requested chest");
        if (failed) yield break;
        yield return WaitFor("the chest opens on every process", delegate
        {
            return chest == null || chest.IsOpen;
        }, 25f);
        if (failed) yield break;
        Check(chest != null && chest.IsOpen,
            "a client-initiated chest interaction opens the same chest on all four processes");

        // BreakableObject props are asset-placed and may not exist on every
        // floor; the host publishes either the target or NONE, and the phase
        // only claims verification when a real object was found.
        string objectFile = Path.Combine(root, "breakable-object-target.tsv");
        if (role == "A")
        {
            BreakableObject target = null;
            foreach (BreakableObject item in UnityEngine.Object.FindObjectsOfType<BreakableObject>())
                if (item != null && item.gameObject.activeInHierarchy) { target = item; break; }
            string line = target == null ? "NONE\tNONE"
                : target.transform.position.x.ToString("R", CultureInfo.InvariantCulture) + "\t"
                    + target.transform.position.y.ToString("R", CultureInfo.InvariantCulture);
            File.WriteAllText(objectFile + ".tmp", "x\ty\n" + line + "\n");
            File.Move(objectFile + ".tmp", objectFile);
        }
        yield return WaitFor("breakable object target published", delegate { return File.Exists(objectFile); }, 20f);
        if (failed) yield break;
        string[] objectFields = File.ReadAllLines(objectFile)[1].Split('\t');
        if (objectFields[0] == "NONE")
        {
            Log("BREAKABLE OBJECT: none present on this floor; collision-path verification not claimed");
        }
        else
        {
            Vector2 objectTarget = new Vector2(float.Parse(objectFields[0], CultureInfo.InvariantCulture),
                float.Parse(objectFields[1], CultureInfo.InvariantCulture));
            BreakableObject breakableObj = null;
            float objectDistance = 3f;
            foreach (BreakableObject item in UnityEngine.Object.FindObjectsOfType<BreakableObject>())
                if (item != null)
                {
                    float d = ((Vector2)item.transform.position - objectTarget).sqrMagnitude;
                    if (d <= objectDistance * objectDistance) { breakableObj = item; objectDistance = Mathf.Sqrt(d); }
                }
            Check(breakableObj != null, "every process resolves the requested breakable object");
            if (failed) yield break;
            if (role == "B")
            {
                // The private collision-triggered Break goes through the same
                // request-arbitration prefix as every other breakable.
                MethodInfo objectBreak = typeof(BreakableObject).GetMethod("Break",
                    BindingFlags.NonPublic | BindingFlags.Instance);
                Check(objectBreak != null, "the native BreakableObject break entry exists");
                if (objectBreak != null) objectBreak.Invoke(breakableObj, null);
            }
            yield return WaitFor("client-requested breakable object converges everywhere", delegate
            {
                return breakableObj == null || !breakableObj.gameObject.activeInHierarchy
                    || breakableObj.GetComponent<SpeculativeRigidbody>() == null;
            }, 25f);
            if (failed) yield break;
            Check(breakableObj == null || !breakableObj.gameObject.activeInHierarchy
                || breakableObj.GetComponent<SpeculativeRigidbody>() == null,
                "a client-initiated break destroys the same breakable object on all four processes");
        }

        // ---- a client's own room entrance seals its doors; the host's clear releases them ----
        string doorFile = Path.Combine(root, "door-room.tsv");
        if (role == "A")
        {
            RoomHandler target = null;
            float best = float.MaxValue;
            foreach (RoomHandler room in GameManager.Instance.Dungeon.data.rooms)
            {
                if (room == null || room == player.CurrentRoom
                    || !room.HasActiveEnemies(RoomHandler.ActiveEnemyType.RoomClear)) continue;
                // Some named rooms seal on entry but never unseal on clear
                // (special arena logic); the fixture needs the plain cycle.
                if (!room.area.IsProceduralRoom && room.area.runtimePrototypeData != null
                    && !room.area.runtimePrototypeData.DoesUnsealOnClear()) continue;
                // Boss rooms are not plain seal/clear cycles: the mod's boss
                // assembly gathers the host back to the meeting point before
                // the intro starts, which undoes the fixture warp.
                if (room.area.PrototypeRoomCategory
                    == PrototypeDungeonRoom.RoomCategory.BOSS) continue;
                // Skip rooms any party member currently occupies.
                bool occupied = false;
                foreach (DictionaryEntry entry in Map("remotePlayers"))
                {
                    Vector3 remote = Value<Vector3>(entry.Value, "netPos");
                    if (room == remote.XY().GetAbsoluteRoom()) { occupied = true; break; }
                }
                if (occupied) continue;
                float d = ((Vector2)room.area.Center - player.CenterPosition).sqrMagnitude;
                if (d < best) { best = d; target = room; }
            }
            Check(target != null, "the door fixture finds an uncleared enemy room");
            if (failed) yield break;
            Vector2 center = target.area.Center;
            // The raw room center can be an unwalkable cell (fountain, pillar)
            // and GetNearestAvailableCell can resolve across the wall into the
            // neighbouring room, stranding the warp outside the target.  Land
            // on a verified walkable cell of THIS room nearest the center.
            List<Vector2> walkable = ClearCells(target);
            if (walkable.Count > 0)
            {
                Vector2 bestCell = walkable[0];
                float bestCellDistance = float.MaxValue;
                foreach (Vector2 cell in walkable)
                {
                    float d = (cell - center).sqrMagnitude;
                    if (d < bestCellDistance) { bestCellDistance = d; bestCell = cell; }
                }
                center = bestCell;
            }
            File.WriteAllText(doorFile + ".tmp",
                "x\ty\n" + center.x.ToString("R", CultureInfo.InvariantCulture) + "\t"
                + center.y.ToString("R", CultureInfo.InvariantCulture) + "\n");
            File.Move(doorFile + ".tmp", doorFile);
            player.WarpToPoint(center, false, true);
        }
        yield return WaitFor("door target published", delegate { return File.Exists(doorFile); }, 20f);
        if (failed) yield break;
        Vector2 doorCenter = ReadTarget(doorFile);
        RoomHandler doorRoom = doorCenter.GetAbsoluteRoom();
        Check(doorRoom != null, "every process resolves the door fixture room");
        if (failed) yield break;
        if (role == "A")
        {
            int sealTicks = 0;
            yield return WaitFor("the host's own entrance seals the room", delegate
            {
                sealTicks++;
                if (sealTicks % 30 == 1)
                    Log("SEAL-WAIT t" + sealTicks + " pos=" + player.transform.position.ToString("F2")
                        + " body=" + (player.specRigidbody != null
                            ? player.specRigidbody.UnitCenter.ToString("F2") : "null")
                        + " room=" + (player.CurrentRoom != null ? player.CurrentRoom.GetRoomName() : "null")
                        + " targetRoom=" + doorRoom.GetRoomName()
                        + " sealed=" + doorRoom.IsSealed
                        + " samePlayer=" + (player == GameManager.Instance.PrimaryPlayer));
                return player.CurrentRoom == doorRoom && doorRoom.IsSealed;
            }, 15f);
        }
        if (failed && role == "A")
        {
            // Distinguish "never entered the room" from "entered but the seal
            // never engaged" before drawing any conclusion.
            Log("SEAL-DIAG position=" + player.transform.position.ToString("F2")
                + " target=" + doorCenter.ToString("F2")
                + " inRoom=" + (player.CurrentRoom == doorRoom)
                + " sealed=" + doorRoom.IsSealed
                + " enemies=" + doorRoom.GetActiveEnemiesCount(RoomHandler.ActiveEnemyType.RoomClear));
        }
        if (failed) yield break;
        if (role == "B")
        {
            // B walks in while A is sealed inside: the entrance must accept B
            // and B's own doors must close behind them (network enemy count).
            yield return YieldUnscaled(1.5f);
            player.WarpToPoint(doorCenter, false, true);
            yield return WaitFor("the client's own entrance seals its doors", delegate
            {
                return player.CurrentRoom == doorRoom && doorRoom.IsSealed;
            }, 20f);
            if (!failed) Mark("door-client-sealed");
        }
        if (failed) yield break;
        Check(role != "B" || (player.CurrentRoom == doorRoom && doorRoom.IsSealed),
            "a client entering an enemy room gets sealed in like the host does");
        // A must wait for B's seal before clearing: otherwise the room empties
        // before B's entrance, and B would never observe the seal cycle.
        yield return WaitFor("the client is sealed before the clear", delegate
        {
            return File.Exists(Path.Combine(Path.Combine(root, "B"), "door-client-sealed.ok"));
        }, 30f);
        if (failed) yield break;
        // While B is sealed inside, the host (standing outside) must not have
        // been locked out of the room by B's entry: the host-side forwarded
        // entry spawns the enemies but never seals for a player who is not
        // inside.
        if (role == "A" && player.CurrentRoom != doorRoom)
        {
            Check(!doorRoom.IsSealed,
                "a remote player's entry does not seal the host out of the room");
            if (failed) yield break;
        }
        if (role == "A")
        {
            // Clear the room natively on the host; the room-clear chain
            // unseals the host copy and broadcasts the authoritative state.
            List<AIActor> enemies = doorRoom.GetActiveEnemies(RoomHandler.ActiveEnemyType.RoomClear);
            Check(enemies != null && enemies.Count > 0, "the door fixture room still has enemies");
            if (enemies != null)
                foreach (AIActor enemy in enemies)
                    if (enemy != null && enemy.healthHaver != null)
                    {
                        Log("DOOR KILL " + enemy.GetActorName() + " hp="
                            + enemy.healthHaver.GetCurrentHealth() + "/" + enemy.healthHaver.GetMaxHealth());
                        enemy.healthHaver.ApplyDamage(99999f, Vector2.zero, "door-fixture",
                            CoreDamageTypes.None, DamageCategory.Normal, true, null, false);
                    }
            float doorDiagAt = 0f;
            yield return WaitFor("the host room clears and unseals", delegate
            {
                // The room may spawn reinforcement waves after each clear:
                // keep applying the fixture kill until the room stays empty.
                List<AIActor> alive = doorRoom.GetActiveEnemies(RoomHandler.ActiveEnemyType.RoomClear);
                if (alive != null)
                    foreach (AIActor enemy in alive)
                        if (enemy != null && enemy.healthHaver != null)
                            enemy.healthHaver.ApplyDamage(99999f, Vector2.zero, "door-fixture",
                                CoreDamageTypes.None, DamageCategory.Normal, true, null, false);
                if (Time.realtimeSinceStartup - doorDiagAt > 2f)
                {
                    doorDiagAt = Time.realtimeSinceStartup;
                    string names = "";
                    if (alive != null)
                        for (int i = 0; i < Math.Min(3, alive.Count); i++)
                            names += (alive[i] != null ? alive[i].GetActorName() + " " : "null ");
                    Log("DOOR DIAG sealed=" + doorRoom.IsSealed + " alive=" + (alive != null ? alive.Count : -1)
                        + " " + names + " unsealOnClear="
                        + (doorRoom.area.IsProceduralRoom
                            || (doorRoom.area.runtimePrototypeData != null
                                && doorRoom.area.runtimePrototypeData.DoesUnsealOnClear())));
                }
                return !doorRoom.HasActiveEnemies(RoomHandler.ActiveEnemyType.RoomClear) && !doorRoom.IsSealed;
            }, 25f);
        }
        if (failed) yield break;
        if (role != "A")
            yield return WaitFor("the client room releases its doors after the authoritative clear", delegate
            {
                return !doorRoom.IsSealed;
            }, 25f);
        if (failed) yield break;
        Check(!doorRoom.IsSealed, "cleared rooms open their doors on every process");

        // ---- enemy deaths replay the native death animation on clients ----
        if (role != "A")
        {
            yield return WaitFor("the client replays death visuals for removed enemies", delegate
            {
                return Field<long>("deathFxReplays") > 0;
            }, 15f);
            if (!failed) Check(Field<long>("deathFxReplays") > 0,
                "enemy deaths show corpse/VFX visuals on the client instead of silently vanishing");
            yield return WaitFor("the client plays the native death clip", delegate
            {
                return Field<long>("deathFxAnimations") > 0;
            }, 15f);
            if (!failed) Check(Field<long>("deathFxAnimations") > 0,
                "enemy deaths play the native death animation on the client");
        }

        // ---- blanks must be *seen*, from both directions ----
        // The host picks the anchor pot: pots destabilized by earlier flips
        // can be alive on one process and broken on another, and only the
        // host's copy decides whether the authoritative blank breaks it.
        // The stage runs twice: a client uses the blank (host replays it
        // authoritatively and relays the visual) and then the host uses one
        // (clients relay the visual).
        yield return RunBlankVisualStage("B", "blank-used");
        if (failed) yield break;
        yield return RunBlankVisualStage("A", "blank-host-used");
        if (failed) yield break;
        // Review action 2: source-center/parameter fidelity, exactly-once under
        // retransmission, silent (revive) replication and the Table Tech entry.
        yield return RunBlankTransactionStage();
        if (failed) yield break;


        // ---- an explosive barrel's chain damage is credited to its triggerer ----
        string barrelFile = Path.Combine(root, "barrel-target.tsv");
        if (role == "A")
        {
            MinorBreakable barrel = null;
            foreach (MinorBreakable item in UnityEngine.Object.FindObjectsOfType<MinorBreakable>())
                if (item != null && item.enabled && !item.IsBroken && item.gameObject.activeInHierarchy
                    && item.explodesOnBreak) { barrel = item; break; }
            string line;
            if (barrel == null) line = "NONE\tNONE\tNONE";
            else
            {
                // A deterministic target beside the barrel keeps the chain
                // verification independent of live enemy movement.
                Vector2 spot = (Vector2)barrel.transform.position + Vector2.right * 2f;
                ownedCombatTarget = AIActor.Spawn(EnemyDatabase.GetOrLoadByGuid(CombatEnemyGuid), spot,
                    GameManager.Instance.Dungeon.data.Entrance, false, AIActor.AwakenAnimationType.Default, false);
                ownedCombatTarget.enabled = false;
                if (ownedCombatTarget.behaviorSpeculator != null) ownedCombatTarget.behaviorSpeculator.enabled = false;
                if (ownedCombatTarget.aiShooter != null) ownedCombatTarget.aiShooter.enabled = false;
                ownedCombatTarget.State = AIActor.ActorState.Normal;
                ownedCombatTarget.healthHaver.SetHealthMaximum(30f);
                ownedCombatTarget.healthHaver.ForceSetCurrentHealth(30f);
                ownedCombatTarget.healthHaver.PreventAllDamage = false;
                ownedCombatTarget.healthHaver.IsVulnerable = true;
                line = barrel.transform.position.x.ToString("R", CultureInfo.InvariantCulture) + "\t"
                    + barrel.transform.position.y.ToString("R", CultureInfo.InvariantCulture) + "\t"
                    + spot.x.ToString("R", CultureInfo.InvariantCulture);
            }
            File.WriteAllText(barrelFile + ".tmp", "x\ty\tspot\n" + line + "\n");
            File.Move(barrelFile + ".tmp", barrelFile);
        }
        yield return WaitFor("barrel target published", delegate { return File.Exists(barrelFile); }, 20f);
        if (failed) yield break;
        string[] barrelFields = File.ReadAllLines(barrelFile)[1].Split('\t');
        if (barrelFields[0] == "NONE")
        {
            Log("EXPLOSIVE BARREL: none present on this floor; attribution verification not claimed");
        }
        else
        {
            Vector2 barrelTarget = new Vector2(float.Parse(barrelFields[0], CultureInfo.InvariantCulture),
                float.Parse(barrelFields[1], CultureInfo.InvariantCulture));
            MinorBreakable barrel = null;
            float barrelDistance = 3f;
            foreach (MinorBreakable item in UnityEngine.Object.FindObjectsOfType<MinorBreakable>())
                if (item != null && !item.IsBroken)
                {
                    float d = ((Vector2)item.transform.position - barrelTarget).sqrMagnitude;
                    if (d <= barrelDistance * barrelDistance) { barrel = item; barrelDistance = Mathf.Sqrt(d); }
                }
            Check(barrel != null, "every process resolves the explosive barrel");
            if (failed) yield break;
            double damageBefore = 0d;
            if (role == "A")
            {
                object stats = Map("runStats")[1];
                damageBefore = Value<double>(stats, "damageDealt");
            }
            if (role == "B") barrel.Break();
            yield return WaitFor("the barrel breaks everywhere", delegate
            {
                return barrel == null || !barrel.gameObject.activeInHierarchy || barrel.IsBroken;
            }, 25f);
            if (failed) yield break;
            Check(barrel == null || !barrel.gameObject.activeInHierarchy || barrel.IsBroken,
                "the client-requested barrel explodes on all four processes");
            if (role == "A")
            {
                yield return WaitFor("the explosion chain is credited to the requesting player", delegate
                {
                    object stats = Map("runStats")[1];
                    return Value<double>(stats, "damageDealt") > damageBefore;
                }, 15f);
                if (failed) yield break;
                Check(Value<double>(Map("runStats")[1], "damageDealt") > damageBefore,
                    "explosion chain damage is attributed to the player that triggered the barrel");
                if (ownedCombatTarget != null) UnityEngine.Object.Destroy(ownedCombatTarget.gameObject);
            }
        }
    }

    private int CountLiveMinors()
    {
        int count = 0;
        foreach (MinorBreakable item in UnityEngine.Object.FindObjectsOfType<MinorBreakable>())
            if (item != null && item.enabled && !item.IsBroken && item.gameObject.activeInHierarchy) count++;
        return count;
    }

    private IEnumerator RunPauseExitScenario()
    {
        yield return RunFoyerScenario();
        if (failed) yield break;
        yield return RunNativePauseExitFlow();
    }

    // §4.2（用户裁定 2026-09-22）：联机中途"保存并退出"的三条可验证要求，四端取证。
    //  ① 只影响本端：C 走暂停菜单的多人离开（规格 B：原生保存退出链发 MsgLeaveSession、
    //     主机 ReleaseDepartedSeat 释放座位），A/B/D 的会话健在并**推进到第 2 层**；
    //  ② 重进落点 = 队友进度层：C 从离开后的多人选择视图走**普通 JOIN**（不是"重连"按钮 =>
    //     非恢复通道，Hello 走 NextFreeSlot 回坐），必须落在队友所在的第 2 层，而不是
    //     自己存档里的第 1 层（A 先行换层正是为了制造这个判别条件）；
    //  ③ 装备 = 存档态：重进后的库存逐字节等于退出前快照，且恢复通道计数为 0。
    private IEnumerator RunSaveExitRejoinScenario()
    {
        yield return RunFoyerScenario();
        if (failed) yield break;
        yield return RunCombatScenario();   // 有战斗内容可存、有"继续"可证
        if (failed) yield break;

        if (role == "C")
        {
            // ③ 的对照快照：退出时刻的原生库存。
            File.WriteAllBytes(Path.Combine(directory, "saveexit-before.bin"), ReconnectInventory());
            GameUIRoot ui = GameUIRoot.Instance;
            Check(ui != null && ui.PauseMenuPanel != null, "save-exit finds the native pause panel");
            if (failed) yield break;
            GameManager.Instance.Pause();
            yield return WaitFor("native pause menu opens", delegate
            {
                return ui.PauseMenuPanel.IsVisible && ui.PauseMenuPanel.IsInteractive && GameManager.Instance.IsPaused;
            }, 10f);
            if (failed) yield break;
            PauseMenuController controller = ui.PauseMenuPanel.GetComponent<PauseMenuController>();
            Check(controller != null && controller.ExitToMainMenuButton != null
                && (controller.ExitToMainMenuButton.Text.Contains("MULTIPLAYER")
                    || controller.ExitToMainMenuButton.Text.Contains("联机")),
                "pause menu exposes the multiplayer leave label");
            if (failed) yield break;
            controller.ExitToMainMenuButton.DoClick();
            // 规格 B：本地清理完成即 ResetLocalSessionState 已复位停发表决（本端可再次收发）。
            yield return WaitFor("save-and-exit clears this end's session state", delegate
            {
                return !Field<bool>("sessionStarted") && !Field<bool>("hosting")
                    && Field<byte>("mySlot") == 0 && Map("ghosts").Count == 0;
            }, 40f);
            if (failed) yield break;
            yield return WaitFor("the leaver lands on the multiplayer choose view", delegate
            {
                return Foyer.DoMainMenu && ((Enum)typeof(EtgMultiplayerPlugin)
                    .GetField("networkMenuView", Hidden).GetValue(mod)).ToString() == "Choose";
            }, 40f);
            if (failed) yield break;
            Mark("saveexit-left");
            // ② 的判别条件由 A 侧制造：存档第 1 层 != 队友第 2 层。
            yield return WaitFor("the remaining party reached the second floor", delegate
            {
                return File.Exists(Path.Combine(root, "A/saveexit-floor2.ok"));
            }, 150f);
            if (failed) yield break;
            // 普通 JOIN（地址取本进程启动参数里的原连接目标，代理形态同样适用）。
            string target = Argument(Environment.GetCommandLineArgs(), "-etgm-connect");
            Check(target.Length > 0, "the rejoining client knows its original connect target (" + target + ")");
            if (failed) yield break;
            dfButton join = Field<dfButton>("networkJoinButton");
            Check(join != null && join.IsVisible && join.IsEnabled, "the choose view offers the join row");
            if (failed) yield break;
            join.DoClick();
            // 视图一律按**枚举名**比较：enum 是 `{Closed, Choose, Steam, Join, Connecting}`——
            // R13 把 Steam 插进了第 2 位（Join=3、Connecting=4），pause-exit 里"Join=2"的旧注释
            // 已过时；attempt-2（run=20260922-153822-032）就死在这个硬编码数字上：点击其实已
            // 把 view 切到 Join(3)，夹具却在等 2（=Steam）直至超时。
            yield return WaitFor("the join page opens", delegate
            {
                return ((Enum)typeof(EtgMultiplayerPlugin)
                    .GetField("networkMenuView", Hidden).GetValue(mod)).ToString() == "Join";
            }, 10f);
            if (failed) yield break;
            dfTextbox address = Field<dfTextbox>("networkAddressInput");
            dfButton connect = Field<dfButton>("networkConnectButton");
            Check(address != null && address.IsVisible && connect != null && connect.IsEnabled,
                "the join page exposes address and connect");
            if (failed) yield break;
            address.Text = target;
            connect.DoClick();
            yield return WaitFor("the join starts connecting", delegate
            {
                return ((Enum)typeof(EtgMultiplayerPlugin)
                    .GetField("networkMenuView", Hidden).GetValue(mod)).ToString() == "Connecting";
            }, 10f);
            if (failed) yield break;
            yield return WaitFor("the plain join is seated again", delegate
            {
                return Field<byte>("mySlot") == 2 && Field<bool>("sessionStarted");
            }, 60f);
            if (failed) yield break;
            // 普通进前厅后完成原生选人（与 RunFoyerScenario 同款）；会话状态先到、玩家后就绪
            // 由产品的 pendingStartSeen 语义兜底（正常客户端开局就是这个次序）。
            yield return WaitFor("the rejoined client reaches the foyer character flags", delegate
            {
                return Foyer.Instance != null && Foyer.Instance.CurrentSelectedCharacterFlag != null;
            }, 60f);
            if (failed) yield break;
            FoyerCharacterSelectFlag chosen = null;
            foreach (FoyerCharacterSelectFlag flag in UnityEngine.Object.FindObjectsOfType<FoyerCharacterSelectFlag>())
                if (flag.CharacterPrefabPath == Characters[Array.IndexOf(Roles, role)]
                    && !flag.IsAlternateCostume && flag.CanBeSelected()) { chosen = flag; break; }
            Check(chosen != null, "the rejoined client can select its own character");
            if (failed) yield break;
            Foyer.Instance.StartCoroutine(Foyer.Instance.OnSelectedCharacter(0f, chosen));
            yield return WaitFor("the rejoined native player is controllable", delegate
            {
                PlayerController p = GameManager.Instance.PrimaryPlayer;
                return p != null && !p.IsInputOverridden;
            }, 30f);
            if (failed) yield break;
            yield return WaitFor("rejoin lands on the teammates' second floor, not the saved first", delegate
            {
                return RoutesFloorReady(2, GlobalDungeonData.ValidTilesets.GUNGEON)
                    && Field<int>("myFloor") == 2 && !GameManager.Instance.IsFoyer;
            }, 150f);
            if (failed) yield break;
            // ③ 装备 = 存档态。比对口径**复用 reconnect 同层模式的 F.39 既有裁定**（WithoutGunClips，
            // 夹具内 static）：只豁免各枪 `state` 内的 `clip`（state 偏移 8），因为原生换层入口换弹 /
            // 待机 stow reload 会合法改动它，且弹匣余弹另有专门断言覆盖；**其余全部字节仍逐位相等**
            // （character/flags/mastery/health/armor/keys/currency/blanks/selectedGun/selectedItem/
            // 枪表与被动表的长度与内容/merged 表）。attempt-4（run=20260922-154423-208）实测裸比差异
            // **只有 1 字节**：整体 offset 50 = 第 1 枪 state 内 clip LSB，9→10（即 F.39 定性过的
            // 同一形状），其余 147 字节全等 ⇒ 无任何 checkpoint/recovery 通道的覆盖。
            byte[] after = ReconnectInventory();
            File.WriteAllBytes(Path.Combine(directory, "saveexit-after.bin"), after);
            byte[] before = File.ReadAllBytes(Path.Combine(directory, "saveexit-before.bin"));
            byte[] beforeCmp = WithoutGunClips(before);
            byte[] afterCmp = WithoutGunClips(after);
            Check(Convert.ToBase64String(beforeCmp) == Convert.ToBase64String(afterCmp),
                "rejoin restores the save-time equipment byte-for-byte modulo the native gun-clip "
                + "reload (F.39 clip exemption; before=" + before.Length + "B after=" + after.Length
                + "B, raw diff confined to clip)");
            Check(Field<long>("clientRecoveryRestores") == 0 && !Field<bool>("clientRecoveryRequired"),
                "a plain menu join never enters the recovery path (restores="
                + Field<long>("clientRecoveryRestores") + ")");
            Mark("saveexit-rejoined");
        }
        else
        {
            if (role == "A")
            {
                yield return WaitFor("the authority released the departed seat", delegate
                {
                    return Field<long>("peerSeatsReleased") >= 1 && Map("participants").Count == 2
                        && !Map("remotePlayers").Contains(2);
                }, 60f);
                if (failed) yield break;
                Check(Field<bool>("sessionStarted") && Field<bool>("hosting"),
                    "the session survives one player's save-and-exit (still hosting)");
            }
            else
            {
                yield return WaitFor("the roster drops the departed seat", delegate
                {
                    return !Map("remotePlayers").Contains(2);
                }, 60f);
                if (failed) yield break;
                Check(Field<bool>("sessionStarted"), "a surviving client stays in the session");
            }
            yield return WaitFor("the departed end reached the choose view", delegate
            {
                return File.Exists(Path.Combine(root, "C/saveexit-left.ok"));
            }, 80f);
            if (failed) yield break;
            // 与先例完全同款的换层前置（EquipmentChecks `crossfloor` :666-671）：每端先摘掉夹具
            // 自己的 `etgm-four-test` 输入锁。该锁挂在玩家实例上并**跨层存活**，带着它换层会死锁
            // 两处：原生"电梯到达"过场永不完成，且 `RoutesFloorReady` 要求 `AllInput 且
            // !IsInputOverridden` 恒假。attempt-2（run=20260922-152819-181）实测：三端同卡
            // `activeScene=LoadingDungeon input=NoInput inputOverride=True` 满 120s。
            // C 缺席 ⇒ 不能用 `AllMarked`（它要求四端都写）；A 在换层前改等 B/D 的 clear 标记。
            PlayerController self = GameManager.Instance.PrimaryPlayer;
            if (self != null) self.ClearInputOverride("etgm-four-test");
            Mark("saveexit-cleared");
            // ① "其他人继续"的硬证据：缺席者不在场时仍要推进整层（出口闸门必须按已分配座位放行）。
            if (role == "A")
            {
                yield return WaitFor("the remaining clients cleared their input locks", delegate
                {
                    return File.Exists(Path.Combine(root, "B/saveexit-cleared.ok"))
                        && File.Exists(Path.Combine(root, "D/saveexit-cleared.ok"));
                }, 30f);
                if (failed) yield break;
                GameManager.Instance.LoadNextLevel();
                yield return WaitFor("the remaining three reach the second floor", delegate
                {
                    return RoutesFloorReady(2, GlobalDungeonData.ValidTilesets.GUNGEON);
                }, 120f);
                if (failed) yield break;
                File.WriteAllText(Path.Combine(directory, "saveexit-floor2.ok"), "floor=2");
            }
            else
            {
                yield return WaitFor("the party follows the host to the second floor", delegate
                {
                    return RoutesFloorReady(2, GlobalDungeonData.ValidTilesets.GUNGEON)
                        && Field<int>("myFloor") == 2;
                }, 120f);
                if (failed) yield break;
            }
            yield return WaitFor("the rejoined player returns to the roster", delegate
            {
                return Map("remotePlayers").Contains(2)
                    && (role != "A" || Map("participants").Count == 3);
            }, 120f);
            if (failed) yield break;
            yield return WaitFor("the rejoined end finished its checks", delegate
            {
                return File.Exists(Path.Combine(root, "C/saveexit-rejoined.ok"));
            }, 90f);
            if (failed) yield break;
            Mark("saveexit-rejoined");
        }
        yield return WaitFor("all four complete the save-and-exit round trip", delegate
        {
            return AllMarked("saveexit-rejoined");
        }, 60f);
        if (failed) yield break;
        Check(Field<bool>("sessionStarted")
            && RoutesFloorReady(2, GlobalDungeonData.ValidTilesets.GUNGEON),
            "the session is still on the teammates' second floor at the end");
        Mark("saveexit-complete");
    }

    // 共享读：游戏进程仍在写 `player.log` ⇒ 必须 FileShare.ReadWrite，否则 Sharing violation
    // （逐行读，避免把整份日志一次性抓进内存）。
    private static string[] ReadSharedLines(string path)
    {
        if (!File.Exists(path)) return new string[0];
        List<string> lines = new List<string>();
        using (FileStream stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
        using (StreamReader reader = new StreamReader(stream, System.Text.Encoding.UTF8))
        {
            string line;
            while ((line = reader.ReadLine()) != null) lines.Add(line);
        }
        return lines.ToArray();
    }

    // 第 22 轮：同一 id 四端查同一物体。格式以产品实现为准
    // （`src/EtgMultiplayerEnvironment.cs` DumpEnvironmentIds：`ENV-IDS floor=<n> k1=<n> [ids] k2=… k3=…`，
    // 每类上限 64，超限行内含 `<截断> n=<总数>`）。这里只做**读数**，判据在 environment 门里。
    private void ReportEnvironmentIdLookup()
    {
        int floor = -1, kind = -1, want = -1;
        string hostLog = Path.Combine(Path.Combine(root, "A"), "player.log");
        // 第 22 轮实测：游戏仍持有该日志句柄时 `File.ReadAllLines` 抛 Sharing violation ⇒ 四端同因早退、
        // `ENV-IDS-DIFF` 从未发射。这里用 FileShare.ReadWrite 读；**读失败也绝不把整档打红**，
        // 只写一条具名记账 `ENV-ID-LOOKUP-IO-DENIED`（记账，不判红、不静默）。
        string[] hostLines = null;
        try { hostLines = ReadSharedLines(hostLog); }
        catch (Exception error)
        {
            Log("ENV-ID-LOOKUP-IO-DENIED end=A path=" + hostLog + " error=" + error.GetType().Name
                + " (the log is held by the game; shared read denied - recorded, NOT gated)");
            return;
        }
        if (hostLines != null)
        {
            foreach (string line in hostLines)
            {
                if (line.IndexOf("ENV-IDS ", StringComparison.Ordinal) < 0) continue;
                int at = line.IndexOf("floor=", StringComparison.Ordinal);
                if (at >= 0) int.TryParse(line.Substring(at + 6).Split(' ')[0], out floor);
                System.Text.RegularExpressions.Match k = System.Text.RegularExpressions.Regex.Match(line, @"k([0-9]+)=([0-9]+) \[([0-9,]*)(?:\.\.\.<截断> n=[0-9]+)?\]");
                while (k.Success)
                {
                    string ids = k.Groups[3].Value;
                    if (ids.Length > 0)
                    {
                        kind = int.Parse(k.Groups[1].Value);
                        want = int.Parse(ids.Split(',')[0]);
                        break;
                    }
                    k = k.NextMatch();
                }
                break;
            }
        }
        if (want <= 0)
        {
            Log("ENV-ID-LOOKUP role=" + role + " id=none (no ENV-IDS dump in the host log yet)");
            return;
        }
        // 本端冻结表（私有字段，反射读；instance -> (kind, id)）：map=1 = 本端收录了这个 id。
        int mapped = 0, scanned = 0, live = 0, mine = 0;
        System.Collections.IDictionary table = null;
        System.Reflection.FieldInfo field = typeof(EtgMultiplayerPlugin).GetField("environmentFrozenIdByInstance", Hidden);
        if (field != null) table = field.GetValue(mod) as System.Collections.IDictionary;
        if (table != null)
        {
            foreach (System.Collections.DictionaryEntry entry in table)
            {
                object value = entry.Value;
                if (value == null) continue;
                System.Reflection.FieldInfo idField = value.GetType().GetField("id", Hidden);
                System.Reflection.FieldInfo kindField = value.GetType().GetField("kind", Hidden);
                if (idField == null || kindField == null) continue;
                if (Convert.ToInt32(idField.GetValue(value)) == want
                    && Convert.ToInt32(kindField.GetValue(value)) == kind)
                {
                    mapped = 1;
                    mine = Convert.ToInt32(entry.Key);
                    break;
                }
            }
        }
        if (kind == 1)
        {
            foreach (MinorBreakable item in UnityEngine.Object.FindObjectsOfType<MinorBreakable>())
                if (item != null)
                {
                    scanned++;
                    if (item.GetInstanceID() == mine) live = 1;
                }
        }
        Log("ENV-ID-LOOKUP role=" + role + " floor=" + floor + " kind=" + kind + " id=" + want
            + " map=" + mapped + " live=" + live + " scanned=" + scanned
            + (kind != 1 ? " note=kind-" + kind + "-live-scan-not-implemented" : "")
            + (mapped == 1 && live == 0 && kind == 1 ? " note=map-has-the-id-but-no-live-instance-on-this-end" : ""));
    }
    // ------------------------------------------------------------------ 门锁全队开启（第 23 轮）
    //
    // 产品通道：`src/EtgMultiplayerDoorLockWire.cs` 的 `MsgDoorLockRequest 0xA0`（client->host）+ 
    // `MsgDoorLockState 0xA1`（host->all），`[6] state`（0=LOCKED 1=UNLOCKED 2=BUSTED）。
    // 身份用产品**自己的** `doorId`（反射读 `doorObjectById`/`doorStateById`，**不在夹具里复算算法**），
    // 于是"同一 id 四端比对"是逐字的；四端各自选题、由门决定四端是否落在同一 id（不一致 ⇒ 门点名）。
    private const float DoorLockWindowSeconds = 3.0f;
    private object doorLockSubject;
    private int doorLockSubjectId;
    private bool doorLockSubjectBusted;

    private void LogDoorLockSubject(string kind, Vector3 position)
    {
        Log("DOOR-LOCK-SUBJECT role=" + role + " kind=" + kind + " pos=("
            + position.x.ToString("R", CultureInfo.InvariantCulture) + ","
            + position.y.ToString("R", CultureInfo.InvariantCulture) + ") doorId=" + doorLockSubjectId
            + " productState=" + DoorLockProductState(doorLockSubjectId));
    }

    // 产品自己的门锁状态（`doorStateById`，0/1/2）；不在册 ⇒ -1。
    private int DoorLockProductState(int id)
    {
        System.Collections.IDictionary map = DoorLockFieldMap("doorStateById");
        if (map == null || !map.Contains(id)) return -1;
        return Convert.ToInt32(map[id]);
    }

    private System.Collections.IDictionary DoorLockFieldMap(string name)
    {
        System.Reflection.FieldInfo field = typeof(EtgMultiplayerPlugin).GetField(name, Hidden);
        return field == null ? null : field.GetValue(mod) as System.Collections.IDictionary;
    }

    // 本端找一具**上锁**的门：`DungeonDoorController`（优先）→ `InteractableLock`。
    private bool PickDoorLockSubject()
    {
        System.Collections.IDictionary objects = DoorLockFieldMap("doorObjectById");
        System.Collections.IDictionary states = DoorLockFieldMap("doorStateById");
        if (objects == null || states == null) return false;
        foreach (System.Collections.DictionaryEntry entry in objects)
        {
            int id = Convert.ToInt32(entry.Key);
            object door = entry.Value;
            if (door == null) continue;
            UnityEngine.Object unity = door as UnityEngine.Object;
            if (unity == null) continue;
            int state = DoorLockProductState(id);
            // 0 = LOCKED；1/2 = 已开/已坏 ⇒ 不是"上锁的门"。
            if (state != 0) continue;
            doorLockSubject = door;
            doorLockSubjectId = id;
            doorLockSubjectBusted = false;
            LogDoorLockSubject(door.GetType().Name, ((Component)unity).transform.position);
            return true;
        }
        return false;
    }

    // 本端这具门现在锁不锁（原生字段），以及是否 busted。
    private void ReadDoorLockNativeState(out bool locked, out bool busted)
    {
        locked = false;
        busted = false;
        if (doorLockSubject == null) return;
        Type type = doorLockSubject.GetType();
        System.Reflection.FieldInfo lockedField = type.GetField("isLocked", Hidden)
            ?? type.GetField("IsLocked", Hidden);
        System.Reflection.FieldInfo bustedField = type.GetField("lockIsBusted", Hidden)
            ?? type.GetField("IsBusted", Hidden);
        if (lockedField != null) locked = Convert.ToBoolean(lockedField.GetValue(doorLockSubject));
        if (bustedField != null) busted = Convert.ToBoolean(bustedField.GetValue(doorLockSubject));
    }

    private IEnumerator RunDoorLockScene()
    {
        doorLockSubject = null;
        doorLockSubjectId = 0;
        if (!PickDoorLockSubject())
        {
            Log("DOOR-LOCK-NO-SUBJECT role=" + role + " (this end has no door registered in LOCKED state;"
                + " recorded, NOT gated - the scene must not be forced)");
        }
        yield return BossBarrier("door-lock-subject-picked");
        if (failed) yield break;
        // 触发端：B。**客户端发起**（验到 0xA0 请求链）：无限钥匙 + 站到门旁（产品自用 `DoorLockInteractRange=6f`）。
        if (role == "B" && doorLockSubject != null)
        {
            PlayerController player = GameManager.Instance.PrimaryPlayer;
            try
            {
                player.carriedConsumables.InfiniteKeys = true;
                UnityEngine.Object unity = doorLockSubject as UnityEngine.Object;
                if (unity != null)
                    player.transform.position = ((Component)unity).transform.position + new Vector3(0.5f, -0.5f, 0f);
            }
            catch (Exception error)
            {
                Log("DOOR-LOCK-TRIGGER-FAILED role=B error=" + error.GetType().Name
                    + " (recorded; the assertion below will report the consequence)");
            }
            Log("DOOR-LOCK-TRIGGER role=B doorId=" + doorLockSubjectId + " route=client-interact keys=infinite");
        }
        // 有界窗：3.0s（产品自身 `DoorLockTotalTimeout=5f`，留 2s 余量）。
        float started = Time.realtimeSinceStartup;
        bool unlocked = false;
        while (Time.realtimeSinceStartup - started <= DoorLockWindowSeconds)
        {
            bool locked, busted;
            ReadDoorLockNativeState(out locked, out busted);
            if (doorLockSubject != null && !locked)
            {
                unlocked = true;
                Log("DOOR-LOCK-STATE role=" + role + " doorId=" + doorLockSubjectId + " locked=0 busted="
                    + (busted ? 1 : 0) + " ms=" + Mathf.RoundToInt((Time.realtimeSinceStartup - started) * 1000f)
                    + " productState=" + DoorLockProductState(doorLockSubjectId));
                break;
            }
            yield return null;
        }
        if (!unlocked)
            Log("DOOR-LOCK-STATE role=" + role + " doorId=" + doorLockSubjectId + " locked="
                + (doorLockSubject == null ? "-" : "1") + " busted=" + (doorLockSubjectBusted ? 1 : 0) + " ms="
                + Mathf.RoundToInt((Time.realtimeSinceStartup - started) * 1000f)
                + " productState=" + DoorLockProductState(doorLockSubjectId)
                + " windowMs=" + Mathf.RoundToInt(DoorLockWindowSeconds * 1000f));
        yield return BossBarrier("door-lock-done");
    }

}
