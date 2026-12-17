using System;
using System.Collections.Generic;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private const int MaxActiveDestroyAudioEmitters = 16;

        private sealed class ProjectileDestroyAudioState
        {
            public readonly HashSet<uint> projectileDestroyAudioSeen = new HashSet<uint>();
            public readonly List<GameObject> projectileDestroyAudioEmitters = new List<GameObject>();
            public readonly ProjectileDestroyAudioBurstLimiter projectileDestroyAudioReceiverLimiter =
                new ProjectileDestroyAudioBurstLimiter(12);
            public long projectileDestroyAudioReplayed, projectileDestroyAudioDuplicates, projectileDestroyAudioReplayFailed, projectileDestroyAudioReceiveThrottled;
        }

        private readonly ProjectileDestroyAudioState destroyAudio = new ProjectileDestroyAudioState();


        private void HandleProjectileDestroyAudio(byte[] packet)
        {
            uint id = BitConverter.ToUInt32(packet, 8);
            if (!destroyAudio.projectileDestroyAudioSeen.Add(id))
            {
                destroyAudio.projectileDestroyAudioDuplicates++;
                return;
            }
            Vector3 position = new Vector3(BitConverter.ToSingle(packet, 12),
                BitConverter.ToSingle(packet, 16), BitConverter.ToSingle(packet, 20));
            if (destroyAudio.projectileDestroyAudioEmitters.Count >= MaxActiveDestroyAudioEmitters
                || (destroyAudio.projectileDestroyAudioEmitters.Count >= 4
                    && !destroyAudio.projectileDestroyAudioReceiverLimiter.Allow(
                        ProjectileDestroyAudioBurstLimiter.MonotonicSeconds(), position.x, position.y)))
            {
                destroyAudio.projectileDestroyAudioReceiveThrottled++;
                return;
            }
            GameObject emitter = new GameObject("EtgmProjectileDestroyAudio_" + id);
            emitter.transform.position = position;
            if (AkSoundEngine.RegisterGameObj(emitter) != AKRESULT.AK_Success)
            {
                destroyAudio.projectileDestroyAudioReplayFailed++;
                UnityEngine.Object.Destroy(emitter);
                return;
            }
            emitter.AddComponent<OwnedAudioEmitter>();
            ProjectileDestroyAudioEmitter voice = emitter.AddComponent<ProjectileDestroyAudioEmitter>();
            voice.activeEmitters = destroyAudio.projectileDestroyAudioEmitters;
            destroyAudio.projectileDestroyAudioEmitters.Add(emitter);
            if (AkSoundEngine.SetObjectPosition(emitter, position.x, position.y, position.y,
                0f, 0f, 1f, 0f, 1f, 0f) != AKRESULT.AK_Success
                || AkSoundEngine.PostEvent(ProjectileDestroyAudioWire.EventName, emitter,
                    (uint)AkCallbackType.AK_EndOfEvent, ProjectileDestroyAudioEmitter.OnEnded, voice) == 0)
            {
                destroyAudio.projectileDestroyAudioReplayFailed++;
                UnityEngine.Object.Destroy(emitter);
                return;
            }
            destroyAudio.projectileDestroyAudioReplayed++;
        }

        private void ClearProjectileDestroyAudio()
        {
            destroyAudio.projectileDestroyAudioSeen.Clear();
            projectileDestroyAudioSenderLimiter.Clear();
            destroyAudio.projectileDestroyAudioReceiverLimiter.Clear();
            for (int index = destroyAudio.projectileDestroyAudioEmitters.Count - 1; index >= 0; index--)
            {
                GameObject emitter = destroyAudio.projectileDestroyAudioEmitters[index];
                destroyAudio.projectileDestroyAudioEmitters.RemoveAt(index);
                if (emitter == null) continue;
                if (AkSoundEngine.IsInitialized()) AkSoundEngine.StopAll(emitter);
                UnityEngine.Object.Destroy(emitter);
            }
        }
    }

    internal sealed class ProjectileDestroyAudioEmitter : MonoBehaviour
    {
        internal List<GameObject> activeEmitters;
        private volatile bool ended;

        internal static void OnEnded(object cookie, AkCallbackType type, AkCallbackInfo info)
        {
            ((ProjectileDestroyAudioEmitter)cookie).ended = true;
        }

        private void Update()
        {
            if (ended) UnityEngine.Object.Destroy(gameObject);
        }

        private void OnDestroy()
        {
            activeEmitters.Remove(gameObject);
        }
    }
}
