using Dungeonator;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private readonly CoopCommsHud coopCommsHud = new CoopCommsHud();

        // Local input and IMGUI only. Pings and speech belong to the session, not to the HUD.
        private sealed class CoopCommsHud
        {
            private static readonly string[] English = { "Group up", "Open this chest", "Need a key", "Enter boss room", "Help me", "Gear for you" };
            private static readonly string[] Chinese = { "集合", "来开箱", "缺钥匙", "进Boss", "救我", "给你装备" };
            private static readonly string[] Arrows = { "↑", "↗", "→", "↘", "↓", "↙", "←", "↖" };
            // MinimapUIController.Update: the map surface excludes its inventory dock / side panels.
            private static readonly Rect MapSurface = Rect.MinMaxRect(.17f, .12f, .825f, .88f);
            private const float MapTextureAspect = 16f / 9f;
            private readonly Rect[] edgeBadges = new Rect[MaxPeers];
            private readonly Plane[] worldFrustum = new Plane[6];
            private bool wheelOpen, moved;
            private Vector2 openingMouse;
            private int selected;
            private KeyCode hintWheel, hintPing;
            private bool hintChinese;
            private string mapHint, wheelHint, playHint;

            private static bool ControllerKey(KeyCode key)
            {
                return key >= KeyCode.JoystickButton0 && key <= KeyCode.Joystick8Button19;
            }

            private static int StickSelection(PlayerController player)
            {
                BraveInput input;
                if (!TryGetBraveInput(player, out input) || input.ActiveActions == null || input.ActiveActions.Aim == null) return -1;
                Vector2 aim = input.ActiveActions.Aim.Vector;
                return aim.sqrMagnitude >= .16f ? Sector(aim, English.Length) : -1;
            }

            private void RefreshHints(KeyCode wheel, KeyCode ping, bool zh)
            {
                if (playHint != null && wheel == hintWheel && ping == hintPing && zh == hintChinese) return;
                hintWheel = wheel;
                hintPing = ping;
                hintChinese = zh;
                mapHint = ControllerKey(ping)
                    ? (zh ? ping + " 标记地图中心" : ping + " to ping map center")
                    : (zh ? "鼠标指向地图 · " + ping + " 标点" : "Point at the map · " + ping + " to ping");
                wheelHint = ControllerKey(wheel)
                    ? (zh ? "右摇杆选择，松键发送，回中取消" : "Aim stick to select · Release to send · Center to cancel")
                    : (zh ? "移向短语，松 " + wheel + " 发送，回中取消" : "Release " + wheel + " to send · Center to cancel");
                playHint = zh ? ping + " 标点 · 按住 " + wheel + " 打开轮盘" : ping + " to ping · Hold " + wheel + " for phrases";
            }

            private static bool View(EtgMultiplayerPlugin p, out Camera camera, out Minimap map)
            {
                camera = null;
                map = null;
                if (!p.sessionStarted || !GameManager.HasInstance || p.IsHostOrClientLoading()
                    || p.gameOverRequested || p.settlementPending || p.settlementVisible || p.settlementFinalized
                    || p.ClientRecoveryBlocked || (p.IsClient && p.mySlot == 0)) return false;
                GameManager gm = GameManager.Instance;
                if (gm.IsFoyer || gm.IsPaused || p.personalPauseActive || GameManager.IsBossIntro || p.clientBossIntro
                    || gm.PrimaryPlayer == null || gm.Dungeon == null || gm.Dungeon.data == null
                    || p.panelOpen || p.nativeRebindTarget >= 0 || dfGUIManager.ActiveControl is dfTextbox
                    || (p.multiplayerOptionsMenu != null && p.multiplayerOptionsMenu.IsVisible)
                    || (AmmonomiconController.HasInstance && (AmmonomiconController.Instance.IsOpen || AmmonomiconController.Instance.IsOpening))
                    || (GameUIRoot.HasInstance && GameUIRoot.Instance != null && (GameUIRoot.Instance.MetalGearActive || GameUIRoot.Instance.DisplayingConversationBar))) return false;
                Minimap minimap = Minimap.HasInstance ? Minimap.Instance : null;
                if (minimap != null && minimap.IsFullscreen)
                {
                    // The expanded map sets OnlyMovement; it is not the pause menu. Use its map
                    // content camera, not MinimapUIController.minimapCamera (the inventory UI).
                    // The corner-map preference is not an expanded-map restriction. The Rat
                    // floor can open the inventory here with its map camera deliberately blank.
                    RoomHandler localRoom = gm.PrimaryPlayer.CurrentRoom;
                    if (!Minimap.DoMinimap || minimap.TemporarilyPreventMinimap
                        || gm.CurrentLevelOverrideState == GameManager.LevelOverrideState.RESOURCEFUL_RAT
                        || (localRoom != null && localRoom.PreventMinimapUpdates)) return false;
                    map = minimap;
                    camera = map.cameraRef;
                }
                else
                {
                    if (gm.PrimaryPlayer.CurrentInputState != PlayerInputState.AllInput) return false;
                    if (gm.MainCameraController != null) camera = gm.MainCameraController.Camera;
                }
                return camera != null;
            }

            internal void Tick(EtgMultiplayerPlugin p)
            {
                Camera camera;
                Minimap map;
                if (!Application.isFocused || !View(p, out camera, out map)) { wheelOpen = false; return; }
                KeyCode wheel = p.cfgSignalWheelKey.Value, ping = p.cfgPingKey.Value;
                Vector2 mouse = Input.mousePosition;
                if (map != null) wheelOpen = false;
                else if (Input.GetKeyDown(wheel))
                {
                    wheelOpen = true;
                    selected = -1;
                    moved = false;
                    openingMouse = mouse;
                }
                if (wheelOpen)
                {
                    if (ControllerKey(wheel)) selected = StickSelection(GameManager.Instance.PrimaryPlayer);
                    else
                    {
                        float scale = p.HudScale();
                        if ((mouse - openingMouse).sqrMagnitude >= 16f * scale * scale) moved = true;
                        Vector2 direction = mouse - camera.pixelRect.center;
                        selected = -1;
                        if (moved)
                        {
                            Vector2 pointer = new Vector2(direction.x, -direction.y);
                            selected = direction.sqrMagnitude > 24f * 24f * scale * scale ? Sector(direction, English.Length) : -1;
                            for (int i = -1; i < English.Length; i++)
                                if (WheelCard(i, Vector2.zero, scale).Contains(pointer)) { selected = i; break; }
                        }
                    }
                    if (Input.GetKeyUp(wheel))
                    {
                        wheelOpen = false;
                        if (selected >= 0) p.SendCoopPhrase((byte)selected);
                    }
                    else if (!Input.GetKey(wheel)) wheelOpen = false;
                    return;
                }
                if (!Input.GetKeyDown(ping)) return;
                Vector2 world;
                if (map != null)
                {
                    // Minimap.CheckIconsNearCursor: remove the letterbox, then correct the fixed
                    // 16:9 map texture for the game aspect, before casting through pan/zoom.
                    // 手柄下原版地图移动的是地图本身，准星固定在屏幕中心。
                    Vector2 uv = ControllerKey(ping) ? new Vector2(.5f, .5f) : (Vector2)BraveUtility.GetMinimapViewportPosition(mouse);
                    if (!MapSurface.Contains(uv)) return;
                    uv.x = .5f + (uv.x - .5f) * (BraveCameraUtility.ASPECT / MapTextureAspect);
                    world = ((Vector2)camera.ViewportPointToRay(uv).origin - (Vector2)map.transform.position) / MinimapWorldScale;
                    if (!MapPointVisible(p, world)) return;
                }
                else if (ControllerKey(ping))
                {
                    world = GameManager.Instance.PrimaryPlayer.unadjustedAimPoint;
                }
                else
                {
                    if (!camera.pixelRect.Contains(mouse)) return;
                    // PlayerController.DetermineAimPointInWorld intersects the aim plane, not a UI camera.
                    Ray ray = camera.ScreenPointToRay(mouse);
                    float distance;
                    if (!new Plane(Vector3.forward, GameManager.Instance.PrimaryPlayer.gunAttachPoint.position).Raycast(ray, out distance)) return;
                    world = ray.GetPoint(distance);
                }
                p.SendCoopPing(world.x, world.y);
            }

            private static bool MapPointVisible(EtgMultiplayerPlugin p, Vector2 world)
            {
                DungeonData data = GameManager.Instance.Dungeon.data;
                IntVector2 cell = world.ToIntVector2(VectorConversions.Floor);
                if (!data.CheckInBoundsAndValid(cell)) return false;
                RoomHandler room = data[cell].parentRoom;
                return room != null && !room.PreventMinimapUpdates && (room.RevealedOnMap || p.IsRoomExploredByParty(room));
            }

            // Clockwise from screen-up. Use pixel deltas or the raw aim vector to avoid aspect distortion.
            private static int Sector(Vector2 direction, int count)
            {
                float turns = Mathf.Atan2(direction.x, direction.y) / (2f * Mathf.PI);
                return (Mathf.FloorToInt(turns * count + .5f) + count) % count;
            }

            internal void Draw(EtgMultiplayerPlugin p)
            {
                Camera camera;
                Minimap map;
                if (Event.current.type != EventType.Repaint || !View(p, out camera, out map)) return;
                float scale = p.HudScale();
                Rect pixels = camera.pixelRect;
                if (map != null)
                {
                    // cameraRef renders into a texture: its pixelRect is *not* the window.
                    Rect r = BraveCameraUtility.GetRect();
                    pixels = new Rect(r.x * Screen.width, r.y * Screen.height, r.width * Screen.width, r.height * Screen.height);
                }
                Rect hud = new Rect(pixels.x, Screen.height - pixels.yMax, pixels.width, pixels.height);
                bool zh = GameManager.Options.CurrentLanguage == StringTableManager.GungeonSupportedLanguages.CHINESE;
                string[] phrases = zh ? Chinese : English;
                int font = Mathf.RoundToInt(14f * scale), local = p.IsClient ? p.mySlot : 0;
                int edgeCount = 0, speechCount = 0;
                if (map == null) GeometryUtility.CalculateFrustumPlanes(camera, worldFrustum);
                for (int slot = 0; slot <= MaxPeers; slot++)
                {
                    if (map == null && slot != local) DrawBearing(p, camera, hud, scale, slot, ref edgeCount);
                    Color ink = SlotColor(slot);
                    float x, y;
                    if (p.TryGetCoopPing(slot, out x, out y))
                    {
                        Vector2 point = new Vector2(x, y);
                        Vector2 screen;
                        if (ProjectPing(p, camera, map, pixels, point, out screen))
                        {
                            Vector2 at = new Vector2(screen.x, Screen.height - screen.y);
                            UiTheme.Frame(new Rect(at.x - 5f * scale, at.y - 5f * scale, 10f * scale, 10f * scale), ink, 2f * scale);
                            // Each seat labels a different quadrant if multiple pings land on the same point.
                            float left = (slot & 1) == 0 ? at.x + 6f * scale : at.x - 33f * scale;
                            float top = slot < 2 ? at.y - 20f * scale : at.y + 2f * scale;
                            UiTheme.Chip(new Rect(Mathf.Clamp(left, hud.xMin, hud.xMax - 27f * scale),
                                Mathf.Clamp(top, hud.yMin, hud.yMax - 18f * scale), 27f * scale, 18f * scale),
                                slotLabels[slot], font, UiTheme.Band, ink);
                        }
                    }
                    byte phrase;
                    if (!p.TryGetCoopPhrase(slot, out phrase)) continue;
                    Rect row = new Rect(hud.xMax - 217f * scale, hud.center.y + speechCount++ * 23f * scale, 153f * scale, 21f * scale);
                    UiTheme.Chip(new Rect(row.x, row.y, 29f * scale, row.height), slotLabels[slot], font, ink, UiTheme.Band);
                    UiTheme.Chip(new Rect(row.x + 29f * scale, row.y, row.width - 29f * scale, row.height), phrases[phrase], font, UiTheme.Band, UiTheme.Ink);
                }
                if (wheelOpen && map == null) DrawWheel(hud.center, scale, phrases, zh);
                RefreshHints(p.cfgSignalWheelKey.Value, p.cfgPingKey.Value, zh);
                string hint = map != null ? mapHint : wheelOpen ? wheelHint : playHint;
                float width = Mathf.Min(605f * scale, hud.width);
                UiTheme.ShadowedLabel(new Rect(hud.center.x - width / 2f, hud.yMax - (map == null ? 30f * scale : hud.height * .16f),
                    width, 21f * scale), hint, font, UiTheme.Ink, TextAnchor.MiddleCenter, false, scale);
            }

            private static bool ProjectPing(EtgMultiplayerPlugin p, Camera camera, Minimap map, Rect pixels, Vector2 world, out Vector2 screen)
            {
                screen = Vector2.zero;
                if (map == null)
                {
                    Vector3 pos = camera.WorldToScreenPoint(world);
                    screen = pos;
                    return pos.z > 0f && pixels.Contains(screen);
                }
                if (!MapPointVisible(p, world)) return false;
                Vector3 uv = camera.WorldToViewportPoint(map.transform.position + (Vector3)(world * MinimapWorldScale));
                uv.x = .5f + (uv.x - .5f) / (BraveCameraUtility.ASPECT / MapTextureAspect);
                if (uv.z <= 0f || !MapSurface.Contains(uv)) return false;
                screen = new Vector2(pixels.x + uv.x * pixels.width, pixels.y + uv.y * pixels.height);
                return true;
            }

            private void DrawBearing(EtgMultiplayerPlugin p, Camera camera, Rect hud, float scale, int slot, ref int count)
            {
                Peer peer;
                RemotePresentation presentation;
                GameObject ghost;
                if (!p.remotePlayers.TryGetValue(slot, out peer) || !peer.hasPos || peer.floor != (p.IsClient ? p.myFloor : p.hostFloorCounter)
                    || !p.CoopSlotConnected(slot) || !p.remotePresentations.TryGetValue(slot, out presentation) || !presentation.visible
                    || !p.ghosts.TryGetValue(slot, out ghost)) return;
                // The rendered body follows delayed/interpolated pose samples. The newest packet
                // can already be offscreen while the sprite is still fully or partly in view.
                tk2dBaseSprite body = p.BodySpriteFor(slot, ghost);
                if (body == null || body.renderer == null || !body.renderer.enabled) return;
                Bounds bounds = body.renderer.bounds;
                if (GeometryUtility.TestPlanesAABB(worldFrustum, bounds)) return;
                RoomHandler localRoom = GameManager.Instance.PrimaryPlayer.CurrentRoom;
                RoomHandler remoteRoom = peer.remoteOccupiedRoom ?? bounds.center.GetAbsoluteRoom();
                if ((localRoom != null && localRoom.PreventMinimapUpdates) || (remoteRoom != null && remoteRoom.PreventMinimapUpdates)
                    || (Minimap.HasInstance && Minimap.Instance.TemporarilyPreventMinimap)) return;
                Vector3 pos = camera.WorldToScreenPoint(bounds.center);
                if (pos.z <= 0f) return;
                Vector2 direction = (Vector2)pos - camera.pixelRect.center;
                float w = 50f * scale, h = 21f * scale;
                Vector2 half = new Vector2((hud.width - w) / 2f - 4f * scale, (hud.height - h) / 2f - 4f * scale);
                Vector2 toward = new Vector2(direction.x, -direction.y);
                Vector2 offset = toward / Mathf.Max(Mathf.Abs(toward.x) / half.x, Mathf.Abs(toward.y) / half.y);
                Rect badge = new Rect(hud.center.x + offset.x - w / 2f, hud.center.y + offset.y - h / 2f, w, h);
                // Three teammates can share a bearing. Stack only the badges that would cover an earlier one.
                for (int i = 0; i < count; i++)
                    if (edgeBadges[i].Overlaps(badge)) { badge.center -= toward.normalized * (w + 6f * scale); i = -1; }
                edgeBadges[count++] = badge;
                Color ink = SlotColor(slot);
                UiTheme.Fill(badge, UiTheme.Band);
                UiTheme.Label(new Rect(badge.x, badge.y, 23f * scale, h), Arrows[Sector(direction, 8)], Mathf.RoundToInt(17f * scale), ink, TextAnchor.MiddleCenter, true);
                UiTheme.Label(new Rect(badge.x + 23f * scale, badge.y, w - 23f * scale, h), slotLabels[slot], Mathf.RoundToInt(14f * scale), ink, TextAnchor.MiddleCenter, true);
            }

            private static Rect WheelCard(int index, Vector2 center, float scale)
            {
                if (index < 0) return new Rect(center.x - 29f * scale, center.y - 12f * scale, 58f * scale, 24f * scale);
                float angle = index * (2f * Mathf.PI / English.Length);
                Vector2 at = center + new Vector2(Mathf.Sin(angle), -Mathf.Cos(angle)) * (96f * scale);
                return new Rect(at.x - 62f * scale, at.y - 14f * scale, 124f * scale, 28f * scale);
            }

            private void DrawWheel(Vector2 center, float scale, string[] phrases, bool zh)
            {
                int font = Mathf.RoundToInt(14f * scale);
                UiTheme.Chip(WheelCard(-1, center, scale), zh ? "取消" : "Cancel", font,
                    selected < 0 ? UiTheme.BrassDeep : UiTheme.Band, UiTheme.Ink);
                for (int i = 0; i < phrases.Length; i++)
                {
                    Rect choice = WheelCard(i, center, scale);
                    UiTheme.Panel(choice, selected == i ? UiTheme.BrassDeep : UiTheme.Surface,
                        selected == i ? UiTheme.BrassBright : UiTheme.Border, scale);
                    UiTheme.Label(choice, phrases[i], font, UiTheme.Ink, TextAnchor.MiddleCenter, true);
                }
            }
        }
    }
}
