using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {

        private void InstallMeduziBankAudio(Harmony harmony)
        {
            Type[] signature = { typeof(Vector2), typeof(float), typeof(string), typeof(string), typeof(bool), typeof(bool), typeof(bool) };
            harmony.Patch(AccessTools.Method(typeof(AIBulletBank), "CreateProjectileFromBank", signature),
                transpiler: new HarmonyMethod(GetType(), "MeduziBankAudioTranspiler"));
            harmony.Patch(AccessTools.Method(typeof(AIBulletBank), "PostWwiseEvent"),
                transpiler: new HarmonyMethod(GetType(), "MeduziBankAudioTranspiler"));
            MethodInfo setSwitch = AccessTools.Method(typeof(AkSoundEngine), "SetSwitch",
                new Type[] { typeof(string), typeof(string), typeof(GameObject) });
            harmony.Patch(setSwitch, postfix: new HarmonyMethod(GetType(), "MeduziBankAudioSwitchPostfix"));
            // Native GenericIntroDoer delegates music to this controller in its delayed coroutine.
            // TriggerSequence is only scheduling, and EndSequence is not victory music.
            harmony.Patch(AccessTools.Method(typeof(DungeonFloorMusicController), "SwitchToBossMusic"),
                postfix: new HarmonyMethod(GetType(), "MeduziBossMusicPostfix"));
            harmony.Patch(AccessTools.Method(typeof(GenericIntroDoer), "InvariantUpdate"),
                transpiler: new HarmonyMethod(GetType(), "MeduziIntroAudioTranspiler"));
        }

        public static void MeduziBossMusicPostfix(DungeonFloorMusicController __instance,
            string bossMusicString, GameObject source)
        {
            EtgMultiplayerPlugin plugin = Instance;
            GenericIntroDoer intro = source != null ? source.GetComponent<GenericIntroDoer>() : null;
            AIActor actor = intro != null ? intro.GetComponent<AIActor>() : null;
            if (plugin == null || actor == null || actor.EnemyGuid != "c367f00240a64d5d9f3c26484dc35833") return;
            if (!plugin.hosting || plugin.IsClient || intro.PreventBossMusic || string.IsNullOrEmpty(bossMusicString)) return;
            // These are the two actual events in SwitchToBossMusic, not events guessed
            // from the intro scheduling/cleanup phase. Keep their native order.
            PostAuthoredAudio("Stop_MUS_All", source, __instance, 4);
            PostAuthoredAudio(bossMusicString, source, __instance, 4);
            plugin.LogBoth("meduzi intro audio host kind=music event=" + bossMusicString);
        }

        public static IEnumerable<CodeInstruction> MeduziIntroAudioTranspiler(IEnumerable<CodeInstruction> instructions)
        {
            foreach (CodeInstruction instruction in MeduziBankAudioTranspiler(instructions)) yield return instruction;
        }

        private void CaptureMeduziIntroAudio(GenericIntroDoer __instance, string eventName)
        {
            if (!hosting || __instance == null || eventName == null) return;
            PostAuthoredAudio(eventName, __instance.gameObject, __instance, 4);
            LogBoth("meduzi intro audio host kind=event event=" + eventName);
        }

        public static IEnumerable<CodeInstruction> MeduziBankAudioTranspiler(IEnumerable<CodeInstruction> instructions)
        {
            MethodInfo post = AccessTools.Method(typeof(AkSoundEngine), "PostEvent",
                new Type[] { typeof(string), typeof(GameObject) });
            foreach (CodeInstruction instruction in instructions)
            {
                if (instruction.opcode == OpCodes.Call && Equals(instruction.operand, post))
                {
                    CodeInstruction replacement = new CodeInstruction(OpCodes.Call,
                        AccessTools.Method(typeof(EtgMultiplayerPlugin), "MeduziBankPostEvent"));
                    replacement.labels.AddRange(instruction.labels); replacement.blocks.AddRange(instruction.blocks);
                    yield return new CodeInstruction(OpCodes.Ldarg_0);
                    yield return replacement;
                }
                else yield return instruction;
            }
        }

        public static uint MeduziBankPostEvent(string eventName, GameObject emitter, UnityEngine.Component source)
        {
            EtgMultiplayerPlugin plugin = Instance;
            AIBulletBank bank = source as AIBulletBank;
            AIActor actor = bank != null ? bank.aiActor : source != null ? source.GetComponentInParent<AIActor>() : null;
            if (actor == null || actor.EnemyGuid != "c367f00240a64d5d9f3c26484dc35833") return AkSoundEngine.PostEvent(eventName, emitter);
            if (plugin != null && plugin.IsClient) return 0;
            if (plugin != null) plugin.LogBoth("meduzi bank audio host kind=event event=" + eventName);
            return PostAuthoredAudio(eventName, emitter, source, 4);
        }

        public static void MeduziBankAudioSwitchPostfix(string __0, string __1, GameObject __2)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.hosting || __0 != AuthoredAudioSwitchGroup || __2 == null) return;
            AIBulletBank bank = __2.GetComponentInParent<AIBulletBank>();
            if (bank == null || bank.aiActor == null || bank.aiActor.EnemyGuid != "c367f00240a64d5d9f3c26484dc35833") return;
            plugin.CaptureMeduziBankSwitch(bank, __1, __2);
        }

        private void CaptureMeduziBankSwitch(AIBulletBank bank, string state, GameObject emitter)
        {
            AuthoredAudioOrigin origin = CaptureAuthoredAudioOrigin();
            if (origin.plugin == null || authoredAudioNativePlaybackDepth != 0) return;
            AuthoredAudioEnemyOwner owner = CaptureAuthoredAudioEnemyOwner(bank, 4);
            AuthoredAudioEmitterOwner emitterOwner = CaptureAuthoredAudioEmitterOwner(emitter);
            origin.createdMs = unchecked((uint)Environment.TickCount);
            Vector3 position = emitter.transform.position;
            origin.x = position.x; origin.y = position.y; origin.z = position.z; origin.positionKnown = true;
            ulong sequence = authoredAudioSequence == ulong.MaxValue ? 0UL : ++authoredAudioSequence;
            if (owner.state != null && emitterOwner.lease != null) authoredAudioJournal.Reserve(sequence);
            authoredAudioPostsInFlight++;
            try { ObserveAuthoredAudio(origin, state, emitter, bank, 4, 0u, owner, emitterOwner, sequence,
                AuthoredAudioDeliveryWire.Switch); }
            finally { authoredAudioPostsInFlight--; if (owner.state != null && emitterOwner.lease != null) authoredAudioJournal.Cancel(sequence); }
            LogBoth("meduzi bank audio host kind=switch state=" + state);
        }
    }
}
