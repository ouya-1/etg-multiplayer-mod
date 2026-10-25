using System;
using System.Collections.Generic;
using UnityEngine;

namespace EtgMultiplayer
{
    /// <summary>
    /// #80 加特林鸥（Gatling Gull）的客机入场重放。
    ///
    /// 原生 `GatlingGullIntroDoer` **不是** `GenericIntroDoer`：它在
    /// `ConfigureOnPlacement` 里自己挂 `room.Entered += TriggerSequence`
    /// （`decompiled/GatlingGullIntroDoer.cs:68-72`），用 0–14 相位推进整段演出
    /// （同文件 `:338-566`），并且**直接**调 `AkSoundEngine.PostEvent` 播 6 个脚本事件、
    /// 直接落一次落地震动、直接切 Boss 音乐。这些都不经过 `GenericIntroDoer`，也不经过
    /// 动画帧事件表 ⇒ 产品里既有的两条通道都覆盖不到：
    /// 「入场前缀对客机返回 false」（`src/EtgMultiplayerBossAssembly.cs:165-173`）与
    /// 「作者音频只认 AIActor / AudioAnimator / AIBulletBank / GenericIntroDoer 这些挂点」
    /// （`src/EtgMultiplayerAuthoredAudioCapture.cs:939-947`，Gull 的 6 处 PostEvent 没有一处
    /// 落在这些挂点上）。结果是客机进 Boss 房后：没有入场音效、没有落地震动、没有 Boss 音乐。
    ///
    /// 本文件按主机的相位帧（`BossFrame.phase`，即原生 `m_currentPhase` 原值）驱动重放，
    /// 不新增网络包、不新增字段位；相位就是主机原生演出的权威进度。
    ///
    /// 逐相位对应（行号均为 `decompiled/GatlingGullIntroDoer.cs`）：
    /// - 相位 2  `Play_ANM_Gull_Shadow_01`                    :449
    /// - 相位 4  `Play_ANM_Gull_Intro_01` + 动画 `fly`       :461-464
    /// - 相位 5  `Play_ANM_Gull_Lift_01` + 动画 `pick_up`    :472-475
    /// - 相位 6  动画 `fly_pick_up`                           :482
    /// - 相位 7  动画 `land_feathered` 后立刻 `Stop()`        :494-495
    /// - 相位 8  `Play_ANM_Gull_Descend_01` + 0.8s 后 `land_feathered`
    ///           （`:502` `DelayedTriggerAnimation(gullAnimator, "land_feathered", 0.8f)`）
    /// - 相位 9  `m_camera.DoScreenShake(landingShakeSettings, null)`  :510
    /// - 相位 10 `Play_ANM_Gull_Flex_01` + 动画 `awaken_feathered`   :516-517
    /// - 相位 11 动画 `awaken_plucked`                        :536（羽毛爆发 / 碎屑 / 羽毛震动
    ///           已由 `ReplayGullFeatherBurst` 负责，见 `src/EtgMultiplayerBosses.cs`）
    /// - 相位 12 `Play_UI_boss_intro_01`                      :542
    /// - 相位 13 恢复 animator 自动推进并从手动泵里摘掉          :549-550
    /// - 相位 14 `Destroy(gullAnimator.gameObject)`            :563
    ///
    /// 音乐：原生在 `FrameDelayedTriggerSequence` 一开始就
    /// `SwitchToBossMusic("Play_MUS_Boss_Theme_Gull", …)`（`:215`），死亡链路里
    /// `HealthHaver.EndBossState` 调 `EndBossMusic()`（`decompiled/HealthHaver.cs:1001`）。
    /// 客机两处都没有 ⇒ 进 Boss 房仍播房间音乐、死亡后仍停在 Boss 主题。这里入场首帧起播，
    /// 鸦群退场（`GullOutroReplica` 注册 ⇒ 主机已死、尸体已复制）时收尾。
    ///
    /// 隐藏声音轨（voice）：原生把入场动画放在自己新建的占位对象上
    /// （`:234-241` `new GameObject("gull_placeholder")`、`tk2dSprite.AddComponent`、
    /// `tk2dSpriteAnimator.AddComponent(…, DefaultClipId)`），并在 `InvariantUpdate` 里
    /// **手动**泵它（`:354-357` `m_animators[i].UpdateAnimation(realDeltaTime)`）；相位 4 把
    /// `gullAnimator.enabled = false`（`:463`）之后仍继续手动泵。客机副本虽然有自己的
    /// `spriteAnimator`，但原生入场不跑 ⇒ 没有这条被泵的动画流，动画帧上的
    /// `animationAudioEvents`（`decompiled/AIActor.cs:248`、`:2155-2165`）也永远不触发。
    /// 所以这里用原生同一构造做一个**永不显示**的伴生动画器（renderer 长关，可见形象照旧由
    /// `DrawBossIntroActors` 按帧画），共用同一份 `Library` / `DefaultClipId`，同样手动泵
    /// `UpdateAnimation(dt)`，并把帧事件换成 `AIActor.animationAudioEvents` 查表 —— 与原生
    /// `HandleAnimationEvent`（`:255-265`）逐字同义。
    /// </summary>
    public partial class EtgMultiplayerPlugin
    {
        private const string GullBossMusicEvent = "Play_MUS_Boss_Theme_Gull";
        // 原生 `:502` 的延迟重播时长。
        private const float GullIntroDelayedLandSeconds = 0.8f;
        // 原生整段入场约 13-18 s；超过这个窗口的 voice 一定已经和主机相位脱节，直接收掉。
        private const float GullIntroVoiceMaximumSeconds = 40f;

        private sealed class GullIntroVoice
        {
            public int id;
            public GameObject go;
            public tk2dSpriteAnimator animator;
            public bool pumping;
            public float createdAt;
            public float delayedLandAt = -1f;
            public int phase = -1;
            public int audioPosts;
            public int clipMisses;
        }

        private readonly Dictionary<int, GullIntroVoice> gullIntroVoices = new Dictionary<int, GullIntroVoice>();
        private bool gullBossMusicStarted;
        private float gullBossMusicStartedAt;
        private int gullIntroVoicesCreated;
        private int gullIntroAudioPosts;
        private int gullIntroLandingShakes;
        private int gullIntroMusicStarts;
        private int gullIntroMusicEnds;
        private bool gullIntroErrorLogged;

        private void TrackGullIntroPresentation(BossFrame frame, AIActor actor)
        {
            if (!IsClient || frame == null || actor == null) return;
            // bit3 = 这一帧属于 Gatling Gull（`BroadcastBossState` 同一位也用于相位 12 的肖像判断）。
            if ((frame.flags & 8) == 0) return;
            // #317 changed bit3 from "this frame is Gatling Gull" to "this frame carries replayable
            // intro material": SelectBossIntroMaterial now sets flags=8 for EVERY GenericIntro boss
            // with a sprite (EtgMultiplayerBosses.cs SelectBossIntroMaterial / BroadcastBossState).
            // This consumer kept the old meaning, so any such boss created a Gull intro voice on the
            // client and switched its music to Play_MUS_Boss_Theme_Gull. Measured on the Gunon Past
            // run (R34-R36): host SwitchToBossMusic = Play_MUS_Boss_Theme_Beholster (Gunon's
            // GenericIntroDoer default) while the client logged "GULL INTRO voice created id=3" and
            // played the Gull theme, with no matching EndBossMusic on that end.
            // Gate on the boss's own identity instead of the shared material bit.
            if (!IsGullIntroActor(actor)) return;
            GullIntroVoice voice;
            if (!gullIntroVoices.TryGetValue(frame.id, out voice))
            {
                if ((frame.flags & 1) == 0) return;   // bit0：主机入场仍在进行
                voice = CreateGullIntroVoice(frame.id, actor);
                if (voice == null) return;
            }
            if ((frame.flags & 1) == 0)
            {
                // 主机已过相位 14：原生在这一步销毁占位对象（`:563`），本端照做。
                FinishGullIntroPresentation(frame.id);
                return;
            }
            float now = Time.unscaledTime;
            if (voice.createdAt > 0f && now - voice.createdAt > GullIntroVoiceMaximumSeconds)
            {
                FinishGullIntroPresentation(frame.id);
                return;
            }
            int target = frame.phase;
            if (target < voice.phase)
            {
                // 同一 actor id 上主机重开了一次入场：把本地动画流也拉回起点。
                ResetGullIntroVoice(voice);
            }
            for (int phase = voice.phase + 1; phase <= target; phase++)
                ApplyGullIntroPhase(voice, actor, phase);
            if (target > voice.phase) voice.phase = target;
            // 位置只影响 2D 声源对象，不影响画面（renderer 长关）；可见形象归 `DrawBossIntroActors`，
            // 这里不制造第二条位置权威，只跟着副本身体走。
            if (voice.go != null) voice.go.transform.position = actor.transform.position;
        }

        // Gatling Gull's own EnemyGuid (tests/fixtures/boss-presentation-gull-room/fixture.json).
        // The replica has no GatlingGullIntroDoer of its own on the client, so the authoritative
        // identity is the enemy guid, not a local component lookup and not the shared material bit.
        private const string GullEnemyGuid = "ec6b674e0acd4553b47ee94493d66422";

        private static bool IsGullIntroActor(AIActor actor)
        {
            return actor != null && string.Equals(actor.EnemyGuid, GullEnemyGuid,
                System.StringComparison.OrdinalIgnoreCase);
        }

        private GullIntroVoice CreateGullIntroVoice(int id, AIActor actor)
        {
            try
            {
                tk2dBaseSprite body = actor.sprite;
                tk2dSpriteAnimator source = actor.spriteAnimator;
                if (body == null || body.Collection == null || source == null || source.Library == null)
                {
                    GullIntroLogError("voice skipped id=" + id + " reason=no-sprite-animator");
                    return null;
                }
                // 与原生占位对象同一构造路径（`:234-241`）：同 layer、同 collection/spriteId、
                // 同 library/defaultClipId。
                tk2dSprite sprite = CreateRocketSprite(body, "EtgmGullIntroVoice_" + id);
                if (sprite == null) return null;
                // 原生占位对象创建时 renderer 是关的，相位 4 才点亮（`:247`、`:459`）。
                // 客机可见形象由 `DrawBossIntroActors` 画，所以这条声音轨永远不显示。
                sprite.renderer.enabled = false;
                tk2dSpriteAnimator animator = tk2dSpriteAnimator.AddComponent(
                    sprite.gameObject, source.Library, source.DefaultClipId);
                if (animator == null)
                {
                    UnityEngine.Object.Destroy(sprite.gameObject);
                    return null;
                }
                GullIntroVoice voice = new GullIntroVoice();
                voice.id = id;
                voice.go = sprite.gameObject;
                voice.animator = animator;
                voice.createdAt = Time.unscaledTime;
                // `AudioBaseObject` 保持默认（= 自己的 GameObject），与原生占位对象一致 ⇒
                // 动画帧上的 `eventAudio` 也落在同一种 2D 声源上。
                animator.AnimationEventTriggered += delegate(tk2dSpriteAnimator sender,
                    tk2dSpriteAnimationClip clip, int frameIndex)
                {
                    GullIntroClipEvent(id, actor, clip, frameIndex);
                };
                sprite.transform.position = actor.transform.position;
                gullIntroVoices[id] = voice;
                gullIntroVoicesCreated++;
                LogBoth("GULL INTRO voice created id=" + id
                    + " clip=" + source.DefaultClipId
                    + " total=" + gullIntroVoicesCreated);
                StartGullBossMusic(actor);
                return voice;
            }
            catch (Exception error)
            {
                GullIntroLogError("voice creation failed id=" + id + ": " + error.Message);
                return null;
            }
        }

        private void ResetGullIntroVoice(GullIntroVoice voice)
        {
            if (voice == null) return;
            voice.phase = -1;
            voice.pumping = false;
            voice.delayedLandAt = -1f;
            if (voice.animator == null) return;
            voice.animator.enabled = true;
            voice.animator.Stop();
        }

        private void ApplyGullIntroPhase(GullIntroVoice voice, AIActor actor, int phase)
        {
            if (voice == null) return;
            try
            {
                switch (phase)
                {
                    case 2:
                        // 原生 `:445-446` 在这里才把影子动画器和 gullAnimator 加进 `m_animators`；
                        // 之前只靠 animator 自己的自动推进。
                        voice.pumping = true;
                        PostGullIntroEvent(actor, "Play_ANM_Gull_Shadow_01", phase);
                        break;
                    case 4:
                        // `:463` `gullAnimator.enabled = false`：之后只靠手动泵推进。
                        if (voice.animator != null) voice.animator.enabled = false;
                        PostGullIntroEvent(actor, "Play_ANM_Gull_Intro_01", phase);
                        PlayGullIntroClip(voice, "fly", phase);
                        break;
                    case 5:
                        PostGullIntroEvent(actor, "Play_ANM_Gull_Lift_01", phase);
                        PlayGullIntroClip(voice, "pick_up", phase);
                        break;
                    case 6:
                        PlayGullIntroClip(voice, "fly_pick_up", phase);
                        break;
                    case 7:
                        if (PlayGullIntroClip(voice, "land_feathered", phase) && voice.animator != null)
                            voice.animator.Stop();   // 原生 `:494-495`：播完立刻 Stop
                        break;
                    case 8:
                        PostGullIntroEvent(actor, "Play_ANM_Gull_Descend_01", phase);
                        voice.delayedLandAt = Time.unscaledTime + GullIntroDelayedLandSeconds;
                        break;
                    case 9:
                        ApplyGullLandingShake(voice, actor, phase);
                        break;
                    case 10:
                        PostGullIntroEvent(actor, "Play_ANM_Gull_Flex_01", phase);
                        PlayGullIntroClip(voice, "awaken_feathered", phase);
                        break;
                    case 11:
                        // 羽毛爆发、羽毛碎屑、第二次震动在 `ReplayGullFeatherBurst`（相位 11 触发），
                        // 这里只补它没管的收尾动画。
                        PlayGullIntroClip(voice, "awaken_plucked", phase);
                        break;
                    case 12:
                        PostGullIntroEvent(actor, "Play_UI_boss_intro_01", phase);
                        break;
                    case 13:
                        // 原生 `:549-550`：恢复自动推进，同时把它从手动泵里摘掉（之后不再手动推）。
                        if (voice.animator != null) voice.animator.enabled = true;
                        voice.pumping = false;
                        break;
                }
            }
            catch (Exception error)
            {
                GullIntroLogError("phase " + phase + " failed id=" + voice.id + ": " + error.Message);
            }
        }

        private void PostGullIntroEvent(AIActor actor, string eventName, int phase)
        {
            if (string.IsNullOrEmpty(eventName)) return;
            GameObject source = actor != null ? actor.gameObject : gameObject;
            // 原生这 6 处都是**裸** `AkSoundEngine.PostEvent`（不看 `GameManager.AUDIO_ENABLED`，
            // 也不进作者音频/动画帧事件通道），行号见文件头；这里保持同样的"有就发"。
            AkSoundEngine.PostEvent(eventName, source);
            gullIntroAudioPosts++;
            LogBoth("GULL INTRO script audio event=" + eventName + " phase=" + phase
                + " total=" + gullIntroAudioPosts);
        }

        private bool PlayGullIntroClip(GullIntroVoice voice, string clipName, int phase)
        {
            if (voice == null || voice.animator == null || string.IsNullOrEmpty(clipName)) return false;
            tk2dSpriteAnimationClip clip = voice.animator.GetClipByName(clipName);
            if (clip == null)
            {
                if (voice.clipMisses < 4)
                {
                    voice.clipMisses++;
                    LogBoth("GULL INTRO clip missing clip=" + clipName + " phase=" + phase
                        + " id=" + voice.id);
                }
                return false;
            }
            voice.animator.Play(clip);
            return true;
        }

        private void ApplyGullLandingShake(GullIntroVoice voice, AIActor actor, int phase)
        {
            GatlingGullIntroDoer intro = actor != null ? actor.GetComponent<GatlingGullIntroDoer>() : null;
            if (intro == null || intro.landingShakeSettings == null)
            {
                LogBoth("GULL INTRO landing shake skipped id=" + (voice != null ? voice.id : -1)
                    + " reason=" + (intro == null ? "no-doer" : "no-settings"));
                return;
            }
            GameManager gm = GameManager.Instance;
            if (gm == null || gm.MainCameraController == null) return;
            // 必须传**本端副本自己**的那个实例：`CameraController.DoScreenShake` 会把它当
            // `currentScreenShakeSettings` 存下来（`decompiled/CameraController.cs:740-758`），
            // 夹具按实例比对时只有同端同实例才成立。`ScreenShakeSettings` 是普通
            // `[Serializable]` 类 ⇒ 主机与客机各反序列化一份，跨端只能按值比、端内必须按引用比。
            gm.MainCameraController.DoScreenShake(intro.landingShakeSettings, null);
            gullIntroLandingShakes++;
            LogBoth("GULL INTRO landing shake replayed id=" + voice.id + " phase=" + phase
                + " total=" + gullIntroLandingShakes);
        }

        private void GullIntroClipEvent(int id, AIActor actor, tk2dSpriteAnimationClip clip, int frameIndex)
        {
            try
            {
                GullIntroVoice voice;
                if (!gullIntroVoices.TryGetValue(id, out voice) || voice == null) return;
                if (clip == null || frameIndex < 0 || frameIndex >= clip.frames.Length) return;
                tk2dSpriteAnimationFrame frame = clip.GetFrame(frameIndex);
                if (frame == null || string.IsNullOrEmpty(frame.eventInfo)) return;
                if (actor == null || actor.animationAudioEvents == null) return;
                bool posted = false;
                for (int i = 0; i < actor.animationAudioEvents.Count; i++)
                {
                    ActorAudioEvent entry = actor.animationAudioEvents[i];
                    if (entry == null || string.IsNullOrEmpty(entry.eventName)) continue;
                    if (!string.Equals(entry.eventTag, frame.eventInfo, StringComparison.Ordinal)) continue;
                    if (!GameManager.AUDIO_ENABLED) return;   // 原生 `:2157` 同一开关
                    AkSoundEngine.PostEvent(entry.eventName, actor.gameObject);
                    voice.audioPosts++;
                    gullIntroAudioPosts++;
                    posted = true;
                }
                if (posted)
                    LogBoth("GULL INTRO clip audio tag=" + frame.eventInfo + " id=" + id
                        + " total=" + gullIntroAudioPosts);
            }
            catch (Exception error)
            {
                GullIntroLogError("clip event failed id=" + id + ": " + error.Message);
            }
        }

        private void PumpGullIntroVoices()
        {
            if (gullIntroVoices.Count == 0) return;
            float now = Time.unscaledTime;
            // 客机入场期间本地注册了 0 倍时间缩放（`BraveTime.RegisterTimeScaleMultiplier`），
            // `Time.deltaTime` 会变成 0；原生泵用的是 `realDeltaTime`（`:338`、`:354-357`），
            // 所以这里必须用未缩放增量，否则动画在冻结窗口里根本不走。
            float dt = Time.unscaledDeltaTime;
            foreach (GullIntroVoice voice in gullIntroVoices.Values)
            {
                if (voice == null || voice.animator == null) continue;
                if (voice.delayedLandAt > 0f && now >= voice.delayedLandAt)
                {
                    voice.delayedLandAt = -1f;
                    PlayGullIntroClip(voice, "land_feathered", 8);
                }
                if (!voice.pumping) continue;
                voice.animator.UpdateAnimation(dt);
            }
        }

        private void StartGullBossMusic(AIActor actor)
        {
            if (gullBossMusicStarted) return;
            GameManager gm = GameManager.Instance;
            if (gm == null || gm.DungeonMusicController == null) return;
            gullBossMusicStarted = true;
            gullBossMusicStartedAt = Time.unscaledTime;
            gullIntroMusicStarts++;
            // 原生 `:215`：入场一开始就切 Boss 主题。`SwitchToBossMusic` 先发 `Stop_MUS_All`
            // 再发主题并把 `m_overrideMusic` 置真（`decompiled/DungeonFloorMusicController.cs:173-193`）
            // ⇒ 客机的房间音乐通道之后不会再盖掉它。
            gm.DungeonMusicController.SwitchToBossMusic(GullBossMusicEvent,
                actor != null ? actor.gameObject : gameObject);
            LogBoth("GULL boss music start event=" + GullBossMusicEvent
                + " starts=" + gullIntroMusicStarts);
        }

        private void StopGullBossMusic(string why)
        {
            if (!gullBossMusicStarted) return;
            gullBossMusicStarted = false;
            gullIntroMusicEnds++;
            GameManager gm = GameManager.Instance;
            if (gm != null && gm.DungeonMusicController != null)
            {
                // 与原生死亡链路同一条收尾：`HealthHaver.EndBossState` 调 `EndBossMusic()`
                // （`decompiled/HealthHaver.cs:1001`），它发 `Stop_MUS_Boss_Theme` + 胜利主题
                // （`decompiled/DungeonFloorMusicController.cs:195-201`）。
                gm.DungeonMusicController.EndBossMusic();
            }
            LogBoth("GULL boss music end why=" + why
                + " seconds=" + (Time.unscaledTime - gullBossMusicStartedAt).ToString("0.0")
                + " ends=" + gullIntroMusicEnds);
        }

        private void FinishGullIntroPresentation(int id)
        {
            GullIntroVoice voice;
            if (!gullIntroVoices.TryGetValue(id, out voice)) return;
            gullIntroVoices.Remove(id);
            if (voice == null) return;
            if (voice.animator != null) voice.animator.AnimationEventTriggered = null;
            if (voice.go != null) UnityEngine.Object.Destroy(voice.go);
            LogBoth("GULL INTRO voice finished id=" + id + " phase=" + voice.phase
                + " posts=" + voice.audioPosts);
        }

        private void ClearGullIntroPresentation()
        {
            if (gullIntroVoices.Count > 0)
            {
                List<int> ids = new List<int>(gullIntroVoices.Keys);
                for (int i = 0; i < ids.Count; i++) FinishGullIntroPresentation(ids[i]);
            }
            StopGullBossMusic("clear");
            LogBoth("GULL INTRO summary voices=" + gullIntroVoicesCreated
                + " audio=" + gullIntroAudioPosts
                + " shakes=" + gullIntroLandingShakes
                + " music=" + gullIntroMusicStarts + "/" + gullIntroMusicEnds);
            gullIntroVoicesCreated = 0;
            gullIntroAudioPosts = 0;
            gullIntroLandingShakes = 0;
            gullIntroMusicStarts = 0;
            gullIntroMusicEnds = 0;
            gullIntroErrorLogged = false;
        }

        private void GullIntroLogError(string message)
        {
            if (gullIntroErrorLogged) return;
            gullIntroErrorLogged = true;
            LogBoth("GULL INTRO error: " + message);
        }
    }
}
