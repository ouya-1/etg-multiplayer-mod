using UnityEngine;

namespace EtgMultiplayer
{
    // Local input and IMGUI only. Pings and speech belong to the session, not to the HUD.
    internal sealed class CoopCommsHud
    {
        internal interface IContext
        {
            bool TryGetView(out Camera camera, out Minimap map);
            float HudScale();
            int LocalSlot { get; }
            KeyCode WheelKey { get; }
            KeyCode PingKey { get; }
            KeyCode ChatKey { get; }
            Vector2 AimStick { get; }
            Vector2 ControllerAimPoint { get; }
            Vector3 AimPlanePoint { get; }
            bool MapPointVisible(Vector2 world);
            bool TryGetBearingCenter(int slot, Plane[] frustum, out Vector3 center);
            Color SlotColor(int slot);
            string SlotLabel(int slot);
            bool TryGetPing(int slot, out float x, out float y);
            bool TryGetPhrase(int slot, out byte phrase);
            void SendPing(float x, float y);
            void SendPhrase(byte phrase);
        }

        private static readonly string[] English = { "Group up", "Open this chest", "Need a key", "Enter boss room", "Help me", "Gear for you" };
        private static readonly string[] Chinese = { "集合", "来开箱", "缺钥匙", "进Boss", "救我", "给你装备" };
        private static readonly string[] Arrows = { "↑", "↗", "→", "↘", "↓", "↙", "←", "↖" };
        // MinimapUIController.Update: the map surface excludes its inventory dock / side panels.
        private static readonly Rect MapSurface = Rect.MinMaxRect(.17f, .12f, .825f, .88f);
        private const float MapTextureAspect = 16f / 9f;
        private readonly Rect[] edgeBadges;
        private readonly float mapWorldScale;
        private readonly Plane[] worldFrustum = new Plane[6];
        private bool wheelOpen, moved;
        private Vector2 openingMouse;
        private int selected;
        private KeyCode hintWheel, hintPing, hintChat;
        private bool hintChinese;
        private string mapHint, wheelHint, playHint;

        private static bool ControllerKey(KeyCode key)
        {
            return key >= KeyCode.JoystickButton0 && key <= KeyCode.Joystick8Button19;
        }

        internal CoopCommsHud(int maxPeers, float mapWorldScale)
        {
            edgeBadges = new Rect[maxPeers];
            this.mapWorldScale = mapWorldScale;
        }

        internal void Tick(IContext context)
        {
            Camera camera;
            Minimap map;
            if (!Application.isFocused || !context.TryGetView(out camera, out map)) { wheelOpen = false; return; }
            KeyCode wheel = context.WheelKey, ping = context.PingKey;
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
                selected = -1;
                if (ControllerKey(wheel))
                {
                    Vector2 aim = context.AimStick;
                    if (aim.sqrMagnitude >= .16f) selected = Sector(aim, English.Length);
                }
                else
                {
                    float scale = context.HudScale();
                    if ((mouse - openingMouse).sqrMagnitude >= 16f * scale * scale) moved = true;
                    if (moved)
                    {
                        Vector2 direction = mouse - camera.pixelRect.center;
                        Vector2 pointer = new Vector2(direction.x, -direction.y);
                        if (direction.sqrMagnitude > 24f * 24f * scale * scale) selected = Sector(direction, English.Length);
                        for (int index = -1; index < English.Length; index++)
                            if (WheelCard(index, Vector2.zero, scale).Contains(pointer)) { selected = index; break; }
                    }
                }
                if (Input.GetKeyUp(wheel))
                {
                    wheelOpen = false;
                    if (selected >= 0) context.SendPhrase((byte)selected);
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
                Vector2 uv = ControllerKey(ping) ? new Vector2(.5f, .5f) : (Vector2)BraveUtility.GetMinimapViewportPosition(mouse);
                if (!MapSurface.Contains(uv)) return;
                uv.x = .5f + (uv.x - .5f) * (BraveCameraUtility.ASPECT / MapTextureAspect);
                world = ((Vector2)camera.ViewportPointToRay(uv).origin - (Vector2)map.transform.position) / mapWorldScale;
                if (!context.MapPointVisible(world)) return;
            }
            else if (ControllerKey(ping)) world = context.ControllerAimPoint;
            else
            {
                if (!camera.pixelRect.Contains(mouse)) return;
                // PlayerController.DetermineAimPointInWorld intersects the aim plane, not a UI camera.
                Ray ray = camera.ScreenPointToRay(mouse);
                float distance;
                if (!new Plane(Vector3.forward, context.AimPlanePoint).Raycast(ray, out distance)) return;
                world = ray.GetPoint(distance);
            }
            context.SendPing(world.x, world.y);
        }

        // Clockwise from screen-up. Both arrow bearings and phrase sectors are in physical
        // pixels, so a widescreen viewport does not turn a shallow bearing into a diagonal.
        private static int Sector(Vector2 direction, int count)
        {
            float turns = Mathf.Atan2(direction.x, direction.y) / (2f * Mathf.PI);
            return (Mathf.FloorToInt(turns * count + .5f) + count) % count;
        }

        internal void Draw(IContext context)
        {
            Camera camera;
            Minimap map;
            if (Event.current.type != EventType.Repaint || !context.TryGetView(out camera, out map)) return;
            float scale = context.HudScale();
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
            int font = Mathf.RoundToInt(14f * scale), local = context.LocalSlot;
            int edgeCount = 0, speechCount = 0;
            if (map == null) GeometryUtility.CalculateFrustumPlanes(camera, worldFrustum);
            for (int slot = 0; slot <= edgeBadges.Length; slot++)
            {
                if (map == null && slot != local) DrawBearing(context, camera, hud, scale, slot, ref edgeCount);
                Color ink = context.SlotColor(slot);
                float x, y;
                if (context.TryGetPing(slot, out x, out y))
                {
                    Vector2 point = new Vector2(x, y);
                    Vector2 screen;
                    if (ProjectPing(context, camera, map, pixels, point, out screen))
                    {
                        Vector2 at = new Vector2(screen.x, Screen.height - screen.y);
                        UiTheme.Frame(new Rect(at.x - 5f * scale, at.y - 5f * scale, 10f * scale, 10f * scale), ink, 2f * scale);
                        // Each seat labels a different quadrant if multiple pings land on the same point.
                        float left = (slot & 1) == 0 ? at.x + 6f * scale : at.x - 33f * scale;
                        float top = slot < 2 ? at.y - 20f * scale : at.y + 2f * scale;
                        UiTheme.Chip(new Rect(Mathf.Clamp(left, hud.xMin, hud.xMax - 27f * scale),
                            Mathf.Clamp(top, hud.yMin, hud.yMax - 18f * scale), 27f * scale, 18f * scale),
                            context.SlotLabel(slot), font, UiTheme.Band, ink);
                    }
                }
                byte phrase;
                if (!context.TryGetPhrase(slot, out phrase)) continue;
                Rect row = new Rect(hud.xMax - 217f * scale, hud.center.y + speechCount++ * 23f * scale, 153f * scale, 21f * scale);
                UiTheme.Chip(new Rect(row.x, row.y, 29f * scale, row.height), context.SlotLabel(slot), font, ink, UiTheme.Band);
                UiTheme.Chip(new Rect(row.x + 29f * scale, row.y, row.width - 29f * scale, row.height), phrases[phrase], font, UiTheme.Band, UiTheme.Ink);
            }
            if (wheelOpen && map == null) DrawWheel(hud.center, scale, phrases, zh);
            if (playHint == null || hintWheel != context.WheelKey || hintPing != context.PingKey || hintChat != context.ChatKey || hintChinese != zh)
            {
                hintWheel = context.WheelKey;
                hintPing = context.PingKey;
                hintChat = context.ChatKey;
                hintChinese = zh;
                mapHint = ControllerKey(hintPing)
                    ? (zh ? hintPing + " 标记地图中心 · 选中队友头像传送" : hintPing + " to ping map center · Select teammate icon to teleport")
                    : (zh ? "鼠标指向地图 · " + hintPing + " 标点 · 点击队友头像传送" : "Point at the map · " + hintPing + " to ping · Click teammate icon to teleport");
                wheelHint = ControllerKey(hintWheel)
                    ? (zh ? "右摇杆选择，松键发送，回中取消" : "Aim stick to select · Release to send · Center to cancel")
                    : (zh ? "移向短语，松 " + hintWheel + " 发送；移回中心松开取消" : "Point to a phrase and release " + hintWheel + " · Center to cancel");
                playHint = zh
                    ? hintPing + " 标点 · 按住 " + hintWheel + " 短语轮盘 · " + hintChat + " 发消息 · 小地图点队友头像传送"
                    : hintPing + " to ping · Hold " + hintWheel + " for phrases · " + hintChat + " to chat · Map: click teammate to teleport";
            }
            string hint = map != null ? mapHint : wheelOpen ? wheelHint : playHint;
            float width = Mathf.Min(680f * scale, hud.width);
            UiTheme.ShadowedLabel(new Rect(hud.center.x - width / 2f, hud.yMax - (map == null ? 30f * scale : hud.height * .16f),
                width, 21f * scale), hint, font, UiTheme.Ink, TextAnchor.MiddleCenter, false, scale);
        }

        private bool ProjectPing(IContext context, Camera camera, Minimap map, Rect pixels, Vector2 world, out Vector2 screen)
        {
            screen = Vector2.zero;
            if (map == null)
            {
                Vector3 pos = camera.WorldToScreenPoint(world);
                screen = pos;
                return pos.z > 0f && pixels.Contains(screen);
            }
            if (!context.MapPointVisible(world)) return false;
            Vector3 uv = camera.WorldToViewportPoint(map.transform.position + (Vector3)(world * mapWorldScale));
            uv.x = .5f + (uv.x - .5f) / (BraveCameraUtility.ASPECT / MapTextureAspect);
            if (uv.z <= 0f || !MapSurface.Contains(uv)) return false;
            screen = new Vector2(pixels.x + uv.x * pixels.width, pixels.y + uv.y * pixels.height);
            return true;
        }

        private void DrawBearing(IContext context, Camera camera, Rect hud, float scale, int slot, ref int count)
        {
            Vector3 center;
            if (!context.TryGetBearingCenter(slot, worldFrustum, out center)) return;
            Vector3 pos = camera.WorldToScreenPoint(center);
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
            Color ink = context.SlotColor(slot);
            UiTheme.Fill(badge, UiTheme.Band);
            UiTheme.Label(new Rect(badge.x, badge.y, 23f * scale, h), Arrows[Sector(direction, 8)], Mathf.RoundToInt(17f * scale), ink, TextAnchor.MiddleCenter, true);
            UiTheme.Label(new Rect(badge.x + 23f * scale, badge.y, w - 23f * scale, h), context.SlotLabel(slot), Mathf.RoundToInt(14f * scale), ink, TextAnchor.MiddleCenter, true);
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
