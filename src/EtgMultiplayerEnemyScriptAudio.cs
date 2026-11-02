using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    // #372：敌人脚本**直接调用** `AkSoundEngine.PostEvent` 的音效捕获。
    //
    // authored audio 通道原有的四个站点（`AuthoredAudioSite` 1..4）全是**动画事件**入口
    // （`tk2dSpriteAnimator.ProcessEvents` / `WarpClipToLocalTime` / `AIActor.HandleAnimationEvent`
    // / `AudioAnimatorListener.HandleAnimationEvent`）。敌人脚本在自己逻辑里直接调的
    // `PostEvent` 不经过这四个入口，此前客机上完全没有声音。实测的三处真实直调：
    //   * `GripMasterBehavior.Update` :83  `Play_ENM_Grip_Master_Lockon_01`
    //   * `ZeldaChargeBehavior` :367     `Play_ENM_cube_dash_01`
    //   * `ConsumeTargetBehavior` :112   `Play_ENM_Tarnisher_Seeking_01`
    //
    // 用 prefix（不替换原生调用）：这一端必须自己听得到，prefix 只是**额外**登记一条
    // authored audio 事实，客机按既有时间线重放。因此本文件不改变任何调用点的语义。
    //
    // site 沿用 3（`AIActor.HandleAnimationEvent` 那一档）：`AuthoredAudioDeliveryWire.ValidEvent`
    // 把 `Site > 4` 当成枪 tenure 身份，site 5/6 已被枪/鸭通道占用；本通道的 source 就是敌人的
    // `AIActor`，与 site 3 的语义一致，所以不新增 site、不改线上契约。
    //
    // 不重复捕获：站点 1..4 的 transpiler 把原生 `PostEvent` 调用**替换**成 `PostAuthoredAudio`，
    // 那些路径根本不会再走到真的 `PostEvent`，因此全局 `PostTextPrefix` 只看见"没有站点覆盖"
    // 的那些调用。
    public partial class EtgMultiplayerPlugin
    {
        private bool enemyScriptAudioHookInstalled;
        private long enemyScriptAudioCaptured, enemyScriptAudioSkipped;

        private void InstallEnemyScriptAudio(Harmony harmony)
        {
            if (AuthoredAudioNativePost == null) return;
            harmony.Patch(AuthoredAudioNativePost,
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "EnemyScriptAudioPrefix"));
            enemyScriptAudioHookInstalled = true;
        }

        // 在原生 PostEvent 之前跑。只接受宿主解析到"已联网敌人"的调用，其余原样放行。
        public static void EnemyScriptAudioPrefix(object[] __args)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.enemyScriptAudioHookInstalled) return;
            if (authoredAudioNativePlaybackDepth != 0) return;
            if (!plugin.hosting || plugin.IsClient) return;
            if (__args == null || __args.Length < 2) return;
            string eventName = __args[0] as string;
            GameObject emitter = __args[1] as GameObject;
            if (string.IsNullOrEmpty(eventName) || emitter == null
                || eventName.Length > AuthoredAudioNameLimit) return;
            AIActor actor = EnemyScriptAudioActor(emitter);
            if (actor == null || actor.CompanionOwner != null) return;
            plugin.CaptureEnemyScriptAudio(eventName, actor, emitter);
        }

        // 宿主判定：先看 emitter 自己，再沿 transform 父链向上找。
        // 用非泛型 `GetComponent(Type)`：真实 Unity 与切片夹具的桩都支持，且夹具的
        // `GetComponent<T>()` 带 `where T : MonoBehaviour` 约束（桩里的 AIActor 不继承它）。
        private static AIActor EnemyScriptAudioActor(GameObject emitter)
        {
            if (emitter == null) return null;
            try
            {
                AIActor direct = EnemyScriptAudioComponent(emitter);
                if (direct != null) return direct;
                Transform node = emitter.transform == null ? null : emitter.transform.parent;
                for (int depth = 0; node != null && depth < 8; depth++)
                {
                    GameObject owner = node.gameObject;
                    if (owner == null) return null;
                    AIActor found = EnemyScriptAudioComponent(owner);
                    if (found != null) return found;
                    node = node.parent;
                }
                return null;
            }
            catch (Exception) { return null; }
        }

        private static AIActor EnemyScriptAudioComponent(GameObject owner)
        {
            object found = owner.GetComponent(typeof(AIActor));
            return found as AIActor;
        }

        private void CaptureEnemyScriptAudio(string eventName, AIActor actor, GameObject emitter)
        {
            if (IsClient) return;
            AuthoredAudioOrigin origin = CaptureAuthoredAudioOrigin();
            if (origin.plugin == null) return;
            AuthoredAudioEnemyOwner owner = CaptureAuthoredAudioEnemyOwner(actor, 3);
            // 不是"已联网敌人"就没有接收方：原样放行，只记一次跳过。
            if (owner.state == null) { enemyScriptAudioSkipped++; return; }
            AuthoredAudioEmitterOwner emitterOwner = CaptureAuthoredAudioEmitterOwner(emitter);
            origin.createdMs = unchecked((uint)Environment.TickCount);
            try
            {
                Vector3 position = emitter.transform.position;
                origin.x = position.x; origin.y = position.y; origin.z = position.z;
                origin.positionKnown = true;
            }
            catch (Exception) { origin.positionKnown = false; }
            ulong sequence = authoredAudioSequence == ulong.MaxValue ? 0UL : ++authoredAudioSequence;
            AuthoredAudioJournal<AuthoredAudioObservation> journal = authoredAudioJournal;
            if (journal != null && emitterOwner.lease != null) journal.Reserve(sequence);
            AuthoredAudioObservation observation = new AuthoredAudioObservation { sequence = sequence,
                site = 3, playingId = 0u, epoch = origin.epoch, floor = origin.floor, wire = origin.wire,
                eventName = eventName, source = actor, emitter = emitter, owner = owner,
                emitterOwner = emitterOwner, frameKind = AuthoredAudioObservationEvent,
                createdMs = origin.createdMs, x = origin.x, y = origin.y, z = origin.z,
                positionKnown = origin.positionKnown };
            if (!AuthoredAudioObservationAdmitted(observation)) { enemyScriptAudioSkipped++; return; }
            authoredAudioPostsInFlight++;
            try
            {
                ObserveAuthoredAudio(origin, eventName, emitter, actor, 3, 0u, owner, emitterOwner, sequence);
            }
            finally
            {
                authoredAudioPostsInFlight--;
                if (journal != null) journal.Cancel(sequence);
            }
            enemyScriptAudioCaptured++;
            try
            {
                MethodInfo log = typeof(EtgMultiplayerPlugin).GetMethod("LogBoth",
                    BindingFlags.Instance | BindingFlags.NonPublic, null, new Type[] { typeof(string) }, null);
                if (log != null && enemyScriptAudioCaptured <= 8)
                    log.Invoke(this, new object[] { "enemy script audio captured id=" + owner.id
                        + " event=" + eventName + " captured=" + enemyScriptAudioCaptured
                        + " skipped=" + enemyScriptAudioSkipped });
            }
            catch (Exception) { }
        }
    }
}
