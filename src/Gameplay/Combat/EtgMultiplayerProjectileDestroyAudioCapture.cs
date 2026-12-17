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
        private struct ProjectileDestroyAudioCapture
        {
            internal EtgMultiplayerPlugin plugin;
            internal NetworkProjectile projectile;
            internal uint epoch;
            internal Guid session;
            internal int floor;
        }

        private sealed class DestroyAudioCaptureState
        {
            public long projectileDestroyAudioCaptured;
            public long projectileDestroyAudioSendFailed;
            public long projectileDestroyAudioThrottled;
        }

        private readonly DestroyAudioCaptureState destroyAudioCapture = new DestroyAudioCaptureState();
        private readonly ProjectileDestroyAudioBurstLimiter projectileDestroyAudioSenderLimiter =
            new ProjectileDestroyAudioBurstLimiter(10);

        private void InstallProjectileDestroyAudioHooks(Harmony harmony)
        {
            harmony.Patch(AccessTools.Method(typeof(Projectile), "HandleDestruction"),
                transpiler: new HarmonyMethod(typeof(EtgMultiplayerPlugin), "ProjectileDestroyAudioTranspiler"));
        }

        private static IEnumerable<CodeInstruction> ProjectileDestroyAudioTranspiler(
            IEnumerable<CodeInstruction> instructions, ILGenerator generator)
        {
            LocalBuilder capture = generator.DeclareLocal(typeof(ProjectileDestroyAudioCapture));
            yield return new CodeInstruction(OpCodes.Ldarg_0);
            yield return new CodeInstruction(OpCodes.Call,
                AccessTools.Method(typeof(EtgMultiplayerPlugin), "BeginProjectileDestroyAudio"));
            yield return new CodeInstruction(OpCodes.Stloc, capture);
            MethodInfo post = AccessTools.Method(typeof(AkSoundEngine), "PostEvent",
                new Type[] { typeof(string), typeof(GameObject) });
            foreach (CodeInstruction instruction in instructions)
            {
                if (instruction.Calls(post))
                {
                    yield return new CodeInstruction(OpCodes.Ldloc, capture)
                    {
                        labels = instruction.labels,
                        blocks = instruction.blocks
                    };
                    yield return new CodeInstruction(OpCodes.Call,
                        AccessTools.Method(typeof(EtgMultiplayerPlugin), "PostProjectileDestroyAudio"));
                }
                else yield return instruction;
            }
        }

        private static ProjectileDestroyAudioCapture BeginProjectileDestroyAudio(Projectile projectile)
        {
            EtgMultiplayerPlugin plugin = Instance;
            uint id;
            if (plugin == null || !plugin.hosting || plugin.IsClient || !plugin.sessionStarted
                || !plugin.projectilesState.hostProjectileIds.TryGetValue(projectile, out id))
                return default(ProjectileDestroyAudioCapture);
            return new ProjectileDestroyAudioCapture {
                plugin = plugin, projectile = plugin.projectilesState.hostProjectiles[id], epoch = plugin.sessionEpoch,
                session = plugin.wireSessionId, floor = plugin.hostFloorCounter
            };
        }

        private static uint PostProjectileDestroyAudio(string eventName, GameObject emitter,
            ProjectileDestroyAudioCapture capture)
        {
            Vector3 position = capture.projectile == null ? Vector3.zero : emitter.transform.position;
            uint playingId = AkSoundEngine.PostEvent(eventName, emitter);
            if (playingId == 0) return playingId;
            if (capture.projectile == null || eventName != ProjectileDestroyAudioWire.EventName
                || capture.projectile.destroyAudioPosted) return playingId;
            EtgMultiplayerPlugin plugin = capture.plugin;
            if (plugin.sessionEpoch != capture.epoch || plugin.wireSessionId != capture.session
                || plugin.hostFloorCounter != capture.floor || !plugin.sessionStarted) return playingId;
            capture.projectile.destroyAudioPosted = true;
            if (plugin.projectilesState.hostProjectiles.Count >= 12
                && !plugin.projectileDestroyAudioSenderLimiter.Allow(
                    ProjectileDestroyAudioBurstLimiter.MonotonicSeconds(), position.x, position.y))
            {
                plugin.destroyAudioCapture.projectileDestroyAudioThrottled++;
                return playingId;
            }
            plugin.destroyAudioCapture.projectileDestroyAudioCaptured++;
            if (!plugin.BroadcastWorldPacket(ProjectileDestroyAudioWire.Build(capture.projectile.id,
                position.x, position.y, position.z, ProtocolRevision))) plugin.destroyAudioCapture.projectileDestroyAudioSendFailed++;
            return playingId;
        }
    }
}
