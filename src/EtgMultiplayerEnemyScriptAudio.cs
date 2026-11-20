using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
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
        private readonly Dictionary<int, int> enemyScriptAudioPerId = new Dictionary<int, int>();

        private void InstallEnemyScriptAudio(Harmony harmony)
        {
            if (AuthoredAudioNativePost == null) return;
            harmony.Patch(AuthoredAudioNativePost,
                prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "EnemyScriptAudioPrefix"));
            // `ZeldaChargeBehavior.cs:367` 的 `Play_ENM_cube_dash_01`：发声点是
            // `BeginState(FireState.Charging)`，发射器是 `PrimaryPlayer.gameObject`，按发射器解析
            // 宿主时会被放行，所以在实例上按 `BehaviorBase.m_aiActor` 捕获。
            PatchBehaviorAudio(harmony, typeof(ZeldaChargeBehavior), "EnemyScriptAudioZeldaPrefix");
            harmony.Patch(AccessTools.Method(typeof(DashBehavior), "BeginState"),
                transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "EnemyDashAudioTranspiler"));
            harmony.Patch(AccessTools.Method(typeof(GameActorCharmEffect), "OnEffectApplied",
                new Type[] { typeof(GameActor), typeof(RuntimeGameActorEffectData), typeof(float) }),
                transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "CharmEffectAudioTranspiler"));
            Type freezeClosure = typeof(GameActorFreezeEffect).GetNestedType("<OnEffectApplied>c__AnonStorey0",
                BindingFlags.NonPublic);
            harmony.Patch(AccessTools.Method(freezeClosure, "<>m__1"),
                transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "FreezeDeathAudioTranspiler"));
            enemyScriptAudioHookInstalled = true;
        }

        public static IEnumerable<CodeInstruction> EnemyDashAudioTranspiler(IEnumerable<CodeInstruction> original)
        {
            foreach (CodeInstruction instruction in original)
            {
                if (instruction.opcode == OpCodes.Call && Equals(instruction.operand, AuthoredAudioNativePost))
                {
                    CodeInstruction source = new CodeInstruction(OpCodes.Ldarg_0);
                    source.labels.AddRange(instruction.labels);
                    source.blocks.AddRange(instruction.blocks);
                    yield return source;
                    yield return new CodeInstruction(OpCodes.Ldfld, AccessTools.Field(typeof(BehaviorBase), "m_aiActor"));
                    yield return new CodeInstruction(OpCodes.Ldc_I4_3);
                    yield return new CodeInstruction(OpCodes.Call,
                        AccessTools.Method(typeof(EtgMultiplayerPlugin), "PostAuthoredAudio"));
                }
                else yield return instruction;
            }
        }

        public static IEnumerable<CodeInstruction> CharmEffectAudioTranspiler(IEnumerable<CodeInstruction> original)
        {
            foreach (CodeInstruction instruction in original)
            {
                CodeInstruction rewritten = new CodeInstruction(instruction);
                if (rewritten.opcode == OpCodes.Call && Equals(rewritten.operand, AuthoredAudioNativePost))
                {
                    CodeInstruction source = new CodeInstruction(OpCodes.Ldarg_1);
                    source.labels.AddRange(rewritten.labels);
                    rewritten.labels.Clear();
                    yield return source;
                    yield return new CodeInstruction(OpCodes.Ldc_I4_3);
                    rewritten.operand = AccessTools.Method(typeof(EtgMultiplayerPlugin), "PostAuthoredAudio");
                }
                yield return rewritten;
            }
        }

        public static IEnumerable<CodeInstruction> FreezeDeathAudioTranspiler(IEnumerable<CodeInstruction> original,
            MethodBase __originalMethod)
        {
            FieldInfo actor = AccessTools.Field(__originalMethod.DeclaringType, "actor");
            foreach (CodeInstruction instruction in original)
            {
                if (instruction.opcode == OpCodes.Call && Equals(instruction.operand, AuthoredAudioNativePost))
                {
                    CodeInstruction closure = new CodeInstruction(OpCodes.Ldarg_0);
                    closure.labels.AddRange(instruction.labels);
                    closure.blocks.AddRange(instruction.blocks);
                    yield return closure;
                    yield return new CodeInstruction(OpCodes.Ldfld, actor);
                    yield return new CodeInstruction(OpCodes.Ldc_I4_3);
                    yield return new CodeInstruction(OpCodes.Call,
                        AccessTools.Method(typeof(EtgMultiplayerPlugin), "PostAuthoredAudio"));
                }
                else yield return instruction;
            }
        }

        private static void PatchBehaviorAudio(Harmony harmony, Type behavior, string prefix)
        {
            try
            {
                MethodInfo method = behavior.GetMethod("BeginState",
                    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                if (method == null) return;
                harmony.Patch(method, prefix: new HarmonyMethod(typeof(EtgMultiplayerPlugin), prefix));
            }
            catch (Exception) { }
        }

        // 只在真的发那一声时登记；判定一律是"实例的 aiActor 已在 enemyStates 里"。
        // `BeginState` 的实参是私有枚举 `FireState`，Harmony 按参数名取，所以用 `object` 接住再比。
        public static void EnemyScriptAudioZeldaPrefix(BasicAttackBehavior __instance, object state)
        {
            EnemyScriptAudioBehaviorEvent(__instance, Convert.ToString(state, System.Globalization.CultureInfo.InvariantCulture));
        }

        private static void EnemyScriptAudioBehaviorEvent(BasicAttackBehavior behavior, string state)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.enemyScriptAudioHookInstalled) return;
            if (!plugin.hosting || plugin.IsClient) return;
            if (behavior == null || state == null) return;
            // `m_aiActor` 是 `BehaviorBase` 的 protected 字段（decompiled/BehaviorBase.cs:10）。
            AIActor actor = EnemyScriptAudioBehaviorActor(behavior);
            if (actor == null || actor.CompanionOwner != null || actor.gameObject == null) return;
            string eventName = EnemyScriptAudioBehaviorEventName(behavior, state);
            if (eventName == null) return;
            plugin.CaptureEnemyScriptAudio(eventName, actor, actor.gameObject);
        }

        private static FieldInfo enemyScriptAudioActorField;

        private static AIActor EnemyScriptAudioBehaviorActor(BasicAttackBehavior behavior)
        {
            if (behavior == null) return null;
            if (enemyScriptAudioActorField == null)
                enemyScriptAudioActorField = typeof(BehaviorBase).GetField("m_aiActor",
                    BindingFlags.Instance | BindingFlags.NonPublic);
            return enemyScriptAudioActorField == null ? null : enemyScriptAudioActorField.GetValue(behavior) as AIActor;
        }

        // 与 `decompiled/ZeldaChargeBehavior.cs:363-367` 的 `case FireState.Charging:` 逐字对应。
        private static string EnemyScriptAudioBehaviorEventName(BasicAttackBehavior behavior, string state)
        {
            if (behavior is ZeldaChargeBehavior) return state == "Charging" ? "Play_ENM_cube_dash_01" : null;
            return null;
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
            if ((eventName == "Play_BOSS_dragun_thunder_01" && emitter.GetComponent(typeof(DraGunDeathController)) != null)
                || (eventName == "Play_BOSS_lichB_explode_01" && emitter.GetComponent(typeof(GunonDeathController)) != null)) return;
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

        // #966/#924：已由 0xCF 接管的 Boss 音乐不再重复进入敌人 SFX 通道。
        // 原生有两处音乐就发在 Boss 自己的 gameObject 上，命中本通道的宿主判定：
        // `SwitchToBossMusic` 的 `Stop_MUS_All` + 选中曲目
        //（`decompiled/DungeonFloorMusicController.cs:185-186`，emitter 是 `source`，即
        // `GenericIntroDoer` 所在的 Boss）、`MetalGearRatIntroDoer.MusicStopperCR` 连发 3 次
        // `Stop_MUS_All`（`decompiled/MetalGearRatIntroDoer.cs:70`）。放行的话客机会在 0xCF 已经
        // 开曲之后再吃一次全局 `Stop_MUS_All`，而 0xCF 幂等判据只比 playing/track/direct，同一状态
        // 不会重放 ⇒ 整场战斗静音。
        // Megalich/Infinilich.EndIntro 直接 PostEvent 的两条阶段曲尚无 0xCF 接管，
        // 必须保留旧敌人 SFX 路由；这里判的是是否排除，不代表全部音乐都已有专道。
        // SoundbanksInfo.xml 的 SFX IncludedEvents 为 1196 项，其中 81 项匹配音乐命名。
        // 旧 3166/95 混入其他 Wwise 对象：MUS_Lich_Phase_02 是音频对象，VOL_MUS 是参数。
        // `mushroom`、`Gun_Musical`、`Samus_*` 都不以过滤前缀开头。
        // 声库里 `Play_Mus_State_Reset` 大小写不统一，所以忽略大小写比较。
        private static bool EnemyScriptAudioIsMusicEvent(string eventName)
        {
            if (string.Equals(eventName, "Play_MUS_Lich_Phase_02", StringComparison.OrdinalIgnoreCase)
                || string.Equals(eventName, "Play_MUS_Lich_Phase_03", StringComparison.OrdinalIgnoreCase)) return false;
            return eventName.StartsWith("play_mus_", StringComparison.OrdinalIgnoreCase)
                || eventName.StartsWith("stop_mus_", StringComparison.OrdinalIgnoreCase)
                || eventName.StartsWith("mus_", StringComparison.OrdinalIgnoreCase)
                || string.Equals(eventName, "VOL_MUS", StringComparison.OrdinalIgnoreCase);
        }

        private void CaptureEnemyScriptAudio(string eventName, AIActor actor, GameObject emitter)
        {
            if (IsClient) return;
            if (EnemyScriptAudioIsMusicEvent(eventName)) return;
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
            RememberReinforcementAudio(actor, eventName, sequence);
            // 按实体 id 分账：明细行有 8 条上限，会被第一个开枪的敌人占满，之后就无法回答
            // 「某一具到底有没有脚本直调音效」。这里只记 id 与条数，不记事件名。
            int counted;
            enemyScriptAudioPerId.TryGetValue(owner.id, out counted);
            enemyScriptAudioPerId[owner.id] = counted + 1;
            if (enemyScriptAudioCaptured > 8) return;
            try
            {
                MethodInfo log = typeof(EtgMultiplayerPlugin).GetMethod("LogBoth",
                    BindingFlags.Instance | BindingFlags.NonPublic, null, new Type[] { typeof(string) }, null);
                if (log != null)
                    log.Invoke(this, new object[] { "enemy script audio captured id=" + owner.id
                        + " event=" + eventName + " captured=" + enemyScriptAudioCaptured
                        + " skipped=" + enemyScriptAudioSkipped });
            }
            catch (Exception) { }
        }

        // #372 判据：这一端一共登记了多少条「敌人脚本直调音效」，以及宿主解析到敌人却
        // 没进线的次数。两者都是 0 说明这一窗里根本没有这类调用——那正是 #175/#189/#192/#214
        // 的判据（它们的资源卡声称有直调，实测没有）。
        public static long EnemyScriptAudioCaptured { get { return Instance != null ? Instance.enemyScriptAudioCaptured : 0; } }
        public static long EnemyScriptAudioSkipped { get { return Instance != null ? Instance.enemyScriptAudioSkipped : 0; } }

        // `id:count` 的紧凑串，按 id 升序。夹具在名单收尾处读它，回答「是哪一具在发」。
        public static string EnemyScriptAudioPerId
        {
            get
            {
                EtgMultiplayerPlugin plugin = Instance;
                if (plugin == null || plugin.enemyScriptAudioPerId.Count == 0) return "-";
                List<int> ids = new List<int>(plugin.enemyScriptAudioPerId.Keys);
                ids.Sort();
                System.Text.StringBuilder text = new System.Text.StringBuilder();
                for (int i = 0; i < ids.Count; i++)
                {
                    if (i > 0) text.Append(',');
                    text.Append(ids[i]).Append(':').Append(plugin.enemyScriptAudioPerId[ids[i]]);
                }
                return text.ToString();
            }
        }
    }
}
