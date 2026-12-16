using System;
using System.Collections.Generic;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private const int MaxActiveDestroyAudioEmitters = 16;
        private readonly HashSet<uint> projectileDestroyAudioSeen = new HashSet<uint>();
        private readonly List<GameObject> projectileDestroyAudioEmitters = new List<GameObject>();
        private readonly ProjectileDestroyAudioBurstLimiter projectileDestroyAudioReceiverLimiter =
            new ProjectileDestroyAudioBurstLimiter(12);
        private long projectileDestroyAudioReplayed, projectileDestroyAudioDuplicates, projectileDestroyAudioReplayFailed, projectileDestroyAudioReceiveThrottled;

        private void HandleProjectileDestroyAudio(byte[] packet)
        {
            uint id = BitConverter.ToUInt32(packet, 8);
            if (!projectileDestroyAudioSeen.Add(id))
            {
                projectileDestroyAudioDuplicates++;
                return;
            }
            Vector3 position = new Vector3(BitConverter.ToSingle(packet, 12),
                BitConverter.ToSingle(packet, 16), BitConverter.ToSingle(packet, 20));
            if (projectileDestroyAudioEmitters.Count >= MaxActiveDestroyAudioEmitters
                || (projectileDestroyAudioEmitters.Count >= 4
                    && !projectileDestroyAudioReceiverLimiter.Allow(
                        ProjectileDestroyAudioBurstLimiter.MonotonicSeconds(), position.x, position.y)))
            {
                projectileDestroyAudioReceiveThrottled++;
                return;
            }
            GameObject emitter = new GameObject("EtgmProjectileDestroyAudio_" + id);
            emitter.transform.position = position;
            if (AkSoundEngine.RegisterGameObj(emitter) != AKRESULT.AK_Success)
            {
                projectileDestroyAudioReplayFailed++;
                UnityEngine.Object.Destroy(emitter);
                return;
            }
            emitter.AddComponent<OwnedAudioEmitter>();
            ProjectileDestroyAudioEmitter voice = emitter.AddComponent<ProjectileDestroyAudioEmitter>();
            voice.activeEmitters = projectileDestroyAudioEmitters;
            projectileDestroyAudioEmitters.Add(emitter);
            if (AkSoundEngine.SetObjectPosition(emitter, position.x, position.y, position.y,
                0f, 0f, 1f, 0f, 1f, 0f) != AKRESULT.AK_Success
                || AkSoundEngine.PostEvent(ProjectileDestroyAudioWire.EventName, emitter,
                    (uint)AkCallbackType.AK_EndOfEvent, ProjectileDestroyAudioEmitter.OnEnded, voice) == 0)
            {
                projectileDestroyAudioReplayFailed++;
                UnityEngine.Object.Destroy(emitter);
                return;
            }
            projectileDestroyAudioReplayed++;
        }

        private void ClearProjectileDestroyAudio()
        {
            projectileDestroyAudioSeen.Clear();
            projectileDestroyAudioSenderLimiter.Clear();
            projectileDestroyAudioReceiverLimiter.Clear();
            for (int index = projectileDestroyAudioEmitters.Count - 1; index >= 0; index--)
            {
                GameObject emitter = projectileDestroyAudioEmitters[index];
                projectileDestroyAudioEmitters.RemoveAt(index);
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
