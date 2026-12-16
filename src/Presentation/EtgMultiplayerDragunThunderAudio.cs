using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    // #318/product-gap:g2-direct-audio 的 SFX 半边。
    //
    // `DraGunDeathController.OnBossDeath`（decompiled/DraGunDeathController.cs:41-47）里直接调
    // `AkSoundEngine.PostEvent("Play_BOSS_dragun_thunder_01", base.gameObject)`。它不经过
    // authored audio 通道白名单里的四个动画事件调用点，所以此前客机上完全没有这声巨响。
    //
    // 复用**现有**敌人通道（Site 1..4），不新增 site：线上 `AuthoredAudioDeliveryWire.ValidEvent`
    // 把 `Site > 4` 当成枪 tenure 身份（`src/EtgMultiplayerAuthoredAudioDelivery.cs:66-71`），
    // site 5/6 已被枪/鸭通道占用，加第 5 个只会撞契约。
    //
    // 用 prefix（不是 transpiler 替换）：原生调用照旧执行，主机这一端必须自！己！听得到；
    // prefix 只是把同一次调用**额外**登记成一条 authored audio 事实，客机按同一条时间线重放。
    // 因此本文件不改变任何既有调用点的语义。
    public partial class EtgMultiplayerPlugin
    {
        private const string DragunThunderEvent = "Play_BOSS_dragun_thunder_01";
        private bool dragunThunderHookInstalled;
        private long dragunThunderCaptured, dragunThunderSkipped;

        private void InstallDragunThunderAudio(Harmony harmony)
        {
            // 签名用 `OnBossDeath` 自己的那一份 (Vector2)，但本文件不写 `Vector2`
            // ——切片夹具只带 `EtgMultiplayerAuthoredAudioCapture.cs` 那几个文件，
            // 没有 Unity 的 Vector2 桩。按**参数个数**取同一个私有方法即可，语义不变。
            MethodInfo entry = null;
            foreach (MethodInfo candidate in typeof(DraGunDeathController).GetMethods(
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
            {
                if (candidate.Name != "OnBossDeath") continue;
                ParameterInfo[] parameters = candidate.GetParameters();
                if (parameters.Length != 1) continue;
                entry = candidate;
                break;
            }
            if (entry == null) return;
            harmony.Patch(entry,
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "DragunThunderPrefix"));
            dragunThunderHookInstalled = true;
        }

        // 在原生 PostEvent 之前跑：此时 `base.gameObject` 就是那具 Boss，健康值已 <= 0
        // （与 death-drop 同一条死亡事务判据）。
        public static void DragunThunderPrefix(BraveBehaviour __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.dragunThunderHookInstalled
                || __instance == null || !__instance.gameObject.activeInHierarchy) return;
            AIActor actor = __instance.aiActor;
            if (actor == null || actor.healthHaver == null) return;
            HealthHaver health = actor.healthHaver;
            bool dying = false;
            try { dying = health.IsDead || health.GetCurrentHealth() <= 0f; }
            catch (Exception) { dying = false; }
            if (!dying) { plugin.dragunThunderSkipped++; return; }
            plugin.CaptureDragunThunder(actor, __instance.gameObject);
        }

        private void CaptureDragunThunder(AIActor actor, GameObject emitter)
        {
            // 客机不产生 authored audio：CaptureAuthoredAudioOrigin 在客机恒为 default，
            // 而客机上这个控制器根本不会跑死亡表演，这一条只是对称防御。
            if (IsClient) return;
            AuthoredAudioOrigin origin = CaptureAuthoredAudioOrigin();
            if (origin.plugin == null) return;
            AuthoredAudioEnemyOwner owner = CaptureAuthoredAudioEnemyOwner(actor, 3);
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
            if (journal != null && owner.state != null && emitterOwner.lease != null)
                journal.Reserve(sequence);
            AuthoredAudioObservation observation = new AuthoredAudioObservation { sequence = sequence,
                site = 3, playingId = 0u, epoch = origin.epoch, floor = origin.floor, wire = origin.wire,
                eventName = DragunThunderEvent, source = actor, emitter = emitter, owner = owner,
                emitterOwner = emitterOwner, frameKind = AuthoredAudioObservationEvent,
                createdMs = origin.createdMs, x = origin.x, y = origin.y, z = origin.z,
                positionKnown = origin.positionKnown };
            // 只有**真的会进线**的那一条才计数：`AuthoredAudioObservationAdmitted` 要求
            // owner.state 与 emitter 租约都在。不过它就不是"捕获成功"，
            // 日志与计数都必须照实为 0（独立核验指出的陷阱：先前在 Observe 之前无条件自增）。
            if (!AuthoredAudioObservationAdmitted(observation)) { dragunThunderSkipped++; return; }
            authoredAudioPostsInFlight++;
            try
            {
                ObserveAuthoredAudio(origin, DragunThunderEvent, emitter, actor, 3, 0u, owner, emitterOwner,
                    sequence);
            }
            finally
            {
                authoredAudioPostsInFlight--;
                if (journal != null) journal.Cancel(sequence);
            }
            dragunThunderCaptured++;
            // 与 `AuthoredAudioGunLog` 同一个反射出口：切片夹具编译本文件时不带插件的日志成员，
            // 缺日志只降级成静默，不会变成异常。
            try
            {
                MethodInfo log = typeof(EtgMultiplayerPlugin).GetMethod("LogBoth",
                    BindingFlags.Instance | BindingFlags.NonPublic, null, new Type[] { typeof(string) }, null);
                if (log != null) log.Invoke(this, new object[] { "dragun thunder captured id=" + owner.id
                    + " captured=" + dragunThunderCaptured
                    + " tc=" + unchecked((uint)Environment.TickCount) });
            }
            catch (Exception) { }
        }
    }
}
