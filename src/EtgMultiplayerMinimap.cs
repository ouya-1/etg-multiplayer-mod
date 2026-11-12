using System;
using System.Collections.Generic;
using UnityEngine;

namespace EtgMultiplayer
{
    // R11（用户要求：队友需要在小地图显示）。
    //
    // 原生事实（decompiled/Minimap.cs:457-514）：`Minimap.m_playerMarkers` 只在**第一次**
    // `UpdatePlayerPositionExact` 时按 `GameManager.Instance.AllPlayers` 各建一个标记，而每帧定位用的
    // 索引是 `player.IsPrimaryPlayer ? 0 : 1` —— 也就是每个进程只为自己的本地玩家画标记。
    // 四人局里每台机器的本地玩家只有一个，所以另外三个队友在自己屏幕上根本没有地图标记；
    // 去掉头顶小三角之后（2026-09-17 用户确认），屏幕外/换房间时的身份提示就只剩描边，
    // 小地图因此必须补上。
    //
    // 这个模块给每个远端队友补一个标记，用的全是原生素材与原生式子：
    //   * prefab 取**那个角色自己**的 `PlayerController.minimapIconPrefab`（远端角色 prefab 在
    //     `MakeGhost` 里已经解析过，这里直接沿用；拿不到就退回本地玩家的那一份）；
    //   * 挂在同一个 `Minimap` 变换下、`sortingLayerName = "Foreground"`（原生对本地标记就是这么做的）；
    //   * 位置 = `minimap.transform.position + 世界坐标 * 0.125`，再按 0.0625 量化（原生同一条式子）；
    //   * 颜色 = 队伍 HUD 与身体描边同一套 `SlotColor`，所以"地图上的点"和"屏幕上的身体"对得上。
    // 可见性直接取同一帧队友身体的呈现结论（`RemotePresentation.visible`），
    // 这样不会出现"地图上有标记、屏幕上没有身体"（潜行/未就绪）这种自相矛盾。
    //
    // 标记是名字固定的真实对象（`etgm-minimap-slotN`），夹具可以直接读它的位置、颜色与 enabled，
    // 而不是读一个自报的计数器。
    public partial class EtgMultiplayerPlugin
    {
        private const string MinimapMarkerPrefix = "etgm-minimap-slot";
        private const float MinimapWorldScale = 0.125f;
        private const float MinimapQuantise = 0.0625f;

        private readonly Dictionary<int, GameObject> minimapMarkers = new Dictionary<int, GameObject>();
        // 每个远端槽位那个角色自己的地图图标 prefab，在 MakeGhost 里随角色 prefab 一起解析。
        private readonly Dictionary<int, GameObject> ghostMinimapIcons = new Dictionary<int, GameObject>();
        private readonly List<int> scratchMinimapLive = new List<int>();

        private long minimapMarkersBuilt, minimapMarkersReleased, minimapMarkerFrames,
            minimapMarkerHiddenFrames, minimapMarkerNoIcon;

        private static string MinimapMarkerName(int slot)
        {
            return MinimapMarkerPrefix + slot;
        }

        // Called from the ghost drive, after the presentation tick: a marker can only be as visible
        // as the body it stands for, and the body's visibility is decided there.
        private void TickMinimapMarkers(float dt)
        {
            if (!sessionStarted || !GameManager.HasInstance || GameManager.Instance.IsLoadingLevel
                || GameManager.Instance.IsFoyer || gameOverRequested || settlementPending || settlementFinalized)
            {
                ReleaseMinimapMarkers();
                return;
            }
            Minimap minimap = null;
            try { minimap = Minimap.Instance; }
            catch (Exception) { }
            if (minimap == null)
            {
                ReleaseMinimapMarkers();
                return;
            }
            scratchMinimapLive.Clear();
            int localSlot = IsClient ? mySlot : 0;
            if (localDowned && (!IsClient || mySlot > 0))
            {
                PlayerController local = GameManager.Instance.PrimaryPlayer;
                if (local != null)
                {
                    GameObject localMarker = EnsureMinimapMarker(localSlot, minimap);
                    if (localMarker != null)
                    {
                        bool localVisible = local.sprite != null && local.sprite.renderer != null
                            && local.sprite.renderer.enabled && local.CurrentRoom != null
                            && !local.CurrentRoom.PreventMinimapUpdates;
                        ApplyMinimapMarker(localMarker, minimap, local.transform.position,
                            DimMinimapSlotColor(localSlot), localVisible);
                        scratchMinimapLive.Add(localSlot);
                    }
                }
            }
            int floor = IsClient ? myFloor : hostFloorCounter;
            foreach (KeyValuePair<int, Peer> kv in remotePlayers)
            {
                Peer peer = kv.Value;
                GameObject ghost;
                if (!ghosts.TryGetValue(kv.Key, out ghost) || ghost == null) continue;
                if (peer.floor != floor) continue;
                RemotePresentation presentation = PresentationFor(peer.assignedSlot);
                bool visible = presentation != null && presentation.visible;
                CoopLife life;
                bool downed = coopLives.TryGetValue(peer.assignedSlot, out life) && LifeIsDown(life.phase);
                GameObject marker = EnsureMinimapMarker(peer.assignedSlot, minimap);
                if (marker == null) continue;
                ApplyMinimapMarker(marker, minimap, ghost.transform.position,
                    downed ? DimMinimapSlotColor(peer.assignedSlot) : SlotColor(peer.assignedSlot), visible);
                if (visible) minimapMarkerFrames++;
                else minimapMarkerHiddenFrames++;
                scratchMinimapLive.Add(peer.assignedSlot);
            }
            // A slot with no live ghost (a disconnect, a floor change, a body that went away) must not
            // leave a marker behind: only this module's own objects are destroyed, and only the ones
            // this frame did not drive.
            if (minimapMarkers.Count != scratchMinimapLive.Count) ReleaseMinimapMarkersExceptLive();
        }

        private static Vector3 QuantiseMinimapOffset(Vector3 offset)
        {
            return new Vector3(Mathf.Round(offset.x / MinimapQuantise) * MinimapQuantise,
                Mathf.Round(offset.y / MinimapQuantise) * MinimapQuantise, offset.z);
        }

        private static tk2dBaseSprite MarkerSprite(GameObject marker)
        {
            if (marker == null) return null;
            return marker.GetComponent<tk2dBaseSprite>();
        }

        private static void ApplyMinimapMarker(GameObject marker, Minimap minimap, Vector2 world,
            Color color, bool visible)
        {
            if (marker.transform.parent != minimap.transform) marker.transform.parent = minimap.transform;
            marker.transform.position = minimap.transform.position
                + QuantiseMinimapOffset(new Vector3(world.x * MinimapWorldScale,
                    world.y * MinimapWorldScale, -1f));
            tk2dBaseSprite sprite = MarkerSprite(marker);
            if (sprite == null) return;
            if (sprite.renderer != null && sprite.renderer.enabled != visible)
                sprite.renderer.enabled = visible;
            if (sprite.color != color) sprite.color = color;
        }

        private static Color DimMinimapSlotColor(int slot)
        {
            Color color = SlotColor(slot);
            return new Color(color.r * 0.55f, color.g * 0.55f, color.b * 0.55f, color.a);
        }

        private GameObject MinimapIconPrefabFor(int slot)
        {
            GameObject prefab;
            if (ghostMinimapIcons.TryGetValue(slot, out prefab) && prefab != null) return prefab;
            try
            {
                PlayerController local = GameManager.Instance != null ? GameManager.Instance.PrimaryPlayer : null;
                if (local != null && local.minimapIconPrefab != null) return local.minimapIconPrefab;
            }
            catch (Exception) { }
            return null;
        }

        private GameObject EnsureMinimapMarker(int slot, Minimap minimap)
        {
            GameObject marker;
            if (minimapMarkers.TryGetValue(slot, out marker))
            {
                if (marker != null) return marker;
                // The old marker went away with its Minimap (a new floor, a new run): rebuild.
                minimapMarkers.Remove(slot);
            }
            GameObject prefab = MinimapIconPrefabFor(slot);
            if (prefab == null)
            {
                minimapMarkerNoIcon++;
                return null;
            }
            try
            {
                marker = UnityEngine.Object.Instantiate(prefab, minimap.transform.position, Quaternion.identity);
            }
            catch (Exception e)
            {
                minimapMarkerNoIcon++;
                LogBoth("minimap marker for slot " + slot + " could not be created: " + e.Message);
                return null;
            }
            marker.name = MinimapMarkerName(slot);
            marker.transform.parent = minimap.transform;
            tk2dBaseSprite sprite = MarkerSprite(marker);
            if (sprite != null)
            {
                // The native local marker is put on the "Foreground" sorting layer (Minimap.cs:478).
                if (sprite.renderer != null) sprite.renderer.sortingLayerName = "Foreground";
                sprite.color = SlotColor(slot);
            }
            minimapMarkers[slot] = marker;
            minimapMarkersBuilt++;
            GameObject own;
            bool characterIcon = ghostMinimapIcons.TryGetValue(slot, out own) && own != null;
            LogBoth("Minimap marker for slot " + slot + " built from "
                + (characterIcon ? "that character's own icon prefab" : "the local player's icon prefab"));
            return marker;
        }

        private void ReleaseMinimapMarker(int slot)
        {
            GameObject marker;
            if (!minimapMarkers.TryGetValue(slot, out marker)) return;
            minimapMarkers.Remove(slot);
            if (marker != null) UnityEngine.Object.Destroy(marker);
            minimapMarkersReleased++;
        }

        private void ReleaseMinimapMarkersExceptLive()
        {
            scratchMinimapStale.Clear();
            foreach (KeyValuePair<int, GameObject> kv in minimapMarkers)
                if (!scratchMinimapLive.Contains(kv.Key)) scratchMinimapStale.Add(kv.Key);
            for (int i = 0; i < scratchMinimapStale.Count; i++) ReleaseMinimapMarker(scratchMinimapStale[i]);
        }

        private readonly List<int> scratchMinimapStale = new List<int>();

        private void ReleaseMinimapMarkers()
        {
            if (minimapMarkers.Count == 0) return;
            scratchMinimapStale.Clear();
            foreach (KeyValuePair<int, GameObject> kv in minimapMarkers) scratchMinimapStale.Add(kv.Key);
            for (int i = 0; i < scratchMinimapStale.Count; i++) ReleaseMinimapMarker(scratchMinimapStale[i]);
        }
    }
}
