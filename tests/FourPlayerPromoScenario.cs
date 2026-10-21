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
    private StreamWriter promoFrames, promoEntities, promoPlayers, promoWire, promoBeats;
    private Texture2D promoTexture;
    private Coroutine promoRecorder;
    private string promoBeat, promoFramesDirectory;
    private long promoStartTicks;
    private int promoFrameIndex, promoFirstFrame, promoPressFrame = -1, promoReleaseFrame = -1;
    private bool promoHolding, promoRecording;
    private float promoNextFrame;
    private int promoProjectiles;
    private RoomHandler promoRoom;
    private Gun promoGun;
    private readonly HashSet<int> promoBossIds = new HashSet<int>();
    private readonly CultureInfo promoCulture = CultureInfo.InvariantCulture;

    private void OnApplicationFocus(bool focused)
    {
        if (promoFrames == null) return;
        Log("PROMO-FOCUS utcTicks=" + DateTime.UtcNow.Ticks + " focused=" + focused
            + " frame=" + Time.frameCount + " beat=" + promoBeat
            + " paused=" + (GameManager.HasInstance && GameManager.Instance.IsPaused)
            + " background=" + Application.runInBackground);
    }

    private static string PromoNumber(float value)
    {
        return value.ToString("R", CultureInfo.InvariantCulture);
    }

    private int PromoFloor()
    {
        return Field<int>(role == "A" ? "hostFloorCounter" : "myFloor");
    }

    private StreamWriter PromoWriter(string name, string header)
    {
        StreamWriter writer = new StreamWriter(Path.Combine(directory, name), false, new UTF8Encoding(false), 65536);
        writer.WriteLine(header);
        return writer;
    }

    private void StartPromoRecorder()
    {
        promoFramesDirectory = Path.Combine(directory, "promo-frames");
        Directory.CreateDirectory(promoFramesDirectory);
        promoFrames = PromoWriter("promo-frames.tsv",
            "frame\tbeat\tutcTicks\tengineFrame\trealtime\twidth\theight\treadMs\tencodeMs\twriteMs\tmembers\tpeers\tghosts\tfloor\tlocalX\tlocalY\tgun\tprojectiles\tactiveBeams\tcameraX\tcameraY\tcameraSize\tfocused\tpaused");
        promoEntities = PromoWriter("promo-entities.tsv",
            "frame\tbeat\tutcTicks\tid\tguid\tsequence\tx\ty\tnetX\tnetY\tvisible\tsprite\tflipX\thp\tleft\tright\tbottom\ttop");
        promoPlayers = PromoWriter("promo-players.tsv",
            "frame\tbeat\tutcTicks\tslot\tlocal\tx\ty\tvisible");
        promoWire = PromoWriter("promo-wire.tsv",
            "utcTicks\tfloor\tid\tsequence\tx\ty\tvisible\tclip\tframe");
        promoBeats = PromoWriter("promo-beats.tsv", "beat\tstartUtcTicks\tendUtcTicks\tfirstFrame\tendFrame");
        Harmony harmony = new Harmony("com.local.etg.multiplayer.fourtest.promo");
        harmony.Patch(AccessTools.Method(typeof(EtgMultiplayerPlugin), "BroadcastWorldPacket"),
            prefix: new HarmonyMethod(typeof(FourPlayerScenario).GetMethod("ObservePromoEnemyWire")));
        harmony.Patch(AccessTools.Method(typeof(PlayerController), "Update"),
            postfix: new HarmonyMethod(typeof(FourPlayerScenario).GetMethod("ConsumePromoInputPulse")));
        promoRecorder = StartCoroutine(CapturePromoFrames());
    }

    public static void ObservePromoEnemyWire(byte[] packet)
    {
        FourPlayerScenario test = activeScenario;
        if (test == null || test.promoWire == null || test.role != "A" || packet == null
            || packet.Length < 8 || packet[4] != 0x10 || packet[6] == 0) return;
        int stride = (packet.Length - 8) / packet[6];
        if (stride != 16 || packet.Length != 8 + stride * packet[6]) return;
        long now = DateTime.UtcNow.Ticks;
        for (int offset = 8; offset < packet.Length; offset += stride)
        {
            int id = BitConverter.ToUInt16(packet, offset);
            object state = test.Map("enemyStates")[id];
            AIActor actor = state == null ? null : Value<AIActor>(state, "actor");
            if (actor == null || actor.healthHaver == null || !actor.healthHaver.IsBoss) continue;
            test.promoWire.WriteLine(string.Join("\t", new string[] {
                now.ToString(), test.PromoFloor().ToString(), id.ToString(),
                BitConverter.ToUInt32(packet, offset + 10).ToString(),
                PromoNumber(BitConverter.ToInt16(packet, offset + 2) / 16f),
                PromoNumber(BitConverter.ToInt16(packet, offset + 4) / 16f),
                (packet[offset + 6] & 4) != 0 ? "1" : "0",
                packet[offset + 7].ToString(), packet[offset + 8].ToString() }));
        }
    }

    public static void ConsumePromoInputPulse(PlayerController __instance)
    {
        FourPlayerScenario test = activeScenario;
        if (test == null || test.promoFrames == null || !GameManager.HasInstance
            || __instance != GameManager.Instance.PrimaryPlayer) return;
        if (test.promoPressFrame >= 0)
        {
            __instance.forceFireDown = false;
            test.promoPressFrame = -1;
        }
        if (test.promoReleaseFrame >= 0)
        {
            __instance.forceFireUp = false;
            test.promoReleaseFrame = -1;
        }
    }

    private void PromoTrigger(PlayerController player, bool pressed)
    {
        if (pressed == promoHolding) return;
        Log("PROMO-TRIGGER pressed=" + pressed + " time=" + PromoNumber(Time.realtimeSinceStartup)
            + " gun=" + (promoGun == null ? -1 : promoGun.PickupObjectId)
            + " charging=" + (promoGun != null && promoGun.IsCharging)
            + " charge=" + (promoGun == null ? "0" : PromoNumber(promoGun.GetChargeFraction())));
        promoHolding = pressed;
        player.forceFire = pressed;
        player.forceFireDown = pressed;
        player.forceFireUp = !pressed;
        if (pressed) promoPressFrame = Time.frameCount;
        else promoReleaseFrame = Time.frameCount;
    }

    private IEnumerator CapturePromoFrames()
    {
        while (true)
        {
            // #241: this coroutine is started directly from :73, so it bypasses the FourPlayerScenario
            // pump; the bounded wait is applied here. Failure keeps the round red (Check(false)) and
            // stops the recorder instead of silently continuing.
            yield return FourPlayerFrameWaitBound.PresentedFrame(this, "promo-capture", 2f, Log,
                delegate(string message) { Check(false, message); });
            if (failed) yield break;
            if (!promoRecording || failed || DateTime.UtcNow.Ticks < promoStartTicks
                || Time.realtimeSinceStartup < promoNextFrame) continue;
            promoNextFrame = Time.realtimeSinceStartup + 1f / 30f;
            try
            {
                if (promoTexture == null || promoTexture.width != Screen.width || promoTexture.height != Screen.height)
                {
                    if (promoTexture != null) UnityEngine.Object.Destroy(promoTexture);
                    promoTexture = new Texture2D(Screen.width, Screen.height, TextureFormat.RGB24, false);
                }
                long ticks = DateTime.UtcNow.Ticks;
                bool focused = Application.isFocused;
                bool paused = GameManager.Instance.IsPaused;
                System.Diagnostics.Stopwatch clock = System.Diagnostics.Stopwatch.StartNew();
                promoTexture.ReadPixels(new Rect(0f, 0f, Screen.width, Screen.height), 0, 0, false);
                double readMs = clock.Elapsed.TotalMilliseconds;
                byte[] jpeg = promoTexture.EncodeToJPG(92);
                double encodeMs = clock.Elapsed.TotalMilliseconds - readMs;
                File.WriteAllBytes(Path.Combine(promoFramesDirectory, promoFrameIndex.ToString("D6") + ".jpg"), jpeg);
                double writeMs = clock.Elapsed.TotalMilliseconds - readMs - encodeMs;
                PlayerController player = GameManager.Instance.PrimaryPlayer;
                Camera camera = GameManager.Instance.MainCameraController == null ? null
                    : GameManager.Instance.MainCameraController.GetComponent<Camera>();
                Vector3 cameraPosition = camera == null ? Vector3.zero : camera.transform.position;
                promoFrames.WriteLine(string.Join("\t", new string[] {
                    promoFrameIndex.ToString(), promoBeat, ticks.ToString(), Time.frameCount.ToString(),
                    PromoNumber(Time.realtimeSinceStartup), Screen.width.ToString(), Screen.height.ToString(),
                    readMs.ToString("F3", promoCulture), encodeMs.ToString("F3", promoCulture), writeMs.ToString("F3", promoCulture),
                    Field<byte>("lobbyMembers").ToString(), Map("peers").Count.ToString(), Map("ghosts").Count.ToString(),
                    PromoFloor().ToString(), player == null ? "0" : PromoNumber(player.transform.position.x),
                    player == null ? "0" : PromoNumber(player.transform.position.y),
                    player == null || player.CurrentGun == null ? "-1" : player.CurrentGun.PickupObjectId.ToString(),
                    promoProjectiles.ToString(), promoGun == null ? "0" : promoGun.ActiveBeams.Count.ToString(),
                    PromoNumber(cameraPosition.x), PromoNumber(cameraPosition.y),
                    camera == null ? "0" : PromoNumber(camera.orthographicSize),
                    focused ? "1" : "0", paused ? "1" : "0" }));
                if (player != null)
                    WritePromoPlayer(ticks, Field<byte>("mySlot"), true, player.gameObject, player.sprite);
                foreach (DictionaryEntry entry in Map("ghosts"))
                {
                    GameObject ghost = entry.Value as GameObject;
                    if (ghost != null)
                        WritePromoPlayer(ticks, Convert.ToInt32(entry.Key), false, ghost,
                            ghost.GetComponentInChildren<tk2dBaseSprite>());
                }
                foreach (int id in promoBossIds)
                {
                    object state = Map("enemyStates")[id];
                    AIActor actor = state == null ? null : Value<AIActor>(state, "actor");
                    if (actor == null || actor.sprite == null) continue;
                    Vector3 position = actor.transform.position, net = Value<Vector3>(state, "net");
                    Bounds bounds = actor.sprite.renderer.bounds;
                    Vector3 lower = camera == null ? Vector3.zero : camera.WorldToViewportPoint(bounds.min);
                    Vector3 upper = camera == null ? Vector3.zero : camera.WorldToViewportPoint(bounds.max);
                    promoEntities.WriteLine(string.Join("\t", new string[] {
                        promoFrameIndex.ToString(), promoBeat, ticks.ToString(), id.ToString(), actor.EnemyGuid,
                        Value<uint>(state, "sampleSeq").ToString(), PromoNumber(position.x), PromoNumber(position.y),
                        PromoNumber(net.x), PromoNumber(net.y),
                        actor.sprite.renderer.enabled && actor.sprite.gameObject.activeInHierarchy ? "1" : "0",
                        actor.sprite.spriteId.ToString(), actor.sprite.FlipX ? "1" : "0",
                        PromoNumber(actor.healthHaver.GetCurrentHealth()), PromoNumber(lower.x), PromoNumber(upper.x),
                        PromoNumber(lower.y), PromoNumber(upper.y) }));
                }
                if (promoBeat == "boss-entry") WritePromoIntro(ticks);
                promoFrameIndex++;
            }
            catch (Exception error)
            {
                promoRecording = false;
                Check(false, "promo framebuffer/evidence capture failed: " + error);
            }
        }
    }

    private StreamWriter promoIntro;

    private void WritePromoIntro(long ticks)
    {
        if (promoRoom == null) return;
        if (promoIntro == null)
            promoIntro = PromoWriter("promo-intro.tsv",
                "frame\tutcTicks\tid\tguid\tpath\tsprite\tcollection\tvisible\tx\ty\theight\tclip\tanimFrame\twireClip\twireFrame\tparticles\tparticleTime\tintro\tchildSequence\tchildSprite\tchildVisible\tz");
        foreach (DictionaryEntry entry in Map("enemyStates"))
        {
            AIActor actor = Value<AIActor>(entry.Value, "actor");
            if (actor == null || actor.healthHaver == null || !actor.healthHaver.IsBoss) continue;
            if (role == "A")
            {
                if (actor.ParentRoom != promoRoom) continue;
            }
            else
            {
                object frame = Map("bossFrames")[entry.Key];
                if (frame == null || Value<IntVector2>(frame, "room") != promoRoom.area.basePosition) continue;
            }
            foreach (tk2dBaseSprite original in actor.GetComponentsInChildren<tk2dBaseSprite>(true))
            {
                tk2dBaseSprite sprite = original;
                if (sprite == null || sprite.IsOutlineSprite) continue;
                string path = sprite.name;
                Transform parent = sprite.transform.parent;
                while (parent != null && parent != actor.transform)
                { path = parent.name + "/" + path; parent = parent.parent; }
                if (sprite.transform == actor.transform) path = ".";
                tk2dSpriteAnimator animator = sprite.GetComponent<tk2dSpriteAnimator>();
                uint childSequence = 0;
                int childSprite = -1, childVisible = -1;
                object children = Map("bossChildren")[entry.Key];
                if (children != null)
                    foreach (DictionaryEntry part in Value<IDictionary>(children, "parts"))
                    {
                        if (Value<tk2dBaseSprite>(part.Value, "source") != original) continue;
                        if (role != "A")
                        {
                            tk2dSprite rendered = Value<tk2dSprite>(part.Value, "sprite");
                            if (rendered != null) sprite = rendered;
                        }
                        byte[] packet = Value<byte[]>(children, "packet");
                        if (packet != null)
                        {
                            childSequence = BitConverter.ToUInt32(packet, 8);
                            for (int n = 0; n < packet[6]; n++)
                            {
                                int at = 16 + n * 44;
                                if (BitConverter.ToUInt32(packet, at) != (uint)part.Key) continue;
                                childSprite = BitConverter.ToUInt16(packet, at + 8);
                                childVisible = packet[at + 10] & 1;
                                break;
                            }
                        }
                        break;
                    }
                promoIntro.WriteLine(string.Join("\t", new string[] {
                    promoFrameIndex.ToString(), ticks.ToString(), entry.Key.ToString(), actor.EnemyGuid, path,
                    sprite.spriteId.ToString(), sprite.Collection == null ? "-" : sprite.Collection.name,
                    sprite.renderer != null && sprite.renderer.enabled && sprite.gameObject.activeInHierarchy ? "1" : "0",
                    PromoNumber(sprite.transform.position.x), PromoNumber(sprite.transform.position.y),
                    PromoNumber(sprite.HeightOffGround),
                    animator == null || animator.CurrentClip == null ? "-" : animator.CurrentClip.name,
                    animator == null || animator.CurrentClip == null ? "-1" : animator.CurrentFrame.ToString(),
                    Value<byte>(entry.Value, "clipIndex").ToString(), Value<byte>(entry.Value, "frameIndex").ToString(),
                    "-1", "-1", (role == "A" ? GameManager.IsBossIntro : Field<bool>("clientBossIntro")) ? "1" : "0",
                    childSequence.ToString(), childSprite.ToString(), childVisible.ToString(),
                    PromoNumber(sprite.transform.position.z) }));
            }
            ParticleSystem particles = null;
            if (role == "A")
            {
                GatlingGullIntroDoer gull = actor.GetComponent<GatlingGullIntroDoer>();
                if (gull != null)
                    particles = (ParticleSystem)AccessTools.Field(typeof(GatlingGullIntroDoer), "feathersSystem").GetValue(gull);
            }
            else particles = Map("bossIntroFeathers")[entry.Key] as ParticleSystem;
            if (particles != null)
                promoIntro.WriteLine(string.Join("\t", new string[] {
                    promoFrameIndex.ToString(), ticks.ToString(), entry.Key.ToString(), actor.EnemyGuid, "@feathers",
                    "-1", "-", particles.gameObject.activeInHierarchy ? "1" : "0", "0", "0", "0", "-", "-1", "0", "0",
                    particles.particleCount.ToString(), PromoNumber(particles.time),
                    (role == "A" ? GameManager.IsBossIntro : Field<bool>("clientBossIntro")) ? "1" : "0", "0", "-1", "-1", "0" }));
        }
        promoIntro.Flush();
    }

    private void WritePromoPlayer(long ticks, int slot, bool local, GameObject body, tk2dBaseSprite sprite)
    {
        bool visible = sprite != null && sprite.renderer != null && sprite.renderer.enabled
            && sprite.gameObject.activeInHierarchy && sprite.color.a > 0f;
        promoPlayers.WriteLine(string.Join("\t", new string[] {
            promoFrameIndex.ToString(), promoBeat, ticks.ToString(), slot.ToString(), local ? "1" : "0",
            PromoNumber(body.transform.position.x), PromoNumber(body.transform.position.y), visible ? "1" : "0" }));
    }

    private IEnumerator OpenPromoBeat(string name)
    {
        yield return BossBarrier("promo-ready-" + name);
        if (failed) yield break;
        string path = Path.Combine(root, "promo-start-" + name + ".txt");
        if (role == "A")
        {
            File.WriteAllText(path + ".tmp", DateTime.UtcNow.AddSeconds(0.75).Ticks.ToString(promoCulture));
            File.Move(path + ".tmp", path);
        }
        yield return WaitFor("shared UTC capture start " + name, delegate { return File.Exists(path); }, 10f);
        if (failed) yield break;
        promoStartTicks = long.Parse(File.ReadAllText(path), promoCulture);
        promoBeat = name;
        promoFirstFrame = promoFrameIndex;
        promoNextFrame = 0f;
        promoRecording = true;
        while (DateTime.UtcNow.Ticks < promoStartTicks) yield return null;
        Log("PROMO-BEAT-OPEN " + name + " utcTicks=" + promoStartTicks);
    }

    private void ClosePromoBeat()
    {
        if (promoBeat == null) return;
        promoRecording = false;
        long end = DateTime.UtcNow.Ticks;
        promoBeats.WriteLine(promoBeat + "\t" + promoStartTicks + "\t" + end + "\t"
            + promoFirstFrame + "\t" + promoFrameIndex);
        foreach (StreamWriter writer in new StreamWriter[] { promoFrames, promoEntities, promoPlayers, promoWire, promoBeats })
            writer.Flush();
        Check(promoFrameIndex > promoFirstFrame, "recorded native frames for " + promoBeat);
        Log("PROMO-BEAT-CLOSE " + promoBeat + " frames=" + (promoFrameIndex - promoFirstFrame));
        promoBeat = null;
    }

    private void SetPromoCamera(Vector2 center, float halfHeight)
    {
        CameraController controller = GameManager.Instance.MainCameraController;
        Camera camera = controller.GetComponent<Camera>();
        float zoom = Mathf.Min(1f, camera.orthographicSize / halfHeight);
        controller.SetManualControl(true, false);
        controller.OverridePosition = new Vector3(center.x, center.y, 0f);
        controller.SetZoomScaleImmediate(zoom);
    }

    private IEnumerator PromoMenu()
    {
        yield return WaitFor("promo native main menu", delegate
        {
            MainMenuFoyerController menu = UnityEngine.Object.FindObjectOfType<MainMenuFoyerController>();
            return menu != null && GameManager.HasInstance && !GameManager.Instance.IsLoadingLevel
                && (bool)typeof(MainMenuFoyerController).GetField("Initialized", Hidden).GetValue(menu);
        }, 60f);
        if (failed) yield break;
        typeof(EtgMultiplayerPlugin).GetField("winW", Hidden).SetValue(mod, 1280);
        typeof(EtgMultiplayerPlugin).GetField("winH", Hidden).SetValue(mod, 720);
        Screen.SetResolution(1280, 720, false);
        Application.targetFrameRate = 60;
        GameManager.Options.CurrentLanguage = StringTableManager.GungeonSupportedLanguages.CHINESE;
        string[] names = { "Pilot", "Convict", "Marine", "Hunter" };
        typeof(EtgMultiplayerPlugin).GetField("localPlayerName", Hidden)
            .SetValue(mod, names[Array.IndexOf(Roles, role)]);
        MainMenuFoyerController nativeMenu = UnityEngine.Object.FindObjectOfType<MainMenuFoyerController>();
        nativeMenu.UpdateMainMenuText();
        yield return WaitFor("promo capture resolution", delegate { return Screen.width == 1280 && Screen.height == 720; }, 10f);
        if (failed) yield break;
        nativeMenu.XboxLiveButton.DoClick();
        yield return WaitFor("promo native title reveal", delegate
        {
            return (bool)typeof(MainMenuFoyerController).GetMethod("IsDioramaRevealed", Hidden)
                .Invoke(nativeMenu, new object[] { false });
        }, 15f);
        if (failed) yield break;
        if (Field<dfPanel>("networkMenu") == null || !Field<dfPanel>("networkMenu").IsVisible)
            nativeMenu.XboxLiveButton.DoClick();
        yield return WaitFor("promo real network menu", delegate
        {
            return Field<dfPanel>("networkMenu") != null && Field<dfPanel>("networkMenu").IsVisible;
        }, 10f);
        if (failed) yield break;
        Field<dfButton>("menuIpTab").DoClick();
        yield return YieldUnscaled(0.4f);
        if (role == "A") Field<dfButton>("networkHostButton").DoClick();
        else
        {
            Field<dfButton>("networkJoinButton").DoClick();
            yield return YieldUnscaled(0.3f);
            NativeAddressText(Field<dfTextbox>("networkAddressInput"),
                Argument(Environment.GetCommandLineArgs(), "-etgm-menu-target"));
            Field<dfButton>("networkConnectButton").DoClick();
        }
        yield return WaitFor("promo actual IP team room", delegate
        {
            return Convert.ToBoolean(InvokeWith("TeamRoomOpen")) && Convert.ToBoolean(InvokeWith("SteamBoardActive"));
        }, 40f);
        if (failed) yield break;
        Mark("menu-ready");
        yield return WaitFor("promo four real lobby members", delegate
        {
            return AllMarked("menu-ready") && Field<byte>("lobbyMembers") == 15;
        }, 180f);
        if (failed) yield break;
        LobbyBoardEntry[] entries = (LobbyBoardEntry[])InvokeWith("TeamRoomEntries");
        Check(entries.Length == 4 && Array.TrueForAll(entries, delegate(LobbyBoardEntry entry) { return entry.Present; }),
            "promo lobby contains four actual connected members, without fabricated listings");
        if (failed) yield break;
        yield return OpenPromoBeat("lobby");
        yield return YieldUnscaled(6f);
        ClosePromoBeat();
        yield return BossBarrier("promo-lobby-recorded");
        if (failed) yield break;
        if (role == "A") Field<dfButton>("networkSteamStartButton").DoClick();
        yield return WaitFor("promo native character selector after the host starts", delegate
        {
            return !Foyer.DoMainMenu && Foyer.Instance != null && Foyer.Instance.CurrentSelectedCharacterFlag != null;
        }, 90f);
        if (failed) yield break;
        yield return SelectInitialFoyerCharacter();
        if (failed) yield break;
        yield return WaitFor("promo native selected player", delegate
        {
            return GameManager.Instance.PrimaryPlayer != null && !GameManager.Instance.PrimaryPlayer.IsInputOverridden;
        }, 20f);
        if (failed) yield break;
        Mark("selected");
        yield return WaitForRoster("promo native four-player foyer", delegate
        {
            return AllMarked("selected") && ReadyPlayers(0) && GhostVisualsReady()
                && Field<byte>("lobbyFoyerMask") == 15 && Field<FoyerGungeonDoor>("foyerPartyDoor") != null;
        }, 90f);
        if (failed) yield break;
        PlayerController player = GameManager.Instance.PrimaryPlayer;
        int index = Array.IndexOf(Roles, role);
        Vector2 entrance = Field<FoyerGungeonDoor>("foyerPartyDoor").specRigidbody.UnitCenter;
        Vector2 start = entrance + new Vector2((index - 1.5f) * 1.6f, -8f);
        IntVector2 cell = start.ToIntVector2(VectorConversions.Floor);
        Check(GameManager.Instance.Dungeon.data.CheckInBoundsAndValid(cell)
            && GameManager.Instance.Dungeon.data[cell].type == CellType.FLOOR, "promo foyer staging is native floor");
        if (failed) yield break;
        player.WarpToPoint(start, false, true);
        SetPromoCamera(entrance + Vector2.down * 5.5f, 7f);
        yield return BossBarrier("promo-foyer-staged");
        yield return YieldUnscaled(1.2f);
        yield return OpenPromoBeat("foyer");
        if (failed) yield break;
        float until = Time.realtimeSinceStartup + 6f;
        player.usingForcedInput = true;
        while (Time.realtimeSinceStartup < until && !failed)
        {
            Vector2 target = start + Vector2.up * 2.4f;
            Vector2 delta = target - player.CenterPosition;
            player.forcedInput = delta.magnitude > 0.35f ? delta.normalized * 0.3f : Vector2.zero;
            player.ForceIdleFacePoint(Vector2.up, false);
            yield return null;
        }
        player.forcedInput = Vector2.zero;
        player.usingForcedInput = false;
        ClosePromoBeat();
        GameManager.Instance.MainCameraController.SetManualControl(false, true);
        yield return BossBarrier("promo-foyer-recorded");
        if (failed) yield break;
        yield return AssembleNativeFoyer(8570796);
        if (failed) yield break;
        yield return WaitFor("promo native first floor", delegate
        {
            return RoutesFloorReady(1, GlobalDungeonData.ValidTilesets.CASTLEGEON);
        }, 90f);
    }

    private IEnumerator PromoBossEntry(string scene)
    {
        if (scene != "tt_castle")
        {
            yield return ProgressionEnsureFloor(scene, 180f);
            if (failed) yield break;
            GameManager.Instance.PrimaryPlayer.ClearInputOverride("etgm-four-test");
        }
        yield return WaitFor("promo current native floor and full party", delegate
        {
            return ProgressionSceneReady(scene) && ReadyPlayers(PromoFloor()) && GhostVisualsReady();
        }, 35f);
        if (failed) yield break;
        int bossRooms = 0;
        foreach (RoomHandler candidate in GameManager.Instance.Dungeon.data.rooms)
        {
            if (candidate.area == null
                || candidate.area.PrototypeRoomCategory != PrototypeDungeonRoom.RoomCategory.BOSS
                || candidate.area.PrototypeRoomBossSubcategory != PrototypeDungeonRoom.RoomBossSubCategory.FLOOR_BOSS) continue;
            promoRoom = candidate;
            bossRooms++;
        }
        Check(promoRoom != null && bossRooms == 1,
            "promo uses exactly one generated native BOSS/FLOOR_BOSS chamber, found=" + bossRooms);
        if (failed) yield break;
        File.WriteAllText(Path.Combine(directory, "promo-room.tsv"),
            "scene\tx\ty\twidth\theight\tname\n" + scene + "\t" + promoRoom.area.basePosition.x + "\t"
            + promoRoom.area.basePosition.y + "\t" + promoRoom.area.dimensions.x + "\t"
            + promoRoom.area.dimensions.y + "\t" + promoRoom.GetRoomName() + "\n");
        object assembly = InvokeWith("GetBossAssembly", promoRoom);
        long introsBefore = Field<long>("bossAssemblyIntrosStarted");
        long boardingsBefore = Field<long>("bossBoardingsApplied");
        Check(assembly != null && Value<bool>(assembly, "bound"), "promo native boss assembly gate is bound");
        if (failed) yield break;
        PlayerController player = GameManager.Instance.PrimaryPlayer;
        Vector2 meeting = Value<Vector2>(assembly, "meeting"), inside = Value<Vector2>(assembly, "inside");
        Vector2 forward = (inside - meeting).normalized, sideways = new Vector2(forward.y, -forward.x);
        int slot = Field<byte>("mySlot");
        Vector2 waiting = meeting + sideways * ((slot % 2) - 0.5f) - forward * (0.2f + slot / 2);
        player.WarpToPoint(waiting - forward * 4f, false, true);
        yield return BossBarrier("promo-outside-boss");
        if (failed) yield break;
        yield return OpenPromoBeat("boss-entry");
        if (failed) yield break;
        float enterDeadline = Time.realtimeSinceStartup + 30f, nextDiagnostic = 0f;
        bool introSeen = false;
        player.usingForcedInput = true;
        try
        {
            while (Time.realtimeSinceStartup < enterDeadline && !failed)
            {
                // Forced movement bypasses native input locks. Stop it at the
                // boarding handoff, before it can undo the authority's landing.
                bool approaching = Value<byte>(assembly, "phase") == 0 && player.CurrentRoom != promoRoom;
                Vector2 delta = waiting - player.CenterPosition;
                player.forcedInput = approaching && delta.sqrMagnitude > 0.16f ? delta.normalized : Vector2.zero;
                introSeen = role == "A" ? GameManager.IsBossIntro : Field<bool>("clientBossIntro");
                if (introSeen) break;
                if (Time.realtimeSinceStartup >= nextDiagnostic)
                {
                    nextDiagnostic = Time.realtimeSinceStartup + 2f;
                    Vector2[] landings = Value<Vector2[]>(assembly, "landing");
                    Log("PROMO-GATE phase=" + Value<byte>(assembly, "phase")
                        + " present=" + Value<byte>(assembly, "present") + "/" + Value<byte>(assembly, "required")
                        + " ack=" + Value<byte>(assembly, "acknowledgements")
                        + " position=" + player.transform.position + " landing=" + landings[slot]
                        + " input=" + BossCaseInputOverrideOwners(player));
                    if (role == "A")
                    {
                        List<AIActor> actors = promoRoom.GetActiveEnemies(RoomHandler.ActiveEnemyType.All);
                        Log("PROMO-INTRO-CANDIDATES count=" + (actors == null ? -1 : actors.Count)
                            + " paused=" + GameManager.Instance.IsPaused
                            + " preventPausing=" + GameManager.Instance.PreventPausing);
                        if (actors != null) foreach (AIActor actor in actors)
                        {
                            if (actor == null) continue;
                            GenericIntroDoer intro = actor.GetComponent<GenericIntroDoer>();
                            Log("PROMO-INTRO-CANDIDATE name=" + actor.name
                                + " boss=" + (actor.healthHaver != null && actor.healthHaver.IsBoss)
                                + " enabled=" + actor.enabled + " active=" + actor.gameObject.activeInHierarchy
                                + " hasShadow=" + actor.HasShadow + " shadow=" + (actor.ShadowObject != null)
                                + " state=" + actor.State + " generic=" + (intro != null)
                                + " introEnabled=" + (intro != null && intro.enabled)
                                + " gull=" + (actor.GetComponent<GatlingGullIntroDoer>() != null));
                        }
                    }
                }
                yield return null;
            }
        }
        finally
        {
            player.forcedInput = Vector2.zero;
            player.usingForcedInput = false;
        }
        Check(introSeen, "promo native boss intro reaches this client");
        if (failed) { ClosePromoBeat(); yield break; }
        yield return WaitFor("promo native boss intro returns input", delegate
        {
            return !GameManager.IsBossIntro && !Field<bool>("clientBossIntro")
                && !player.IsInputOverridden && player.CurrentRoom == promoRoom;
        }, 50f);
        ClosePromoBeat();
        if (failed) yield break;
        Check(Value<byte>(assembly, "phase") == 2
            && Field<long>("bossBoardingsApplied") == boardingsBefore + 1,
            "promo assembly commits once and releases the native input lock");
        if (role == "A")
        {
            Check(Field<long>("bossAssemblyIntrosStarted") == introsBefore + 1,
                "promo authority starts exactly one assembled native intro");
            if (promoRoom.bossTriggerZones != null)
                foreach (BossTriggerZone zone in promoRoom.bossTriggerZones)
                    if (zone != null && zone.ParentRoom == promoRoom)
                        Check(zone.HasTriggered, "promo committed native boss trigger cannot replay the intro");
        }
        yield return BossBarrier("promo-native-intro-complete");
        string idsPath = Path.Combine(root, "promo-boss-ids.tsv");
        if (role == "A")
        {
            StringBuilder ids = new StringBuilder("id\tguid\tname\n");
            foreach (DictionaryEntry entry in Map("enemyStates"))
            {
                AIActor actor = Value<AIActor>(entry.Value, "actor");
                if (actor == null || actor.healthHaver == null || !actor.healthHaver.IsBoss
                    || actor.ParentRoom != promoRoom) continue;
                ids.Append(entry.Key).Append('\t').Append(actor.EnemyGuid).Append('\t').Append(actor.name).Append('\n');
            }
            File.WriteAllText(idsPath + ".tmp", ids.ToString());
            File.Move(idsPath + ".tmp", idsPath);
        }
        yield return WaitFor("promo authority publishes the exact boss IDs", delegate { return File.Exists(idsPath); }, 10f);
        if (failed) yield break;
        foreach (string line in File.ReadAllLines(idsPath))
        {
            int id;
            if (int.TryParse(line.Split('\t')[0], out id)) promoBossIds.Add(id);
        }
        Check(promoBossIds.Count > 0, "promo has unambiguous authority boss IDs");
        yield return WaitFor("promo all authority boss replicas are present", delegate
        {
            foreach (int id in promoBossIds)
                if (!Map("enemyStates").Contains(id) || Value<AIActor>(Map("enemyStates")[id], "actor") == null) return false;
            return true;
        }, 20f);
        if (failed) yield break;
        Camera camera = GameManager.Instance.MainCameraController.GetComponent<Camera>();
        float height = Mathf.Max((promoRoom.area.dimensions.y + 3f) * 0.5f,
            (promoRoom.area.dimensions.x + 3f) * 0.5f / camera.aspect);
        SetPromoCamera(promoRoom.area.UnitCenter, height);
        yield return YieldUnscaled(0.5f);
    }

    private AIActor PromoLiveBoss()
    {
        foreach (int id in promoBossIds)
        {
            object state = Map("enemyStates")[id];
            AIActor actor = state == null ? null : Value<AIActor>(state, "actor");
            if (actor != null && actor.healthHaver != null && !actor.healthHaver.IsDead) return actor;
        }
        return null;
    }

    private IEnumerator PromoCombat()
    {
        PlayerController player = GameManager.Instance.PrimaryPlayer;
        int index = Array.IndexOf(Roles, role);
        Vector2 formation = BossFormation(promoRoom, Field<byte>("mySlot"));
        player.WarpToPoint(formation, false, true);
        bool second = Argument(Environment.GetCommandLineArgs(), "-etgm-promo-loadout") == "2";
        Gun template = index == 0 ? PickupObjectDatabase.GetById(second ? 483 : 1) as Gun
            : index == 1 ? FindMeshTestGun(second ? 2 : 0)
            : PickupObjectDatabase.GetById(index == 2 ? (second ? 503 : 506) : 21) as Gun;
        Check(template != null, "promo native varied weapon template resolves");
        if (failed) yield break;
        promoGun = player.inventory.AddGunToInventory(template, true);
        Check(promoGun != null && player.CurrentGun == promoGun, "promo native inventory equips its authored weapon");
        if (failed) yield break;
        string style = promoGun.DefaultModule.shootStyle.ToString();
        File.WriteAllText(Path.Combine(directory, "promo-loadout.tsv"),
            "role\tgun\tname\tstyle\tbeam\tcooldown\treload\tinvulnerable\n" + role + "\t" + promoGun.PickupObjectId
            + "\t" + promoGun.name + "\t" + style + "\t" + (Beams(promoGun) == null ? 0 : 1)
            + "\t" + PromoNumber(promoGun.DefaultModule.cooldownTime) + "\t" + PromoNumber(promoGun.reloadTime)
            + "\t" + (player.healthHaver.PreventAllDamage ? 1 : 0) + "\n");
        Action<Projectile, float> observe = delegate(Projectile shot, float chance)
        {
            if (shot != null)
            {
                promoProjectiles++;
                if (promoGun.DefaultModule.shootStyle == ProjectileModule.ShootStyle.Charged)
                    Log("PROMO-CHARGED-SHOT count=" + promoProjectiles + " time="
                        + PromoNumber(Time.realtimeSinceStartup) + " position=" + shot.transform.position);
            }
        };
        player.PostProcessProjectile += observe;
        try
        {
            yield return BossBarrier("promo-combat-staged");
            yield return YieldUnscaled(0.5f);
            yield return OpenPromoBeat("combat");
            if (failed) yield break;
            List<Vector2> floor = ClearCells(promoRoom);
            float started = Time.realtimeSinceStartup, nextMove = 0f, nextRoll = started + 2.5f + index * 0.3f;
            float nextCharge = started, chargeAttempt = started;
            bool charged = promoGun.DefaultModule.shootStyle == ProjectileModule.ShootStyle.Charged;
            bool beam = Beams(promoGun) != null;
            long stopTicks = promoStartTicks + 12L * TimeSpan.TicksPerSecond;
            Vector2 destination = player.CenterPosition;
            player.usingForcedInput = true;
            while (DateTime.UtcNow.Ticks < stopTicks && !failed)
            {
                AIActor boss = PromoLiveBoss();
                if (boss == null) break;
                float elapsed = Time.realtimeSinceStartup - started;
                if (Time.realtimeSinceStartup >= nextMove)
                {
                    nextMove = Time.realtimeSinceStartup + 0.7f;
                    float angle = elapsed * 0.38f + index * Mathf.PI * 0.5f;
                    Vector2 desired = new Vector2(promoRoom.area.UnitCenter.x
                        + Mathf.Cos(angle) * Mathf.Min(7f, promoRoom.area.dimensions.x * 0.25f),
                        promoRoom.area.basePosition.y + 7f + Mathf.Sin(angle) * 2f);
                    float best = float.MaxValue;
                    foreach (Vector2 cell in floor)
                        if ((cell - desired).sqrMagnitude < best)
                        {
                            destination = cell;
                            best = (cell - desired).sqrMagnitude;
                        }
                }
                Vector2 movement = destination - player.CenterPosition;
                player.forcedInput = movement.sqrMagnitude > 0.4f ? movement.normalized * 0.65f : Vector2.zero;
                Vector2 aim = boss.CenterPosition;
                player.forceAimPoint = aim;
                player.ForceIdleFacePoint(aim - player.CenterPosition, false);
                promoGun.HandleAimRotation(aim);
                bool canFire = boss.healthHaver.GetCurrentHealth() > boss.healthHaver.GetMaxHealth() * 0.18f;
                if (charged)
                {
                    // Release only after the native gun reports a full charge.
                    // Cooldown, reload, and damage interruptions remain native.
                    if (promoHolding && promoGun.IsCharging && promoGun.GetChargeFraction() >= 0.999f)
                    {
                        PromoTrigger(player, false);
                        nextCharge = Time.realtimeSinceStartup
                            + Mathf.Max(promoGun.DefaultModule.cooldownTime, promoGun.reloadTime) + 0.15f;
                    }
                    else if (promoHolding && !promoGun.IsCharging && Time.realtimeSinceStartup - chargeAttempt > 0.6f)
                    {
                        PromoTrigger(player, false);
                        nextCharge = Time.realtimeSinceStartup + 0.25f;
                    }
                    else if (!promoHolding && canFire && Time.realtimeSinceStartup >= nextCharge
                        && !player.IsDodgeRolling && !promoGun.IsReloading)
                    {
                        chargeAttempt = Time.realtimeSinceStartup;
                        PromoTrigger(player, true);
                    }
                }
                else
                {
                    float hold = beam ? 2.4f : 0.15f;
                    float cycle = hold + (beam ? 1.1f : Mathf.Max(0.4f, promoGun.DefaultModule.cooldownTime));
                    PromoTrigger(player, canFire && ((elapsed + index * 0.13f) % cycle) < hold);
                }
                if (Time.realtimeSinceStartup >= nextRoll && !player.IsDodgeRolling
                    && (!charged || (!promoHolding && !promoGun.IsCharging)))
                {
                    nextRoll = Time.realtimeSinceStartup + 3.2f + index * 0.2f;
                    Vector2 roll = movement.sqrMagnitude > 0.1f ? movement.normalized : Vector2.down;
                    player.ForceStartDodgeRoll(roll);
                }
                if (player.healthHaver.IsDead || Map("peers").Count != (role == "A" ? 3 : 1))
                {
                    Check(false, "promo combat retains a live local player and every connection");
                    break;
                }
                yield return null;
            }
            PromoTrigger(player, false);
            player.usingForcedInput = false;
            player.forcedInput = Vector2.zero;
            ClosePromoBeat();
            Check(promoProjectiles > 0 || Beams(promoGun) != null, "promo native weapon actually produced attacks");
        }
        finally
        {
            player.PostProcessProjectile -= observe;
            PromoTrigger(player, false);
            player.usingForcedInput = false;
            player.forcedInput = Vector2.zero;
        }
        yield return BossBarrier("promo-combat-recorded");
    }

    private IEnumerator RunPromoScenario()
    {
        StartPromoRecorder();
        try
        {
            yield return PromoMenu();
            if (failed) yield break;
            string scene = Argument(Environment.GetCommandLineArgs(), "-etgm-promo-floor") ?? "tt_cathedral";
            yield return PromoBossEntry(scene);
            if (failed) yield break;
            yield return PromoCombat();
        }
        finally
        {
            if (promoBeat != null) ClosePromoBeat();
            if (promoRecorder != null) StopCoroutine(promoRecorder);
            if (promoTexture != null) UnityEngine.Object.Destroy(promoTexture);
            foreach (StreamWriter writer in new StreamWriter[] { promoFrames, promoEntities, promoPlayers, promoWire, promoBeats })
                if (writer != null) writer.Dispose();
            if (promoIntro != null) { promoIntro.Dispose(); promoIntro = null; }
            promoFrames = promoEntities = promoPlayers = promoWire = promoBeats = null;
        }
    }
}
