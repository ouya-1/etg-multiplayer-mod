#if !ETGM_DIFFICULTY_OFFLINE_TEST
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Net;
using System.Runtime.InteropServices;
using System.Text;
using UnityEngine;

namespace EtgMultiplayer
{

    internal sealed class NetworkPresentationUi
    {
        // The probe supplies its own frame-log-aligned clock in isolated runs.
        internal readonly HudClock hudClock = new HudClock();

        internal void DrawSystemClock(EtgMultiplayerPlugin.NetworkUiHost host)
        {
            hudClock.Draw(host.OverlayVisible, host.suppressSystemClock,
                host.sessionStarted, host.hosting, host.versionBadgeTailState);
        }

        internal void DrawSystemClockAboveSeqPast(EtgMultiplayerPlugin.NetworkUiHost host)
        {
            hudClock.DrawAboveSeqPast(host.OverlayVisible, host.suppressSystemClock,
                host.sessionStarted, host.hosting, host.versionBadgeTailState);
        }

        internal bool loggedPlayerStructure;
        internal bool? lastLocalFlip;

        internal void TickFlipMonitor(EtgMultiplayerPlugin.NetworkUiHost host)
        {
            try
            {
                GameManager gm = GameManager.Instance;
                if (gm == null || gm.PrimaryPlayer == null) { lastLocalFlip = null; return; }
                tk2dBaseSprite ps = gm.PrimaryPlayer.sprite;
                if (ps == null) return;
                if (lastLocalFlip == null || lastLocalFlip.Value != ps.FlipX)
                {
                    lastLocalFlip = ps.FlipX;
                    if (host.verboseLogs) host.LogBoth("LOCAL flip-> " + ps.FlipX +
                            " sprLocalPos=" + ps.transform.localPosition.ToString("F3") +
                            " rootPos=" + gm.PrimaryPlayer.transform.position.ToString("F3"));
                }
            }
            catch (Exception) { }
        }

        internal const float GhostFloorMismatchGraceSeconds = 0.4f;   // 呈现层"先藏"的宽限
        internal const float GhostDestroyGraceSeconds = 2.5f;         // 真正回收身体的宽限

        internal float PeerFloorMismatchSeconds(EtgMultiplayerPlugin.NetworkUiHost host, global::EtgMultiplayer.EtgMultiplayerPlugin.Peer peer, bool sameFloor)
        {
            int slot = peer.assignedSlot;
            if (sameFloor)
            {
                host.peerFloorMismatchSince.Remove(slot);
                return 0f;
            }
            float since;
            if (!host.peerFloorMismatchSince.TryGetValue(slot, out since))
            {
                host.peerFloorMismatchSince[slot] = Time.unscaledTime;
                return 0f;
            }
            return Time.unscaledTime - since;
        }

        internal void TickGhosts(EtgMultiplayerPlugin.NetworkUiHost host, float dt)
        {
            bool localInGame = host.lastLocalValid;
            if (!localInGame || host.gameOverRequested || host.settlementPending || host.settlementFinalized)
            {
                ClearGhosts(host);
                return;
            }

            host.scratchDeadIds.Clear();
            List<int> dead = host.scratchDeadIds;
            foreach (KeyValuePair<int, global::EtgMultiplayer.EtgMultiplayerPlugin.Peer> kv in host.remotePlayers)
            {
                global::EtgMultiplayer.EtgMultiplayerPlugin.Peer p = kv.Value;
                // 迟滞（用户 2026-09-23 现场报"队友一直闪烁"，读数 `ghosts=0→3→0→41→0→471→0`）：
                // 身体"在不在"**不能逐帧硬判** —— 换层时两端层号本来就有一小段不同步（带延迟时更长），
                // 原来 `alive` 里直接带 `floor ==` 会让身体**反复销毁重建**。现在：层号不一致在
                // `GhostFloorMismatchGraceSeconds` 内仍按"在"处理（要不要藏交给呈现层），
                // 连续不一致到 `GhostDestroyGraceSeconds` 才真的回收。
                bool fresh = p.hasPos && p.hasIdentity && host.RemotePoseFresh(p);
                bool sameFloor = p.floor == (host.IsClient ? host.myFloor : host.hostFloorCounter);
                float mismatch = PeerFloorMismatchSeconds(host, p, sameFloor);
                bool alive = fresh && (sameFloor || mismatch < GhostDestroyGraceSeconds);
                GameObject go;
                if (alive)
                {
                    host.ghosts.TryGetValue(kv.Key, out go);
                    // rebuild when the remote player changed character or switched to/from the
                    // Past spaceship form (`charIdentity` alone doesn't change there).
                    byte knownId;
                    host.ghostIdentity.TryGetValue(kv.Key, out knownId);
                    bool wantShip = GhostWantsShip(host);
                    if (go != null && (knownId != p.charIdentity || host.ghostShips.Contains(kv.Key) != wantShip))
                    {
                        // The body is about to be replaced: its outline (and the material this mod
                        // owns) is released while the body still exists, not after a destroy.
                        host.ReleasePresentation(p.assignedSlot);
                        host.DestroyShadowPeer(p.assignedSlot);
                        host.DetachPlayerCheeseGhost(p.assignedSlot);
                        host.RetirePlayerCardboardGhost(p.assignedSlot);
                        host.ghostBodies.Remove(kv.Key);
                        DrawSmoothing.Clear(go.transform);
                        UnityEngine.Object.Destroy(go);
                        host.ghosts.Remove(kv.Key);
                        go = null;
                    }
                    if (go == null)
                    {
                        go = MakeGhost(host, p);
                        if (go != null)
                        {
                            p.ghostFrameNudgeAt = -99f;
                            host.ghosts[kv.Key] = go;
                            host.ghostIdentity[kv.Key] = p.charIdentity;
                            if (wantShip) host.ghostShips.Add(kv.Key); else host.ghostShips.Remove(kv.Key);
                            host.LogBoth("Ghost online for " + kv.Key + " (slot " + p.assignedSlot +
                                    ", character " + p.charIdentity + (wantShip ? ", ship" : "") + ")"
                                    + GhostShape(go)
                                    + (wantShip ? ShipCompare(PrefabBodyAnimator(go) != null
                                        ? PrefabBodyAnimator(go).GetComponent<tk2dBaseSprite>() : null) : ""));
                        }
                    }
                    if (go != null)
                    {
                        float interval = 1f / Mathf.Max(host.SendRateHz, 1f);
                        Vector3 target = Vector3.zero;
                        bool played = false;
                        p.presGunPlayed = false;
                        // 2026-10-27 播放缓冲：有发送端时间轴就按「现在 - 自适应延迟」插值（身体与动画同一时刻），
                        // 没有（旧端/裸姿态/刚换命名空间）才回到旧的最新样本外推。
                        if (host.RemotePlayout && p.playoutClock.Started && p.playoutHistory.Count >= 2)
                        {
                            float px, py;
                            PlayoutFrame shown;
                            bool extrapolated;
                            if (p.playoutHistory.Sample(p.playoutClock.RenderTime(Time.unscaledTime),
                                    out px, out py, out shown, out extrapolated))
                            {
                                target = new Vector3(px, py, p.netPos.z);
                                p.presClip = shown.clip;
                                p.presOverrideAnimKind = shown.overrideAnimKind;
                                p.presClipFlags = shown.flags;
                                p.presFrame = shown.frame;
                                p.presFlip = (shown.flags & EtgMultiplayerPlugin.NetworkUiHost.FlagFlipX) != 0;
                                p.presSprX = shown.sprX;
                                p.presGunId = shown.gunId;
                                p.presGunAngle = shown.gunAngle;
                                p.presGunOffset = new Vector2(shown.gunOffsetX, shown.gunOffsetY);
                                p.presGunPlayed = true;
                                played = true;
                                if (extrapolated) host.playoutExtrapolatedFrames++; else host.playoutInterpolatedFrames++;
                            }
                        }
                        if (!played)
                        {
                            host.playoutLegacyFrames++;
                            p.presClip = p.clipIndex;
                            p.presOverrideAnimKind = p.remoteOverrideAnimKind;
                            p.presClipFlags = p.clipFlags;
                            p.presFrame = p.clipFrame;
                            p.presFlip = p.flipX;
                            p.presSprX = p.sprLocalX;
                            target = EtgMultiplayerPlugin.NetworkUiHost.InterpEntityHistory(p.history, p.prevNetPos, p.netPos, p.lastPoseRenderTime, interval);
                            if (host.RemotePlayerArrivalExtrapolation && p.poseGate.Watermark.HasPoseSeq && p.history.Count >= 2)
                            {
                                float x, y, vx, vy;
                                if (p.history.TrySampleFromAge(Time.unscaledTime - p.poseUpdatedAt, out x, out y, out vx, out vy))
                                    target = new Vector3(x, y, p.netPos.z);
                            }
                        }
                        target.z -= 0.5f; // keep the ghost behind the local player
                        Vector3 cur = go.transform.position;
                        float distSq = (cur - target).sqrMagnitude;
                        go.transform.position = target;
                        if (distSq >= 2.25f)
                        {
                            p.smoothVel = Vector2.zero;
                            DrawSmoothing.Clear(go.transform);
                        }
                        else if (distSq > 0.000004f && dt > 0.0001f)
                        {
                            Vector2 expected = (Vector2)cur + p.smoothVel * dt;
                            Vector2 err = expected - (Vector2)target;
                            if (err.sqrMagnitude > 0.0004f)
                                DrawSmoothing.Corrected(go.transform, expected, target);
                            Vector2 stepVel = ((Vector2)target - (Vector2)cur) / dt;
                            p.smoothVel = Vector2.Lerp(p.smoothVel, stepVel, 0.5f);
                        }
                        else
                        {
                            p.smoothVel *= 0.5f;
                        }
                        DriveGhostAnimation(host, p, kv.Key, go);
                        // R8.2/R8.3: the gun uses the same sample time as the body it belongs to
                        // (both are driven from this ghost's interpolated pose in the same tick).
                        host.UpdateRemoteGunVisual(p, go);
                        host.TickShadowPlayer(p, go);
                    }
                }
                else if (host.ghosts.TryGetValue(kv.Key, out go) && go != null)
                {
                    dead.Add(kv.Key);
                }
            }
            // R8.4: one decision per frame for body/gun/outline visibility, taken after the ghosts
            // and their guns were updated so the three cannot disagree.
            host.TickPresentation(dt);
            // R11（用户要求：队友需要在小地图显示）：原生只给本地玩家画地图标记，这里在同一个
            // Minimap 下为每个远端队友补一个。放在呈现之后，标记的可见性直接取同一帧的身体结论。
            host.TickMinimapMarkers(dt);
            host.TickGhostCorpses();
            // 孤儿清理（用户 2026-09-23 现场读数：`ghosts` 字典一度到 **471** 条）：队友从
            // `remotePlayers` 消失时不一定经过上面的 `dead` 分支，剩下的键原本只会在 `!localInGame`
            // 时被整体清掉 ⇒ 泄漏。这里每帧只做一次"字典比队友多"的便宜判断，多了才扫。
            if (host.ghosts.Count > host.remotePlayers.Count)
            {
                host.scratchOrphanGhostIds.Clear();
                foreach (KeyValuePair<int, GameObject> kv in host.ghosts)
                    if (!host.remotePlayers.ContainsKey(kv.Key)) host.scratchOrphanGhostIds.Add(kv.Key);
                for (int i = 0; i < host.scratchOrphanGhostIds.Count; i++) dead.Add(host.scratchOrphanGhostIds[i]);
            }
            for (int i = 0; i < dead.Count; i++)
            {
                GameObject go;
                if (!host.ghosts.TryGetValue(dead[i], out go)) continue;
                if (go != null) UnityEngine.Object.Destroy(go);
                host.ghosts.Remove(dead[i]);
                host.ghostIdentity.Remove(dead[i]);
                // The outline and the material this mod created for that body go with it.
                int orphanSlot = PeerSlotForKey(host, dead[i]);
                bool orphan = orphanSlot < 0;
                if (orphan) orphanSlot = dead[i];
                host.ReleasePresentation(orphanSlot);
                host.DestroyShadowPeer(orphanSlot);
                if (orphan) host.RetirePlayerCheeseGhost(orphanSlot);
                else host.DetachPlayerCheeseGhost(orphanSlot);
                host.RetirePlayerCardboardGhost(orphanSlot);
                host.ghostBodies.Remove(dead[i]);
                host.ghostCostumes.Remove(dead[i]);
                host.ghostShips.Remove(dead[i]);
                host.LogBoth("Ghost removed for " + dead[i]);
            }
            host.PruneRemoteGunVisuals();
        }


        internal long costumeSwaps, costumeMissing;

        internal int PeerSlotForKey(EtgMultiplayerPlugin.NetworkUiHost host, int key)
        {
            global::EtgMultiplayer.EtgMultiplayerPlugin.Peer peer;
            return host.remotePlayers.TryGetValue(key, out peer) ? peer.assignedSlot : -1;
        }

        // #619：原版的条件是**这一局是 Pilot 的 Past**（`Dungeon.cs:1596-1601`：
        // `LevelOverrideState == CHARACTER_PAST && PrimaryPlayer.characterIdentity == Pilot`），
        // 不是「队友自己是 Pilot」。Pilot 的 Past 一到，**所有队友**都换成 `PlayerCoopShip`。
        // 判据读场景里的 `PilotPastController`（`pastSceneIsPilot`），不读本机
        // `PrimaryPlayer`——客机上那是本地玩家，他未必是开场那个角色。
        internal bool GhostWantsShip(EtgMultiplayerPlugin.NetworkUiHost host)
        {
            return host.pastSceneActive && host.pastSceneIsPilot;
        }

        // #619 诊断：ghost 建好后它到底长什么样——层级、sprite、动画。
        // 用户截图里队友显示成一颗红球/或整架消失，日志只看得到「建了」，
        // 看不出建出来的东西有没有可渲染的 sprite。
        internal static string GhostShape(GameObject go)
        {
            if (go == null) return " shape=null";
            tk2dSpriteAnimator anim = PrefabBodyAnimator(go);
            tk2dBaseSprite sprite = anim != null ? anim.GetComponent<tk2dBaseSprite>() : null;
            StringBuilder sb = new StringBuilder(" shape=");
            sb.Append(go.name).Append("{children=").Append(go.transform.childCount);
            sb.Append(",anim=").Append(anim == null ? "-" : anim.name);
            sb.Append(",sprite=").Append(sprite == null ? "-" : sprite.name);
            if (sprite != null)
            {
                sb.Append(",id=").Append(sprite.spriteId);
                sb.Append(",tex=").Append(sprite.Collection != null ? sprite.Collection.spriteCollectionName : "-");
                sb.Append(",en=").Append(sprite.renderer != null && sprite.renderer.enabled ? 1 : 0);
                Vector3 lp = sprite.transform.localPosition;
                sb.Append(",lp=").Append(lp.x.ToString("F2")).Append(",").Append(lp.y.ToString("F2"))
                    .Append(",").Append(lp.z.ToString("F2"));
                // 机身实际渲染用的那张图，以及调色板槽有没有被写进去。
                // `tex=` 读的是 collection 名（`Pilot_Ship_Collection`），那是图集**身份**；
                // 真正决定像素的是材质上的 `_MainTex`——`PlayerPalettized` 下它是
                // `atlas0_pmap` 那张红色遮罩，靠 `_PaletteTex` 才映射成真实颜色。
                // 两者要一起看才知道画出来是飞船还是那颗红球。
                Material mat = sprite.renderer != null ? sprite.renderer.sharedMaterial : null;
                if (mat != null)
                {
                    Texture main = mat.HasProperty("_MainTex") ? mat.GetTexture("_MainTex") : null;
                    Texture pal = mat.HasProperty("_PaletteTex") ? mat.GetTexture("_PaletteTex") : null;
                    sb.Append(",main=").Append(main != null ? main.name : "-");
                    sb.Append(",pal=").Append(pal != null ? pal.name : "-");
                    sb.Append(",shader=").Append(mat.shader != null ? mat.shader.name : "-");
                }
            }
            if (anim != null && anim.CurrentClip != null) sb.Append(",clip=").Append(anim.CurrentClip.name);
            return sb.Append("}").ToString();
        }

        // #619 诊断：把「原版自己渲染的飞船」与「ghost 飞船」并排打出来。
        // 原版本机玩家在 Pilot Past 里用的是 `PlayerRogueShip` + `PlayerSpaceshipController`，
        // 它渲染正确；拿它当基准才能知道 ghost 差在哪一字段，而不是继续猜。
        internal static string ShipCompare(tk2dBaseSprite ghost)
        {
            StringBuilder sb = new StringBuilder(" shipcmp{ghost=");
            DescribeShipSprite(sb, ghost);
            sb.Append(" | native=");
            try
            {
                PlayerController[] all = GameManager.Instance != null ? GameManager.Instance.AllPlayers : null;
                tk2dBaseSprite found = null;
                if (all != null)
                    for (int i = 0; i < all.Length; i++)
                        if (all[i] is PlayerSpaceshipController && all[i].sprite != null) { found = all[i].sprite; break; }
                DescribeShipSprite(sb, found);
            }
            catch (Exception e) { sb.Append("err:").Append(e.Message); }
            return sb.Append("}").ToString();
        }

        internal static void DescribeShipSprite(StringBuilder sb, tk2dBaseSprite s)
        {
            if (s == null) { sb.Append("-"); return; }
            sb.Append("id=").Append(s.spriteId);
            sb.Append(",mode=").Append((int)s.OverrideMaterialMode);
            Renderer r = s.renderer;
            if (r == null) { sb.Append(",noRenderer"); return; }
            Material im = r.sharedMaterial;
            sb.Append(",mat=").Append(im != null ? im.name : "-");
            sb.Append(",matId=").Append(im != null ? im.GetInstanceID() : 0);
            if (im != null)
            {
                Texture main = im.HasProperty("_MainTex") ? im.GetTexture("_MainTex") : null;
                Texture pal = im.HasProperty("_PaletteTex") ? im.GetTexture("_PaletteTex") : null;
                sb.Append(",main=").Append(main != null ? main.name : "-");
                sb.Append(",pal=").Append(pal != null ? pal.name : "-");
                sb.Append(",shader=").Append(im.shader != null ? im.shader.name : "-");
                if (im.HasProperty("_OverrideColor")) { Color c = im.GetColor("_OverrideColor"); sb.Append(",ov=").Append(c.r.ToString("F2")).Append("/").Append(c.g.ToString("F2")).Append("/").Append(c.b.ToString("F2")).Append("/").Append(c.a.ToString("F2")); }
                if (im.HasProperty("_FlatColor")) { Color c = im.GetColor("_FlatColor"); sb.Append(",flat=").Append(c.r.ToString("F2")).Append("/").Append(c.g.ToString("F2")).Append("/").Append(c.b.ToString("F2")).Append("/").Append(c.a.ToString("F2")); }
                if (im.HasProperty("_Perpendicular")) sb.Append(",perp=").Append(im.GetFloat("_Perpendicular"));
            }
            sb.Append(",en=").Append(r.enabled ? 1 : 0);
            sb.Append(",visible=").Append(r.isVisible ? 1 : 0);
            sb.Append(",sort=").Append(r.sortingOrder);
        }

        internal GameObject MakeGhost(EtgMultiplayerPlugin.NetworkUiHost host, global::EtgMultiplayer.EtgMultiplayerPlugin.Peer p)
        {
            try
            {
                if (p.charIdentity == byte.MaxValue) return MakeFallbackGhost(host, p);
                bool custom = CompatShadowCharacter.IsCustomIdentity(p.charIdentity);
                bool shipForm = GhostWantsShip(host);

                // #619：Pilot 的 Past 场景里，原版把**合作玩家**换成异色小飞机——
                // `Dungeon.cs:1590-1601`：`LevelOverrideState == CHARACTER_PAST`
                // && `PrimaryPlayer.characterIdentity == Pilot` && `!IsCoopPast`
                // → `BraveResources.Load("PlayerCoopShip")`。那个 prefab 的
                // `PlayerSpaceshipController.PaletteTex` 指向 `atlas0_coop_palette`，
                // 就是「异色」的来源（`PlayerSpaceshipController.cs:33-36` 把调色板
                // 塞进 `_PaletteTex`）。
                // 不换的话，客机看到的是队友**步行常规角色**，不是小飞机。
                string path = shipForm ? "PlayerCoopShip"
                    : CharacterSelectController.GetCharacterPathFromIdentity(custom
                        ? PlayableCharacters.Pilot : (PlayableCharacters)p.charIdentity);
                GameObject prefab = BraveResources.Load(path) as GameObject;
                if (prefab == null) return custom ? null : MakeFallbackGhost(host, p);

                GameObject go = UnityEngine.Object.Instantiate(prefab);
                go.name = "EtgmGhost_slot" + p.assignedSlot;
                // R8.6: the character's alternate costume is a different tk2dSpriteAnimation
                // library (often with its own atlas), authored on the prefab.  The instantiated
                // ghost has its logic stripped, so the libraries are read off the prefab here and
                // kept with the body: the receiver then swaps to *its own* copy of that library,
                // which is why a teammate's costume matches without shipping assets over the wire.
                try
                {
                    PlayerController prefabPlayer = prefab.GetComponent<PlayerController>();
                    // R11：这个角色自己的小地图图标 prefab（原生 `PlayerController.minimapIconPrefab`），
                    // 地图标记用它，而不是拿本地玩家的图标顶替。
                    try { host.ghostMinimapIcons[p.assignedSlot] = prefabPlayer != null ? prefabPlayer.minimapIconPrefab : null; }
                    catch (Exception) { }
                    global::EtgMultiplayer.EtgMultiplayerPlugin.GhostCostume costume;
                    if (!host.ghostCostumes.TryGetValue(p.assignedSlot, out costume))
                    {
                        costume = new global::EtgMultiplayer.EtgMultiplayerPlugin.GhostCostume();
                        host.ghostCostumes[p.assignedSlot] = costume;
                    }
                    // PlayerController.BaseAnimationLibrary is private; the prefab's *body*
                    // animator carries the base library, and AlternateCostumeLibrary is public.
                    // The body animator is the named one (a prefab also has item/held-object
                    // animators - taking the first one reverted a costume to ItemAnimation).
                    tk2dSpriteAnimator prefabAnimator = PrefabBodyAnimator(prefab);
                    costume.baseLibrary = prefabAnimator != null ? prefabAnimator.Library : null;
                    costume.altLibrary = prefabPlayer != null ? prefabPlayer.AlternateCostumeLibrary : null;
                    GameObject template;
                    if (custom && !shipForm && CompatApi.TryGetShadowCharacterPrefab(p.charIdentity, out template))
                    {
                        // Only the Pilot shell was cloned. Borrow the registered body's art, never
                        // its controller, events, children or minimap prefab (also instantiated later).
                        PlayerController sourcePlayer = template.GetComponent<PlayerController>();
                        tk2dBaseSprite source = sourcePlayer.sprite ?? EtgMultiplayerPlugin.NetworkUiHost.FindBodySprite(template);
                        if (source != null && source.Collection != null)
                        {
                            tk2dSpriteAnimator anim = PrefabBodyAnimator(go);
                            tk2dBaseSprite target = anim.GetComponent<tk2dBaseSprite>();
                            tk2dSpriteAnimator sourceAnim = source.GetComponent<tk2dSpriteAnimator>();
                            anim.Stop();
                            anim.ForceClearCurrentClip();
                            anim.playAutomatically = false;
                            anim.MuteAudio = true;
                            anim.Library = costume.baseLibrary = sourceAnim != null ? sourceAnim.Library : null;
                            if (sourceAnim != null) anim.DefaultClipId = sourceAnim.DefaultClipId;
                            costume.altLibrary = sourcePlayer.AlternateCostumeLibrary;
                            target.usesOverrideMaterial = false;
                            target.SetSprite(source.Collection, source.spriteId);
                            Material authored = source.renderer.sharedMaterial;
                            if (authored != null && source.usesOverrideMaterial)
                            {
                                Material material = target.renderer.material;
                                material.shader = authored.shader;
                                material.CopyPropertiesFromMaterial(authored);
                                target.OverrideMaterialMode = source.OverrideMaterialMode;
                            }
                            target.scale = source.scale;
                            target.transform.localScale = source.transform.localScale;
                            target.transform.localPosition = source.transform.localPosition;
                        }
                    }
                    PlayerSpaceshipController prefabShip = prefabPlayer as PlayerSpaceshipController;
                    costume.shipCorpseLibrary = prefabShip != null ? prefabShip.TimefallCorpseLibrary : null;
                    costume.altApplied = false;
                    costume.character = p.charIdentity;
                }
                catch (Exception e) { host.LogBoth("costume libraries for character " + p.charIdentity + ": " + e.Message); }

                // keep only the body ("PlayerSprite") and a shadow if present:
                // hands are positioned by destroyed logic (they render as pink
                // error quads) and CollectedCoin is a prop with a gold icon
                // #619：`PlayerCoopShip` 的 `PlayerSprite` **不在根的直接子对象里**，
                // 它挂在 `PlayerRotatePoint` 下面（UnityPy 直读 brave_resources_001：
                // 根→PlayerRotatePoint(localPos 1.06,1.19,0)→PlayerSprite(localPos -1.06,-1.19,0.5)，
                // 两者相抵正好归零）。原来的裁剪只看直接子对象，`PlayerRotatePoint`
                // 不叫 `PlayerSprite` 就被整棵删掉，连同里面唯一的可见 sprite——
                // 客机因此只看到本地那一架飞船（用户截图 2026-11-08）。
                // 先把 `PlayerSprite` 提到根下（保持世界位姿），再按名字裁。
                // #619：`PlayerSprite` 的父节点因角色而异——
                // 常规角色直接挂在根下，`PlayerCoopShip` 挂在
                // `PlayerRotatePoint`（localPos (1.06,1.19,0)）下、
                // 子节点 localPos (-1.06,-1.19,0.5)，两者相抵归零。
                // 早先为「只保留机身」把 sprite 提到根下并写死 (0,0,0.5)，
                // 但那样会丢掉 `PlayerRotatePoint` 携带的旋转/位置补偿，
                // 用户实测 ghost 会偏到屏幕顶部（2026-11-08 图 22）。
                // 现在保持原层级不动，只裁掉不用的兄弟节点。
                Transform body = null;
                foreach (Transform candidate in go.GetComponentsInChildren<Transform>(true))
                    if (candidate.name == "PlayerSprite") { body = candidate; break; }
                for (int i = go.transform.childCount - 1; i >= 0; i--)
                {
                    Transform c = go.transform.GetChild(i);
                    if (c.name == "PlayerSprite" || c.name == "shadow" || c.name == "Shadow") continue;
                    // 机身所在的父节点要留住（飞船是 `PlayerRotatePoint`，
                    // 它携带位置/旋转补偿；删掉会让 sprite 归零到根上）。
                    if (body != null && c == body.parent) continue;
                    UnityEngine.Object.Destroy(c.gameObject);
                }

                // CharacterAnimationRandomizer.Start will be stripped from this replica.
                if (!shipForm && body != null && p.charIdentity == (byte)PlayableCharacters.Eevee)
                    PlayerCosmicReplication.BindEeveeBody(body.GetComponent<tk2dBaseSprite>(),
                        prefab.GetComponent<PlayerController>(), prefab.GetComponent<CharacterAnimationRandomizer>(), true);

                // strip every remaining logic component; keep the tk2d visual stack
                MonoBehaviour[] comps = go.GetComponentsInChildren<MonoBehaviour>(true);
                for (int i = 0; i < comps.Length; i++)
                {
                    MonoBehaviour mb = comps[i];
                    if (mb is tk2dBaseSprite || mb is tk2dSpriteAnimator) continue;
                    UnityEngine.Object.Destroy(mb);
                }
                Collider[] cols = go.GetComponentsInChildren<Collider>(true);
                for (int i = 0; i < cols.Length; i++) UnityEngine.Object.Destroy(cols[i]);
                Rigidbody[] rbs = go.GetComponentsInChildren<Rigidbody>(true);
                for (int i = 0; i < rbs.Length; i++) UnityEngine.Object.Destroy(rbs[i]);

                // #619：前面把 `PlayerSpaceshipController` 剔掉了（它不在保留名单里），
                // 而「异色」正是它在 `Start()` 里做的：
                // `sprite.renderer.material.SetTexture("_PaletteTex", PaletteTex)`
                // （`decompiled/PlayerSpaceshipController.cs:33-36`）。
                // 组件既然被删，这里就把同一个操作直接做掉。
                if (shipForm)
                {
                    PlayerSpaceshipController ship = prefab.GetComponent<PlayerSpaceshipController>();
                    // 必须落在**机身**上。`GetComponentInChildren` 返回的是第一个，
                    // 而 `PlayerCoopShip` 的层级里 `CollectedCoin` 排在 `PlayerSprite` 前面，
                    // 且 `Destroy` 要到帧末才生效——上面裁剪掉的金币此刻还在，
                    // 于是调色板/离地高度/Z 深度全部写到那枚即将消失的金币上，
                    // 机身仍是未经过调色板映射的红色遮罩（`atlas0_pmap` 整片红），
                    // 画面上就是用户截图里那颗红球（2026-11-08）。
                    tk2dSprite shipSprite = body != null ? body.GetComponent<tk2dSprite>() : null;
                    if (shipSprite == null) shipSprite = go.GetComponentInChildren<tk2dSprite>(true);
                    host.LogBoth("SHIP-PATCH obj=" + (shipSprite != null ? shipSprite.gameObject.name : "-")
                        + " body=" + (body != null ? body.name : "-")
                        + " id=" + (shipSprite != null ? shipSprite.spriteId : -1)
                        + " mat=" + (shipSprite != null && shipSprite.renderer != null && shipSprite.renderer.sharedMaterial != null
                            ? shipSprite.renderer.sharedMaterial.name : "-"));
                    if (shipSprite != null && shipSprite.renderer != null)
                    {
                        // `PlayerController.Start()` 对**所有**玩家（含飞船）无条件做这两步
                        // （`decompiled/PlayerController.cs:1387-1388`）：
                        //   sprite.usesOverrideMaterial = true;
                        //   renderer.material.SetFloat("_Perpendicular", ...GetFloat(...));
                        // 组件被剔掉后 Start() 不会跑，这里补上——顺序也照原版：
                        // 先开 override，再写材质属性。`renderer.material` 第一次访问
                        // 才会创建实例；如果先调 `IsPerpendicular` 的 setter（它会 ForceBuild
                        // → UpdateMaterial），走到的还是共享材质那条分支。
                        shipSprite.usesOverrideMaterial = true;
                        Material shipMat = shipSprite.renderer.material;
                        if (shipMat.HasProperty("_Perpendicular"))
                            shipMat.SetFloat("_Perpendicular", shipMat.GetFloat("_Perpendicular"));
                        // 调色板：**统一用材质自带的 `atlas0_palette`**（蓝色系）。
                        // 用户 2026-11-08 决定：所有 ghost 小飞机都保持蓝色，
                        // 靠**机体周围的描边颜色**区分队友（与普通角色 ghost 同一机制，
                        // 见 `EnsureRemoteOutline` / `OutlineColorForSlot`）。
                        // 之前试过改用 `PlayerCoopShip.PaletteTex`（`atlas0_coop_palette`，
                        // 粉紫系），确实能跟本地那架区分开，但游戏里只有固定几张调色板、
                        // 没有按 P1–P4 分的版本，做不到「颜色与左上角玩家色一一对应」；
                        // 描边方案不需要新生成纹理，且与角色 ghost 的表现一致。
                        Texture shipPal = shipMat.HasProperty("_PaletteTex")
                            ? shipMat.GetTexture("_PaletteTex") : null;
                        if (shipPal == null && ship != null) shipPal = ship.PaletteTex;
                        if (shipPal != null) host.shipPalettes[p.assignedSlot] = shipPal;
                        // #619：shader 也必须存住并每帧拉回。
                        // `PlayerController` 的 `Start()` 里有
                        //   if (... && !(this is PlayerSpaceshipController))
                        //       sprite.renderer.material.shader = ShaderCache.Acquire(LocalShaderName);
                        // （`decompiled/PlayerController.cs:1408-1411`）
                        // ——飞船本该被这条豁免，但 ghost 上没有 `PlayerSpaceshipController`
                        // 组件，于是被当成普通玩家换成了 `Brave/PlayerShader`。
                        // 那个 shader **没有 `_PaletteTex` 属性**，索引图就被当普通贴图显示，
                        // 画出来正是用户看到的那颗红球。
                        // w56 读数直接拍到这次替换：第一帧 shader=PlayerPalettized、hasPalProp=1，
                        // 之后 shader=PlayerShader、hasPalProp=0、wrote=0。
                        if (shipMat.shader != null) host.shipShaders[p.assignedSlot] = shipMat.shader;
                        host.LogBoth("SHIP-PAL fromMat="
                            + (shipMat.HasProperty("_PaletteTex") && shipMat.GetTexture("_PaletteTex") != null
                                ? shipMat.GetTexture("_PaletteTex").name : "-")
                            + " fromPrefab=" + (ship != null && ship.PaletteTex != null ? ship.PaletteTex.name : "-")
                            + " stored=" + (shipPal != null ? shipPal.name : "-")
                            + " prop=" + (shipMat.HasProperty("_PaletteTex") ? 1 : 0)
                            + " shader=" + (shipMat.shader != null ? shipMat.shader.name : "-"));
                        // `PlayerSpaceshipController.Start()` 还会把 sprite 抬到离地 3，
                        // 再按高度重算 z 深度（`decompiled/PlayerSpaceshipController.cs:38-41`）:
                        //   ToggleHandRenderers(false); IsPerpendicular = false;
                        //   HeightOffGround = 3f; UpdateZDepth();
                        // 那个组件被剔掉了、`Start()` 不会跑，于是 ghost 停在默认 ZDepth 上，
                        // 被飞船舰体/背景挡住——用户截图里就是「本地那架不见了」(2026-11-08)。
                        shipSprite.IsPerpendicular = false;
                        shipSprite.HeightOffGround = 3f;
                        shipSprite.UpdateZDepth();
                    }
                }

                // native look: no tint, the ghost renders with the character's
                // original colors (slot colors kept in GhostColors for future use)

                Vector3 pos = p.lastPos;
                pos.z -= 0.5f;
                go.transform.position = pos;
                host.LogBoth("Ghost spawned as '" + path + "' for slot " + p.assignedSlot);

                // one-shot visual tree dump: where are the body sprite/animator?
                StringBuilder sb = new StringBuilder("Ghost tree [" + path + "]: ");
                tk2dBaseSprite[] spr = go.GetComponentsInChildren<tk2dBaseSprite>(true);
                for (int i = 0; i < spr.Length; i++)
                {
                    sb.Append("S:").Append(spr[i].gameObject.name);
                    tk2dSpriteCollectionData col = spr[i].Collection;
                    sb.Append("(").Append(col != null ? col.name : "?").Append(") ");
                }
                tk2dSpriteAnimator[] ans = go.GetComponentsInChildren<tk2dSpriteAnimator>(true);
                for (int i = 0; i < ans.Length; i++)
                {
                    sb.Append("A:").Append(ans[i].gameObject.name);
                    sb.Append("(clips=").Append(ans[i].Library != null && ans[i].Library.clips != null
                        ? ans[i].Library.clips.Length : 0).Append(") ");
                }
                host.LogBoth(sb.ToString());
                return go;
            }
            catch (Exception e)
            {
                host.LogBoth("Ghost make failed: " + e.Message);
                return null;
            }
        }

        internal GameObject MakeFallbackGhost(EtgMultiplayerPlugin.NetworkUiHost host, global::EtgMultiplayer.EtgMultiplayerPlugin.Peer p)
        {
            GameManager gm = GameManager.Instance;
            if (gm == null || gm.PrimaryPlayer == null) return null;
            tk2dBaseSprite src;
            try { src = gm.PrimaryPlayer.sprite; } catch { src = null; }
            if (src == null || src.Collection == null) return null;

            GameObject go = new GameObject("EtgmGhost_slot" + p.assignedSlot);
            go.AddComponent<MeshRenderer>();
            go.AddComponent<MeshFilter>();
            tk2dSprite sp = go.AddComponent<tk2dSprite>();
            sp.Collection = src.Collection;
            sp.spriteId = src.spriteId;
            sp.scale = src.scale;
            // 与描边同一个来源：按槽位取色（槽位 0 以前被夹到槽位 1 的颜色，和 P2 撞色）。
            Color ghostColor = EtgMultiplayerPlugin.NetworkUiHost.SlotColor(p.assignedSlot);
            sp.color = new Color(ghostColor.r, ghostColor.g, ghostColor.b, 0.80f);
            sp.Build();

            Vector3 pos = p.lastPos;
            pos.z -= 0.5f;
            go.transform.position = pos;
            return go;
        }

        // Custom walking bodies need a common clip order: e.g. index 4 is Convict idle but Pilot death.
        // Only an index goes over C384; names and artwork are resolved from this process's own libraries.
        internal tk2dSpriteAnimation pilotPoseLibrary;
        internal tk2dSpriteAnimation PilotPoseLibrary
        {
            get
            {
                if (pilotPoseLibrary == null)
                {
                    GameObject prefab = CompatShadowCharacter.ResolvePrefab((int)PlayableCharacters.Pilot);
                    tk2dSpriteAnimator body = prefab != null ? PrefabBodyAnimator(prefab) : null;
                    if (body != null) pilotPoseLibrary = body.Library;
                }
                return pilotPoseLibrary;
            }
        }

        internal static tk2dSpriteAnimationClip NamedPoseClip(tk2dSpriteAnimationClip[] clips, string name)
        {
            int index = EtgMultiplayerPlugin.NetworkUiHost.PoseClipIndexByName(clips, name);
            return index >= 0 ? clips[index] : null;
        }

        internal void DriveGhostAnimation(EtgMultiplayerPlugin.NetworkUiHost host, global::EtgMultiplayer.EtgMultiplayerPlugin.Peer p, int key, GameObject go)
        {
            try
            {
                // one-shot structural comparison: local player vs ghost visual
                // mount points (sprite local offsets drive turn-around jitter)
                if (!loggedPlayerStructure)
                {
                    loggedPlayerStructure = true;
                    try
                    {
                        GameManager gm = GameManager.Instance;
                        tk2dBaseSprite ls = gm.PrimaryPlayer.sprite;
                        tk2dSpriteAnimator la = gm.PrimaryPlayer.spriteAnimator;
                        if (ls != null)
                        {
                            host.LogBoth("LOCAL sprite: obj='" + ls.gameObject.name + "' parent='" +
                                    (ls.transform.parent != null ? ls.transform.parent.name : "<root>") +
                                    "' localPos=" + ls.transform.localPosition.ToString("F3") +
                                    " scale=" + ls.transform.localScale.ToString("F3"));
                        }
                        if (la != null)
                        {
                            host.LogBoth("LOCAL animator: obj='" + la.gameObject.name + "' parent='" +
                                    (la.transform.parent != null ? la.transform.parent.name : "<root>") + "'");
                        }
                        tk2dBaseSprite gs = go.GetComponentInChildren<tk2dBaseSprite>(true);
                        if (gs != null)
                        {
                            host.LogBoth("GHOST  sprite: obj='" + gs.gameObject.name + "' parent='" +
                                    (gs.transform.parent != null ? gs.transform.parent.name : "<root>") +
                                    "' localPos=" + gs.transform.localPosition.ToString("F3") +
                                    " scale=" + gs.transform.localScale.ToString("F3"));
                        }
                    }
                    catch (Exception e2) { host.LogBoth("structure log failed: " + e2.Message); }
                }

                // prefab visual tree: CollectedCoin(props) / PlayerSprite (BODY)
                // / hands. The body animator is the child named "PlayerSprite";
                // fall back to the animator with the most clips.
                // Resolved once per ghost (the cache also keeps the presentation tick free of this
                // search): scanning the children every frame allocated an array per frame.
                GhostBody ghostBody = host.GhostBodyFor(key, go);
                tk2dSpriteAnimator anim = ghostBody.animator;
                if (anim == null) return;
                anim.playAutomatically = false;
                // A bad CurrentClip is also dangerous in tk2d's own LateUpdate, even when
                // this pose is skipped. Stop without reading frame zero or resetting the sprite.
                if (anim.CurrentClip != null && !EtgMultiplayerPlugin.NetworkUiHost.PlayablePoseClip(anim.CurrentClip))
                {
                    anim.Stop();
                    anim.ForceClearCurrentClip();
                }
                if (!ApplyRemoteCostume(host, p, anim)) return;

                // #619：飞船形态不能按索引映射 clip。主机发的是**常规角色**的 clip 索引，
                // 而 `PlayerCoopShip` 的库是另一套（shared_auto_002 的
                // `8280630779479504734`，32 个 clip：`idle_e`/`fire_e`/`dodgeroll_*`）——
                // 索引指过去是无关帧，画面上就是那颗红球（用户截图 2026-11-08）。
                // 飞船只需要姿态与朝向，动画按自己库的 `idle_e` 循环即可。
                if (host.ghostShips.Contains(key))
                {
                    // #619：原先写死播 `idle_e`，所以客机上队友的小飞机**永远不开火**。
                    // 原版的开火表现就是 `fire_<octant>` 这组 clip，由
                    // `PlayerSpaceshipController.GetBaseAnimationName()`
                    // （`decompiled/PlayerSpaceshipController.cs:164-195`）按
                    // `m_isFiring` 在 `idle_<octant>` / `fire_<octant>` 之间切换。
                    // ghost 没有这个组件，但**两端的飞船库是同一个**
                    // （`Pilot_Ship_Animation`，shared_auto_002 的 8280630779479504734），
                    // 所以主机发来的 clip 索引在客机这边指的是同一条 clip——
                    // 直接按索引播放即可，不需要额外的开火位。
                    // （先用 `FlagFireCaptured` 试过：飞船走的是
                    // `bulletBank.CreateProjectileFromBank`，不经武器 muzzle pool，
                    // 那个位在飞船形态下不会置起。）
                    tk2dSpriteAnimationClip[] shipClips = anim.Library.clips;
                    tk2dSpriteAnimationClip want = p.presClip < shipClips.Length ? shipClips[p.presClip] : null;
                    if (!EtgMultiplayerPlugin.NetworkUiHost.PlayablePoseClip(want)) want = NamedPoseClip(shipClips, "idle_e");
                    if (want == null && EtgMultiplayerPlugin.NetworkUiHost.PlayablePoseClip(shipClips[0])) want = shipClips[0];
                    if (want != null && anim.CurrentClip != want) anim.Play(want);
                    bool firing = want != null && want.name != null && want.name.StartsWith("fire");
                    tk2dBaseSprite shipSpr = ghostBody.animatorSprite;
                    if (shipSpr != null)
                    {
                        ApplyRemoteOverrideColor(host, p, shipSpr);
                        // #619：`_PaletteTex` 必须在**每帧**重写。
                        // w51 持续读数（同一材质实例 matId=-119188 不变）显示：
                        //   第一次采样 pal=atlas0_palette
                        //   之后每次都是 pal=-
                        // 即写进去的调色板在建好后被换掉了。原因是 tk2d 的
                        // `ForceUpdateMaterial()`（`decompiled/tk2dBaseSprite.cs:509-515`）
                        // 会把 `renderer.material` 重新赋成 collection 的共享材质。
                        //
                        // 2026-11-08 更正（独立核验指出，已复核）：这份共享材质**并不是**
                        // 「只有 mainTexture、没有 _PaletteTex」。`tools/inspect_pilot_ship_palette.py`
                        // 的 `m_TexEnvs` 直读证明它本来就绑着 `atlas0_palette`（16×16 默认调色板）。
                        // 丢的是 `PlayerSpaceshipController.Start()` 写进去的 **coop 调色板**；
                        // 与此同时 shader 被换成不认 `_PaletteTex` 的那份
                        // （`Brave/PlayerPalettized` → `Brave/PlayerShader`，`hasPalProp=1 → 0`，
                        //  SHIP-POKE 实读）。所以画面上那颗红球的直接原因是 **shader 被换**，
                        // 不是「贴图槽不存在」。
                        // `needMaterialInstance == 0` 只说明不必按 spriteDefinition 逐条建实例，
                        // 推不出「只有 mainTexture」。
                        //
                        // 而 `atlas0_pmap` 是**索引图**（G/B 恒 0、A 只有 0/255），
                        // shader 不认调色板时就只剩索引本身的红色。
                        // 写 `sharedMaterial`，不是 `renderer.material`。
                        // `renderer.material` 在 sharedMaterial 是共享资源时会**复制**一份实例，
                        // 而 tk2d 的 `tk2dSprite.UpdateMaterial()`（`decompiled/tk2dSprite.cs:305-318`）
                        // 在 `OVERRIDE_MATERIAL_SIMPLE` 下操作的正是 `renderer.sharedMaterial`：
                        // 它比较 `sharedMaterial != materialInst` 后直接写 `sharedMaterial.mainTexture`。
                        // 换句话说 tk2d 承认的持久载体是 sharedMaterial；
                        // 写实例的那一份会在它下一次处理时被绕开（w52 实测：写了仍读到 null）。
                        Material sm = shipSpr.renderer != null ? shipSpr.renderer.sharedMaterial : null;
                        Texture shipPal;
                        host.shipPalettes.TryGetValue(p.assignedSlot, out shipPal);
                        Shader shipShader;
                        host.shipShaders.TryGetValue(p.assignedSlot, out shipShader);
                        bool wrote = false;
                        if (sm != null && shipShader != null && sm.shader != shipShader)
                            sm.shader = shipShader;
                        if (sm != null && sm.HasProperty("_PaletteTex") && shipPal != null)
                        {
                            sm.SetTexture("_PaletteTex", shipPal);
                            wrote = true;
                        }
                        // 读完立刻读回，确认 SetTexture 有没有真的落在这份材质上。
                        if (Time.unscaledTime - host.ghostPokeLogAt >= 5f)
                        {
                            host.ghostPokeLogAt = Time.unscaledTime;
                            host.LogBoth("SHIP-POKE pal=" + (shipPal != null ? shipPal.name : "-")
                                + " wrote=" + (wrote ? 1 : 0)
                                + " readback=" + (sm != null && sm.HasProperty("_PaletteTex") && sm.GetTexture("_PaletteTex") != null
                                    ? sm.GetTexture("_PaletteTex").name : "-")
                                + " smId=" + (sm != null ? sm.GetInstanceID() : 0)
                                + " shader=" + (sm != null && sm.shader != null ? sm.shader.name : "-")
                                + " hasPalProp=" + (sm != null && sm.HasProperty("_PaletteTex") ? 1 : 0)
                                + " hasMainProp=" + (sm != null && sm.HasProperty("_MainTex") ? 1 : 0)
                                + " sharedIsSame=" + (sm != null && shipSpr.renderer != null && shipSpr.renderer.sharedMaterial == sm ? 1 : 0));
                        }
                        shipSpr.FlipX = p.presFlip;
                        bool rolling = want != null && want.name != null && want.name.StartsWith("dodgeroll", StringComparison.Ordinal);
                        EtgMultiplayerPlugin.NetworkUiHost.ApplyGhostShipRotation(p, shipSpr, rolling);
                    }
                    if (Time.unscaledTime - host.ghostShipLogAt >= 5f)
                    {
                        host.ghostShipLogAt = Time.unscaledTime;
                        tk2dBaseSprite s2 = shipSpr;
                        // 读 `renderer.material`（实际渲染用的那份），不是 `sharedMaterial`：
                        // 重写调色板写的就是前者，读数必须看同一个对象。
                        Material m2 = s2 != null && s2.renderer != null ? s2.renderer.sharedMaterial : null;
                        host.LogBoth("SHIP-ANIM firing=" + (firing ? 1 : 0)
                            + " lib=" + (anim.Library != null ? anim.Library.name : "-")
                            + " clip=" + (anim.CurrentClip != null ? anim.CurrentClip.name : "-")
                            + " frame=" + (EtgMultiplayerPlugin.NetworkUiHost.PlayablePoseClip(anim.CurrentClip) ? EnemyChildPlayback.ReadFrame(anim) : -1)
                            + " id=" + (s2 != null ? s2.spriteId : -1)
                            + " obj=" + (s2 != null ? s2.gameObject.name : "-")
                            + " mat=" + (m2 != null ? m2.name : "-")
                            + " matId=" + (m2 != null ? m2.GetInstanceID() : 0)
                            + " pal=" + (m2 != null && m2.HasProperty("_PaletteTex") && m2.GetTexture("_PaletteTex") != null
                                ? m2.GetTexture("_PaletteTex").name : "-")
                            + " main=" + (m2 != null && m2.HasProperty("_MainTex") && m2.GetTexture("_MainTex") != null
                                ? m2.GetTexture("_MainTex").name : "-")
                            + " vis=" + (s2 != null && s2.renderer != null && s2.renderer.isVisible ? 1 : 0));
                    }
                    return;
                }

                // replay the exact clip AND phase the remote player is on (same
                // character asset => identical clip ordering), plus facing flip.
                // Restart on clip changes; nudge drift over 3 frames at most once per peer per cooldown.
                // 2026-10-27：读 pres*（播放缓冲在渲染时刻取出的那一条），与身体位置同一时刻。
                tk2dSpriteAnimationClip[] clips = anim.Library.clips;
                tk2dSpriteAnimationClip poseClip = p.presClip < clips.Length ? clips[p.presClip] : null;
                bool localFallback = false;
                if ((p.presClipFlags & EtgMultiplayerPlugin.NetworkUiHost.FlagPilotPose) != 0)
                {
                    tk2dSpriteAnimation common = PilotPoseLibrary;
                    tk2dSpriteAnimationClip named = p.presClip != byte.MaxValue && common != null
                        && common.clips != null && p.presClip < common.clips.Length ? common.clips[p.presClip] : null;
                    poseClip = named != null && common != anim.Library ? NamedPoseClip(clips, named.name) : named;
                    localFallback = poseClip == null;
                }
                else if (CompatShadowCharacter.IsCustomIdentity(p.charIdentity)
                    && p.presOverrideAnimKind == EtgMultiplayerPlugin.NetworkUiHost.OverrideAnimNone)
                {
                    // An older native pose can outlive its announced body in the playout history.
                    // Its private library index says nothing about the new custom body's action.
                    localFallback = true;
                }
                if (localFallback || !EtgMultiplayerPlugin.NetworkUiHost.PlayablePoseClip(poseClip))
                {
                    // Keep a valid current action on a bad sample; after a swap choose only
                    // a validated idle from the new library, never the old library's default ID.
                    poseClip = localFallback || anim.CurrentClip == null ? NamedPoseClip(clips, "idle") : null;
                    if (poseClip == null && localFallback && p.presOverrideAnimKind == EtgMultiplayerPlugin.NetworkUiHost.OverrideAnimNone
                        && (uint)anim.DefaultClipId < (uint)clips.Length && EtgMultiplayerPlugin.NetworkUiHost.PlayablePoseClip(clips[anim.DefaultClipId]))
                        poseClip = clips[anim.DefaultClipId];
                    localFallback = true;
                }
                bool clipChanged = poseClip != null && anim.CurrentClip != poseClip;
                // 用户 2026-09-23 现场（"自从开始 3 非主机不同延迟测试，角色就一直闪烁"）：
                // 旧代码把"相位漂移 > 2 帧"和"换 clip"一样处理 —— 都 `anim.Play(clip, startTime)`，
                // 而 `Play` 会**重启整条 clip**。带抖动（12/30/62ms）时收到的 `clipFrame` 来回摆，
                // 每一摆就重启一次 ⇒ 播放头反复跳 = 肉眼看到的"角色闪烁"（等延迟时漂移稳定，所以不闪）。
                // 现在：换 clip 才 `Play`（必须重启）；同一条 clip 内的相位漂移只**挪播放头**
                // （原生 `SetFrame(frame, triggerEvent:false)`），并且**限流**（0.2s 最多一次），
                // 抖动再快也不会把动画打成频闪。
                int frameDrift = (!localFallback && !clipChanged && poseClip != null)
                    ? Mathf.Abs(EnemyChildPlayback.ReadFrame(anim) - (int)p.presFrame) : 0;
                // 对照计数：**旧逻辑**（阈值 2 帧、`Play` 重启）会触发多少次 —— 用来量化
                // "抖动把动画打成频闪"这件事，而不是只给一句结论。
                if (frameDrift > 2) ghostFrameWouldRestart++;
                bool drifted = !clipChanged && poseClip != null && frameDrift > 3;
                if (clipChanged)
                {
                    tk2dSpriteAnimationClip c = poseClip;
                    float startTime = (!localFallback && c.fps > 0f && p.presFrame > 0)
                        ? Mathf.Min(p.presFrame / c.fps, (c.frames.Length - 0.01f) / c.fps)
                        : 0.001f; // non-zero forces the time warp even on frame 0
                    anim.Play(c, startTime, 0f);
                }
                else if (drifted && Time.unscaledTime - p.ghostFrameNudgeAt >= GhostFrameNudgeSeconds)
                {
                    p.ghostFrameNudgeAt = Time.unscaledTime;
                    ghostFrameNudges++;
                    EnemyChildPlayback.Seek(anim, Mathf.Clamp((int)p.presFrame, 0, poseClip.frames.Length - 1), true);
                }
                tk2dBaseSprite bodySpr = ghostBody.animatorSprite;
                if (bodySpr != null)
                {
                    // R10.3 (protocol 46): 射手身上那份覆盖色（燃烧等效果的颜色）落到同一具身体的材质上——
                    // 原生写的就是这个属性（GameActor.RegisterOverrideColor → renderer.material.SetColor），
                    // 双方都不带效果时它是 (1,1,1,0)，所以两端在**任何状态**下读到的都是同一个值。
                    ApplyRemoteOverrideColor(host, p, bodySpr);
                    // replicate the game's turn-around anchor compensation: the
                    // remote sprite localPos.x rides along with the flip
                    Vector3 lp = bodySpr.transform.localPosition;
                    lp.x = p.presSprX;
                    bodySpr.transform.localPosition = lp;
                    bodySpr.FlipX = p.presFlip;
                }
            }
            catch (Exception) { }
        }

        internal long remoteOverrideColorApplied, remoteOverrideColorMissing, remoteOverrideColorChanges;
        internal long remoteFlatColorApplied, remoteFlatColorMissing, remoteFlatColorChanges;
        // 幽灵动画相位纠正的**限流**与计数（见 `DriveGhostAnimation`）：抖动下"漂移就重启 clip"
        // 会把动画打成频闪，改成"只挪播放头 + 每个幽灵 0.2s 最多一次"。计数写进 `pres=` 诊断行，用来证明
        // 修复前后纠正次数的量级变化。
        internal const float GhostFrameNudgeSeconds = 0.2f;
        internal long ghostFrameNudges, ghostFrameWouldRestart;

        // R10.3 (protocol 46): put the two colours the shooter's own body is carrying onto the body this
        // process draws for it.  The native player body has `usesOverrideMaterial` set before those
        // writes (GameActor.OnOverrideColorsChanged / PlayerController.ChangeFlatColorOverride both do
        // it), so the same flag is set here: without it tk2d re-assigns the collection's shared material
        // on the next sprite change and the colour is silently lost.
        internal void ApplyRemoteOverrideColor(EtgMultiplayerPlugin.NetworkUiHost host, global::EtgMultiplayer.EtgMultiplayerPlugin.Peer p, tk2dBaseSprite body)
        {
            if (body == null || body.renderer == null) return;
            try
            {
                body.usesOverrideMaterial = true;
                Material material = body.renderer.material;
                RemotePresentation presentation = host.PresentationFor(p.assignedSlot);
                bool downed = host.IsDowned(p.assignedSlot);
                if (presentation.ghostMaterial != null && (!downed || presentation.ghostMaterial != material))
                    RestoreRemoteGhostFormMaterial(presentation);
                if (downed && presentation.ghostMaterial == null && material != null
                    && material.HasProperty(EtgMultiplayerPlugin.NetworkUiHost.RemoteSpecialFlagsId))
                {
                    Vector4 flags = material.GetVector(EtgMultiplayerPlugin.NetworkUiHost.RemoteSpecialFlagsId);
                    presentation.ghostMaterial = material;
                    presentation.ghostShaderFlag = flags.x;
                    flags.x = 1f;
                    material.SetVector(EtgMultiplayerPlugin.NetworkUiHost.RemoteSpecialFlagsId, flags);
                }
                if (material == null || !material.HasProperty(EtgMultiplayerPlugin.NetworkUiHost.RemoteOverrideColorId))
                {
                    remoteOverrideColorMissing++;
                }
                else
                {
                    bool hurtFlashing = !downed && Time.unscaledTime < presentation.hurtFlashUntil;
                    Color want = downed ? Color.clear
                        : hurtFlashing ? new Color(1f, 1f, 1f, 0.85f)
                        : p.hasRemoteOverrideColor ? p.remoteOverrideColor : new Color(1f, 1f, 1f, 0f);
                    if (material.GetColor(EtgMultiplayerPlugin.NetworkUiHost.RemoteOverrideColorId) != want) material.SetColor(EtgMultiplayerPlugin.NetworkUiHost.RemoteOverrideColorId, want);
                    remoteOverrideColorApplied++;
                    p.remoteOverrideColorShown = true;
                    if (p.remoteOverrideColorShownValue != want)
                    {
                        p.remoteOverrideColorShownValue = want;
                        remoteOverrideColorChanges++;
                    }
                }
                if (material == null || !material.HasProperty(EtgMultiplayerPlugin.NetworkUiHost.RemoteFlatColorId))
                {
                    remoteFlatColorMissing++;
                    return;
                }
                Color wantFlat = downed ? EtgMultiplayerPlugin.NetworkUiHost.GhostFormColor
                    : p.hasRemoteFlatColor ? p.remoteFlatColor : new Color(0f, 0f, 0f, 0f);
                if (material.GetColor(EtgMultiplayerPlugin.NetworkUiHost.RemoteFlatColorId) != wantFlat) material.SetColor(EtgMultiplayerPlugin.NetworkUiHost.RemoteFlatColorId, wantFlat);
                remoteFlatColorApplied++;
                p.remoteFlatColorShown = true;
                if (p.remoteFlatColorShownValue != wantFlat)
                {
                    p.remoteFlatColorShownValue = wantFlat;
                    remoteFlatColorChanges++;
                }
            }
            catch (Exception) { remoteOverrideColorMissing++; }
        }

        internal static void RestoreRemoteGhostFormMaterial(RemotePresentation presentation)
        {
            Vector4 flags = presentation.ghostMaterial.GetVector(EtgMultiplayerPlugin.NetworkUiHost.RemoteSpecialFlagsId);
            flags.x = presentation.ghostShaderFlag;
            presentation.ghostMaterial.SetVector(EtgMultiplayerPlugin.NetworkUiHost.RemoteSpecialFlagsId, flags);
            presentation.ghostMaterial = null;
        }

        // R8.6 "非默认皮肤": swap the ghost's animation library to the character's alternate costume
        // when the shooter says it is wearing it, and back when it is not.  The library comes from
        // this process's own prefab, so the atlas is the one this build ships; a character with no
        // alternate costume is counted instead of silently drawn in the wrong one.
        internal static tk2dSpriteAnimator PrefabBodyAnimator(GameObject prefab)
        {
            tk2dSpriteAnimator[] animators = prefab.GetComponentsInChildren<tk2dSpriteAnimator>(true);
            for (int i = 0; i < animators.Length; i++)
                if (animators[i].gameObject.name == "PlayerSprite") return animators[i];
            int best = 0;
            tk2dSpriteAnimator bestAnimator = null;
            for (int i = 0; i < animators.Length; i++)
            {
                int n = (animators[i].Library != null && animators[i].Library.clips != null)
                    ? animators[i].Library.clips.Length : 0;
                if (n > best) { best = n; bestAnimator = animators[i]; }
            }
            return bestAnimator;
        }

        internal bool ApplyRemoteCostume(EtgMultiplayerPlugin.NetworkUiHost host, global::EtgMultiplayer.EtgMultiplayerPlugin.Peer p, tk2dSpriteAnimator anim)
        {
            // Buffered and latest poses both keep the last valid animation on an unconfirmed library.
            if (p.presOverrideAnimKind == PlayoutFrame.UnknownOverrideAnimKind) return false;
            global::EtgMultiplayer.EtgMultiplayerPlugin.GhostCostume costume;
            if (!host.ghostCostumes.TryGetValue(p.assignedSlot, out costume)) return false;
            bool alternate = (p.presClipFlags & EtgMultiplayerPlugin.NetworkUiHost.FlagAltCostume) != 0;
            byte overrideKind = p.presOverrideAnimKind;
            tk2dSpriteAnimation target = overrideKind != EtgMultiplayerPlugin.NetworkUiHost.OverrideAnimNone
                ? EtgMultiplayerPlugin.NetworkUiHost.ResolveOverrideAnimationLibrary(overrideKind)
                : (alternate ? costume.altLibrary : costume.baseLibrary);
            return NetworkPresentationUi.InstallCostume(anim, target, overrideKind, alternate,
                ref costume.overrideApplied, ref costume.altApplied, ref costumeMissing, ref costumeSwaps);
        }

        internal void ClearGhosts(EtgMultiplayerPlugin.NetworkUiHost host)
        {
            host.RestoreLocalOutline();
            DrawSmoothing.ClearAll();
            host.ClearShadowPlayers();
            host.ClearGhostShots();
            foreach (KeyValuePair<int, GameObject> kv in host.ghosts)
            {
                // The outline is released while the body it belongs to still exists.
                host.ReleasePresentation(PeerSlotForKey(host, kv.Key));
                if (kv.Value != null) UnityEngine.Object.Destroy(kv.Value);
            }
            host.ghosts.Clear();
            host.ghostIdentity.Clear();
            host.ghostShips.Clear();
            if (host.shipPalettes.Count > 0)
                host.LogBoth("SHIP-CLEAR slots=" + host.shipPalettes.Count + " pastScene=" + (host.pastSceneActive ? 1 : 0));
            host.shipPalettes.Clear();
            host.shipShaders.Clear();
            host.ghostBodies.Clear();
            host.ghostCostumes.Clear();
            host.DisposeAllRemoteGunVisuals("ghosts cleared");
            host.ReleaseMinimapMarkers();
            host.ClearGhostMinimapIcons();
            host.ClearGhostCorpses();
            if (host.remotePresentations.Count > 0)
            {
                foreach (int slot in new List<int>(host.remotePresentations.Keys))
                    host.ReleasePresentation(slot);
            }
            host.remotePresentations.Clear();
            host.lastFlashDamage.Clear();
            host.peerFloorMismatchSince.Clear();
            host.metalSkinOriginalShader.Clear();
            host.metalSkinLast.Clear();
            // #643：围巾的表现副本与逐槽位 seq 记忆随身体一起退役。
            host.ReleaseAllScarfMesh();
            host.ClearPlayerCheeseGhosts();
            host.ClearPlayerCardboardGhosts();
        }

        internal void EnforceWindowArrangement(EtgMultiplayerPlugin.NetworkUiHost host)
        {
            if (!host.wantWindow) return;
            float t = Time.realtimeSinceStartup;
            if (t > EtgMultiplayerPlugin.NetworkUiHost.WindowForceSeconds && (!host.wantWindowPosition || host.windowPlacedLogged)) return;

            try
            {
                EnsureResolution(host.winW, host.winH);
                if (host.wantWindowPosition && (Time.frameCount & 15) == 0)
                {
                    if (TryPlace(EtgMultiplayerPlugin.NetworkUiHost.HWND_BOTTOM, host.winX, host.winY))
                    {
                        if (!host.windowPlacedLogged)
                        {
                            host.windowPlacedLogged = true;
                            host.LogBoth("window placed at " + host.winX + "," + host.winY + " size " + host.winW + "x" + host.winH
                                + " (kept behind other windows)");
                        }
                    }
                    else if (!host.windowPlaceFailLogged)
                    {
                        host.windowPlaceFailLogged = true;
                        host.Log.LogWarning("window arrangement: no top-level window found for this process");
                    }
                }
            }
            catch (Exception) { }
        }

        internal bool TryConsumeNetworkPanelEscape(EtgMultiplayerPlugin.NetworkUiHost host)
        {
            if (host.lobbyPanelInput.WasEscapeConsumed(Time.frameCount)) return true;
            if (!host.panelOpen || host.nativeRebindTarget >= 0) return false;
            bool escPressed = Input.GetKeyDown(KeyCode.Escape)
                || (BraveInput.PlayerlessInstance != null
                    && BraveInput.PlayerlessInstance.ActiveActions != null
                    && BraveInput.PlayerlessInstance.ActiveActions.CancelAction.WasPressed);
            if (!escPressed) return false;
            host.coopRecoveryInteraction.CloseNetworkPanel();
            host.lobbyPanelInput.ConsumeEscape(Time.frameCount);
            host.SyncNetworkPanelInputLock();
            host.LogBoth("network panel closed by escape");
            return true;
        }

        internal bool panelDiagnosticsOpen;

        internal static bool PanelToggle(bool selected, string label)
        {
            return GUILayout.Toggle(selected, (selected ? "[x] " : "[ ] ") + label);
        }

        private EtgMultiplayerPlugin.KickTarget pendingKick;

        internal void CancelMemberKick() { pendingKick = default(EtgMultiplayerPlugin.KickTarget); }

        private void DrawMemberActions(EtgMultiplayerPlugin.NetworkUiHost host)
        {
            bool selected = false;
            for (int slot = 1; slot <= EtgMultiplayerPlugin.MaxPeers; slot++)
            {
                EtgMultiplayerPlugin.KickTarget target = host.KickCandidate(slot);
                if (target.Slot == 0) continue;
                bool confirm = target.Matches(pendingKick);
                GUILayout.BeginHorizontal();
                string label = "P" + (slot + 1) + "  " + target.Name;
                if (confirm)
                {
                    selected = true;
                    GUILayout.Label(EtgMultiplayerPlugin.NetworkUiHost.MenuText("Kick ", "踢出 ") + label + "?");
                    if (GUILayout.Button(EtgMultiplayerPlugin.NetworkUiHost.MenuText("Confirm", "确认踢出"),
                        UiTheme.PanelDangerButton ?? GUI.skin.button, GUILayout.Width(84), GUILayout.Height(26)))
                    {
                        host.KickMember(pendingKick);
                        pendingKick = default(EtgMultiplayerPlugin.KickTarget);
                    }
                    if (GUILayout.Button(EtgMultiplayerPlugin.NetworkUiHost.MenuText("Cancel", "取消"), GUILayout.Width(70), GUILayout.Height(26)))
                        pendingKick = default(EtgMultiplayerPlugin.KickTarget);
                }
                else
                {
                    GUILayout.Label(label);
                    if (GUILayout.Button(EtgMultiplayerPlugin.NetworkUiHost.MenuText("Kick", "踢出"),
                        UiTheme.PanelDangerButton ?? GUI.skin.button, GUILayout.Width(70), GUILayout.Height(26)))
                    {
                        pendingKick = target;
                        selected = true;
                    }
                }
                GUILayout.EndHorizontal();
            }
            if (!selected) pendingKick = default(EtgMultiplayerPlugin.KickTarget);
        }

        internal void DrawPanel(EtgMultiplayerPlugin.NetworkUiHost host, int id)
        {
            GUILayout.BeginVertical();
            host.networkPanelScroll = GUILayout.BeginScrollView(host.networkPanelScroll,
                GUILayout.Height(Mathf.Max(120f, Mathf.Min(458f, Screen.height - 66f))));
            // ---- session header ----
            bool isClient = host.HasManualPeer;
            string role = isClient ? EtgMultiplayerPlugin.NetworkUiHost.MenuText("Client", "客户端") : EtgMultiplayerPlugin.NetworkUiHost.MenuText("Host", "主机");
            string stateText;
            switch (host.link)
            {
                case LinkState.Listening:
                    stateText = host.hosting ? EtgMultiplayerPlugin.NetworkUiHost.MenuText("Hosting, waiting for players", "会话已开启,等待玩家")
                        : EtgMultiplayerPlugin.NetworkUiHost.MenuText("Listening 0.0.0.0:", "监听 0.0.0.0:") + host.boundPort;
                    break;
                case LinkState.Connecting: stateText = EtgMultiplayerPlugin.NetworkUiHost.MenuText("Waiting for host...", "等待主机开启..."); break;
                case LinkState.Connected: stateText = EtgMultiplayerPlugin.NetworkUiHost.MenuText("Session active", "会话进行中"); break;
                default: stateText = host.listenFailed ? EtgMultiplayerPlugin.NetworkUiHost.MenuText("Port unavailable", "端口不可用") : EtgMultiplayerPlugin.NetworkUiHost.MenuText("Idle", "空闲"); break;
            }
            int playerCount = (host.IsClient ? host.remotePlayers.Count : host.CountAssigned()) + 1;
            GUILayout.Label(EtgMultiplayerPlugin.NetworkUiHost.MenuText("Role: ", "角色: ") + role
                + EtgMultiplayerPlugin.NetworkUiHost.MenuText("   Slot: ", "   槽位: ") + host.mySlot
                + EtgMultiplayerPlugin.NetworkUiHost.MenuText("   Players: ", "   人数: ") + playerCount + "/4");
            GUILayout.Label(EtgMultiplayerPlugin.NetworkUiHost.MenuText("State: ", "状态: ") + stateText);
            // R13.2：房间/邀请的状态与入口也要在面板里看得见——房主进了前厅之后，
            // 原生菜单已经不在屏幕上了，面板是他确认"房间里现在有谁"的地方。
            if (host.SteamHasLobby)
            {
                GUILayout.Label(EtgMultiplayerPlugin.NetworkUiHost.MenuText("Steam Room: ", "Steam 房间: ") + host.SteamRoomSummary());
                string roster = host.hosting ? null : host.SteamRosterText();
                if (!string.IsNullOrEmpty(roster)) GUILayout.Label(roster);
                if (GUILayout.Button(EtgMultiplayerPlugin.NetworkUiHost.MenuText("Invite Steam Friends (", "邀请 Steam 好友 (") + host.InviteKey + ")", GUILayout.Height(26)))
                {
                    host.SteamInviteFromGame();
                }
            }
            if (!string.IsNullOrEmpty(host.linkError)) GUILayout.Label(EtgMultiplayerPlugin.NetworkUiHost.MenuText("Error: ", "错误: ") + host.linkError);
            if ((host.hosting || host.IsClient) && !host.sessionStarted && host.LocalFoyerReady())
            {
                bool ownReady = (host.lobbyReady & (1 << (host.IsClient ? host.mySlot : 0))) != 0;
                GUILayout.Label(ownReady
                    ? EtgMultiplayerPlugin.NetworkUiHost.MenuText("Assembled at the start gate", "已在出发入口集结")
                    : EtgMultiplayerPlugin.NetworkUiHost.MenuText("Move to the start gate to ready up", "请到出发入口集结"));
                if (host.IsClient && host.lobbyStage != 0)
                {
                    GUI.enabled = !host.lobbyReadyPending && host.lobbyEpoch != 0
                        && (ownReady || host.LobbyCharactersKnown())
                        && (!host.IsClient || host.mySlot > 0);
                    if (GUILayout.Button(host.lobbyReadyPending
                        ? EtgMultiplayerPlugin.NetworkUiHost.MenuText("Confirming cancel...", "正在确认取消...")
                        : EtgMultiplayerPlugin.NetworkUiHost.MenuText("Cancel Launch", "取消本次出发"),
                        GUILayout.Height(26)))
                        host.SetOwnLobbyReady(false);
                    GUI.enabled = true;
                }
            }

            // ---- host controls ----
            if (!isClient)
            {
                GUILayout.Space(4);
                if (!host.hosting)
                {
                    if (GUILayout.Button(EtgMultiplayerPlugin.NetworkUiHost.MenuText("Start Host (Wait for Players)", "开启主机 (等待玩家加入)"), GUILayout.Height(30)))
                    {
                        host.BeginUnifiedHostSession("imgui-unified");
                    }
                }
                else
                {
                    DrawMemberActions(host);
                    if (GUILayout.Button(EtgMultiplayerPlugin.NetworkUiHost.MenuText("Stop Host (Disconnect All)", "停止主机 (踢出所有玩家)"),
                            UiTheme.PanelDangerButton ?? GUI.skin.button, GUILayout.Height(30)))
                    {
                        host.LeaveNetworkSession("panel-stop", true);
                        host.LogBoth("Host session STOPPED; peers notified and local session retired.");
                    }

                    GUILayout.Space(4);
                    if (!host.sessionStarted)
                    {
                        GUI.enabled = host.lobbyStage != 0 || FoyerLobbyRules.CanStart(host.hosting && !host.IsClient,
                            host.sessionStarted, host.LocalFoyerReady()
                                && host.LobbyAdmissionsClear() && host.LobbyCharactersKnown()
                                && (host.lobbyFoyerMask & host.lobbyMembers) == host.lobbyMembers && !host.lobbyReturning,
                            host.lobbyStage, host.lobbyMembers, host.lobbyReady);
                        if (GUILayout.Button(host.lobbyStage != 0
                            ? EtgMultiplayerPlugin.NetworkUiHost.MenuText("Cancel Launch", "取消出发")
                            : EtgMultiplayerPlugin.NetworkUiHost.MenuText("Launch When All Ready", "全员集结后出发"), GUILayout.Height(30)))
                        {
                            if (host.lobbyStage != 0) host.CancelLobbyStart(); else host.OnSessionStartPressed();
                        }
                        GUI.enabled = true;
                        if (!Foyer.DoMainMenu && host.LocalFoyerReady() && !host.lobbyReturning && !host.hostContinuationPending
                            && GUILayout.Button(EtgMultiplayerPlugin.NetworkUiHost.MenuText("Return to team to edit rules", "返回组队修改"), GUILayout.Height(30)))
                            host.ReturnTeamToLobbyForRuleEdit();
                        GUILayout.Label(EtgMultiplayerPlugin.NetworkUiHost.MenuText(
                            "Host and teammates must gather at the start gate; host confirms departure.",
                            "房主与队员须到出发入口集结；出发由房主统一裁决。"));
                    }
                    else
                    {
                        GUILayout.Label(EtgMultiplayerPlugin.NetworkUiHost.MenuText("Current Floor: ", "当前楼层: ") + (host.HasManualPeer ? host.myFloor : host.hostFloorCounter));
                        if (host.HostResumeRosterPending) host.DrawDepartedSeatReleaseControls();
                    }
                }
            }

            if (panelDiagnosticsOpen || (!host.hosting && (!isClient || host.link != LinkState.Connected)))
            {
                GUILayout.Space(6);
                GUILayout.Label(EtgMultiplayerPlugin.NetworkUiHost.MenuText("Host IP or hostname[:port]", "主机 IP 或域名[:端口]"));
                host.lobbyPanelInput.SetAddress(GUILayout.TextField(host.ipField, LobbyPanelInputSessionCore.PanelAddressLimit));
                if (GUILayout.Button(host.ResolvingHost ? EtgMultiplayerPlugin.NetworkUiHost.MenuText("Resolving...", "正在解析…")
                    : EtgMultiplayerPlugin.NetworkUiHost.MenuText("Connect", "连接")) && !host.listenFailed && !host.ResolvingHost)
                    host.JoinDirect(host.ipField);
            }

            GUILayout.Space(6);
            bool dropInfoOn = host.DropInfoEnabled;
            bool nextDropInfoOn = PanelToggle(dropInfoOn,
                EtgMultiplayerPlugin.NetworkUiHost.MenuText("Left Info Panel (" + host.DropInfoToggleKey + ")", "左侧图鉴面板 (" + host.DropInfoToggleKey + ")"));
            if (nextDropInfoOn != dropInfoOn) host.SetDropInfoPanelEnabled(nextDropInfoOn);
            bool self = PanelToggle(host.HighlightSelf, EtgMultiplayerPlugin.NetworkUiHost.MenuText("Local Player Highlight", "角色高亮（自己）"));
            bool team = PanelToggle(host.HighlightTeammates, EtgMultiplayerPlugin.NetworkUiHost.MenuText("Teammate Highlight", "队友高亮"));
            host.SetPlayerHighlights(self, team);
            if (GUILayout.Button(panelDiagnosticsOpen
                ? EtgMultiplayerPlugin.NetworkUiHost.MenuText("[-] Diagnostics", "[-] 收起诊断")
                : EtgMultiplayerPlugin.NetworkUiHost.MenuText("[+] Diagnostics", "[+] 展开诊断"), GUILayout.Height(26)))
                panelDiagnosticsOpen = !panelDiagnosticsOpen;
            if (panelDiagnosticsOpen)
            {
                if (host.DebugModeEnabled)
                {
                    bool godMode = PanelToggle(host.DebugGodModeSelected, EtgMultiplayerPlugin.NetworkUiHost.MenuText("God Mode", "角色无敌"));
                    if (godMode != host.DebugGodModeSelected) host.SetDebugGodMode(godMode);
                }
                GUILayout.Space(6);
                GUILayout.Label(EtgMultiplayerPlugin.NetworkUiHost.MenuText("Players", "玩家信息"), UiTheme.PanelHeader ?? GUI.skin.label);
                Vector3 lp;
                string localDesc = host.TryGetLocalPlayerPosition(out lp)
                    ? EtgMultiplayerPlugin.NetworkUiHost.MenuText("In-game (", "游戏中 (") + lp.x.ToString("F1") + ", " + lp.y.ToString("F1") + ")"
                    : EtgMultiplayerPlugin.NetworkUiHost.MenuText("Foyer / Menu", "大厅/主菜单");
                GUILayout.Label("slot" + host.mySlot + "  " + EtgMultiplayerPlugin.NetworkUiHost.MenuText("Local (", "本机 (") + role + ")  " + localDesc);

                if (host.remotePlayers.Count == 0)
                {
                    GUILayout.Label(isClient
                        ? EtgMultiplayerPlugin.NetworkUiHost.MenuText("(No host data received yet)", "(尚未收到主机数据)")
                        : EtgMultiplayerPlugin.NetworkUiHost.MenuText("(No players connected yet)", "(尚无玩家 ping 本机)"));
                }
                foreach (KeyValuePair<int, global::EtgMultiplayer.EtgMultiplayerPlugin.Peer> kv in host.remotePlayers)
                {
                    global::EtgMultiplayer.EtgMultiplayerPlugin.Peer p = kv.Value;
                    string posText = p.hasPos ? "(" + p.lastPos.x.ToString("F1") + ", " + p.lastPos.y.ToString("F1") + ")"
                        : EtgMultiplayerPlugin.NetworkUiHost.MenuText("Foyer", "大厅");
                    string slotText = "slot" + kv.Key;
                    string fresh = p.lastRx < 3f ? "" : EtgMultiplayerPlugin.NetworkUiHost.MenuText(" [Stale ", " [丢线") + p.lastRx.ToString("F0") + "s]";
                    GUILayout.Label(slotText + "  " + (host.IsClient ? EtgMultiplayerPlugin.NetworkUiHost.MenuText("via Host", "经主机") : p.handle.ToString()) + "  " + posText + fresh);
                }
                GUILayout.BeginHorizontal();
                if (GUILayout.Button(EtgMultiplayerPlugin.NetworkUiHost.MenuText("Clear Session", "清空会话"),
                    UiTheme.PanelDangerButton ?? GUI.skin.button))
                {
                    host.ClearSessionFromMenu();
                    host.LogBoth("Peer table cleared.");
                }
                if (GUILayout.Button(EtgMultiplayerPlugin.NetworkUiHost.MenuText("Loopback Test", "自测回环")) && !host.listenFailed)
                {
                    byte[] probe = EtgMultiplayerPlugin.NetworkUiHost.BuildPlayerStatePacket(9, new Vector3(111f, 222f, 333f), 0, 0, 0, 128, 0, 1,
                        (uint)(Time.unscaledTime * 1000f));
                    // 自测回环是 UDP 专属诊断：它需要 socket 自己的 endpoint，Steam 会话里没有这种地址。
                    if (host.udpTransport != null)
                        host.SendTo(host.WrapPosePacket(probe, 1),
                            host.udpTransport.HandleFor(new IPEndPoint(IPAddress.Loopback, host.boundPort)));
                }
                GUILayout.EndHorizontal();
                GUILayout.Space(4);
                GUILayout.Label(EtgMultiplayerPlugin.NetworkUiHost.MenuText(
                    "Host must allow UDP " + host.boundPort + " (clients need no port forwarding). Press " + host.PanelKey + " to toggle panel.",
                    "主机需放行 UDP " + host.boundPort + "(玩家无需公网)。按 " + host.PanelKey + " 开关面板。"));
            }
            GUILayout.EndScrollView();
            GUILayout.EndVertical();
            GUI.DragWindow();
        }

        internal interface IWindow
        {
            void EnsureResolution(int width, int height);
            IntPtr Find();
            bool Visible(IntPtr handle);
            void Place(IntPtr handle, IntPtr after, int x, int y, uint flags);
        }
        private readonly IWindow window;
        internal NetworkPresentationUi() : this(new NativeWindow()) { }
        internal NetworkPresentationUi(IWindow window) { this.window = window; }
        internal void EnsureResolution(int width, int height) { window.EnsureResolution(width, height); }
        private const uint SWP_NOSIZE = 0x1, SWP_NOACTIVATE = 0x10, SWP_SHOWWINDOW = 0x40;

        internal bool TryPlace(IntPtr after, int x, int y)
        {
            IntPtr handle = window.Find();
            if (handle == IntPtr.Zero) return false;
            uint flags = SWP_NOSIZE | SWP_NOACTIVATE;
            if (!window.Visible(handle)) flags |= SWP_SHOWWINDOW;
            window.Place(handle, after, x, y, flags);
            return true;
        }

        internal static void SyncInput(PlayerController want, ref PlayerController panelInputLockedPlayer, string NetworkPanelInputSource)
        {
            if (panelInputLockedPlayer != null && panelInputLockedPlayer != want)
            {
                ReleaseInput(ref panelInputLockedPlayer, NetworkPanelInputSource);
            }
            if (want != null && panelInputLockedPlayer != want)
            {
                want.SetInputOverride(NetworkPanelInputSource);
                panelInputLockedPlayer = want;
            }
        }

        internal static bool TryGetBraveInput(int playerIdx, out BraveInput input)
        {
            if (playerIdx < 0 || !BraveInput.HasInstanceForPlayer(playerIdx))
            {
                input = null;
                return false;
            }
            input = BraveInput.GetInstanceForPlayer(playerIdx);
            return input != null;
        }

        internal static bool TryGetBraveInput(PlayerController player, out BraveInput input)
        {
            if (player == null)
            {
                input = null;
                return false;
            }
            return TryGetBraveInput(player.PlayerIDX, out input);
        }

        internal static void ReleaseInput(ref PlayerController panelInputLockedPlayer, string NetworkPanelInputSource)
        {
            PlayerController locked = panelInputLockedPlayer;
            panelInputLockedPlayer = null;
            if (locked != null)
            {
                BraveInput input;
                if (TryGetBraveInput(locked, out input)) input.Flush();
                locked.ClearInputOverride(NetworkPanelInputSource);
            }
        }

        private sealed class NativeWindow : IWindow
        {
            // Native window placement. The callback and its scratch buffer belong to this plugin instance.
            [DllImport("user32.dll")]
            private static extern bool SetWindowPos(IntPtr hWnd, IntPtr after, int x, int y, int cx, int cy, uint flags);

            private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);
            [DllImport("user32.dll")]
            private static extern bool EnumWindows(EnumWindowsProc callback, IntPtr lParam);
            [DllImport("user32.dll")]
            private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);
            [DllImport("user32.dll")]
            private static extern bool IsWindowVisible(IntPtr hWnd);
            [DllImport("user32.dll")]
            private static extern int GetWindowTextLength(IntPtr hWnd);
            [DllImport("user32.dll", CharSet = CharSet.Unicode)]
            private static extern int GetClassName(IntPtr hWnd, System.Text.StringBuilder text, int maxCount);

            // Mono's Process.MainWindowHandle stays IntPtr.Zero in this player
            // build (measured: -etgm-pos never moved a window), so the top-level
            // game window owned by this process is located directly.  Prefer
            // UnityWndClass (even while still hidden under -WindowStyle Hidden) so
            // auxiliary titled/overlay windows cannot hijack placement or show.
            // The delegate and buffer are cached in fields so EnumWindows is zero-alloc.
            private EnumWindowsProc windowLookupProc;
            private IntPtr windowLookupUnity;
            private IntPtr windowLookupResult;
            private IntPtr windowLookupHiddenFallback;
            private System.Text.StringBuilder windowLookupClassBuf;
            public IntPtr Find()
            {
                windowLookupUnity = IntPtr.Zero;
                windowLookupResult = IntPtr.Zero;
                windowLookupHiddenFallback = IntPtr.Zero;
                if (windowLookupProc == null) windowLookupProc = WindowLookup;
                if (windowLookupClassBuf == null) windowLookupClassBuf = new System.Text.StringBuilder(128);
                EnumWindows(windowLookupProc, (IntPtr)(long)Process.GetCurrentProcess().Id);
                if (windowLookupUnity != IntPtr.Zero) return windowLookupUnity;
                if (windowLookupResult != IntPtr.Zero) return windowLookupResult;
                if (windowLookupHiddenFallback != IntPtr.Zero) return windowLookupHiddenFallback;
                return Process.GetCurrentProcess().MainWindowHandle;
            }

            private bool WindowLookup(IntPtr hWnd, IntPtr lParam)
            {
                uint owner;
                GetWindowThreadProcessId(hWnd, out owner);
                if (owner != (uint)lParam.ToInt64()) return true;
                windowLookupClassBuf.Length = 0;
                int classLen = GetClassName(hWnd, windowLookupClassBuf, windowLookupClassBuf.Capacity);
                if (classLen > 0 && string.Equals(windowLookupClassBuf.ToString(), "UnityWndClass", StringComparison.OrdinalIgnoreCase))
                {
                    windowLookupUnity = hWnd;
                    return false;
                }
                if (GetWindowTextLength(hWnd) == 0) return true;
                if (!IsWindowVisible(hWnd))
                {
                    if (windowLookupHiddenFallback == IntPtr.Zero) windowLookupHiddenFallback = hWnd;
                    return true;
                }
                if (windowLookupResult == IntPtr.Zero) windowLookupResult = hWnd;
                return true;
            }

            public void EnsureResolution(int width, int height)
            {
                if (Screen.fullScreen || Screen.width != width || Screen.height != height)
                    Screen.SetResolution(width, height, false);
            }
            public bool Visible(IntPtr handle) { return IsWindowVisible(handle); }
            public void Place(IntPtr handle, IntPtr after, int x, int y, uint flags)
            { SetWindowPos(handle, after, x, y, 0, 0, flags); }
        }

        internal static bool InstallCostume(tk2dSpriteAnimator anim, tk2dSpriteAnimation target, byte overrideKind, bool alternate,
            ref byte oldKind, ref bool oldAlt, ref long costumeMissing, ref long costumeSwaps)
        {
            if (target == null || target.clips == null || target.clips.Length == 0)
            {
                costumeMissing++;
                return false; // The sample's index cannot address the previous library.
            }
            if (anim.Library == target && oldKind == overrideKind && oldAlt == alternate)
                return true;
            if (anim.Library != target)
            {
                // StopAndResetFrame reads frames[0]; Play(oldName) can select an empty
                // placeholder. Let the same sample choose the new clip once, below.
                anim.Stop();
                anim.ForceClearCurrentClip();
                anim.Library = target;
                costumeSwaps++;
            }
            oldKind = overrideKind;
            oldAlt = alternate;
            return true;
        }
    }
}
#endif
