using System;
using System.Collections.Generic;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private const int AuthoredAudioPlaybackEmitterLimit = 128, AuthoredAudioPlaybackBudget = 32;
        private sealed class AuthoredAudioPlaybackEmitter
        {
            internal GameObject gameObject;
            internal ulong ownerLease;
            internal ushort ownerId;
            internal string guid;
            internal bool registrationAttempted, registered, postAttempted, stopped, unregistered;
        }
        private readonly Dictionary<ulong, AuthoredAudioPlaybackEmitter> authoredAudioPlaybackEmitters
            = new Dictionary<ulong, AuthoredAudioPlaybackEmitter>();
        private readonly List<AuthoredAudioPlaybackEmitter> authoredAudioPlaybackCleanup
            = new List<AuthoredAudioPlaybackEmitter>();
        private object authoredAudioPlaybackLease = new object();
        private bool authoredAudioPlaybackBusy, authoredAudioPlaybackCleaning;
        private long authoredAudioPlaybackFailures;

        private void ClearAuthoredAudioPlayback()
        {
            authoredAudioPlaybackLease = new object();
            foreach (AuthoredAudioPlaybackEmitter emitter in authoredAudioPlaybackEmitters.Values)
                authoredAudioPlaybackCleanup.Add(emitter);
            authoredAudioPlaybackEmitters.Clear();
            DrainAuthoredAudioPlaybackCleanup();
        }

        private void DrainAuthoredAudioPlaybackCleanup()
        {
            if (authoredAudioPlaybackBusy || authoredAudioPlaybackCleaning) return;
            authoredAudioPlaybackCleaning = true;
            try
            {
                // Native calls may reenter Clear and append other owned emitters.
                foreach (AuthoredAudioPlaybackEmitter emitter in authoredAudioPlaybackCleanup.ToArray())
                {
                    try
                    {
                        if (emitter.gameObject != null)
                        {
                            if (emitter.registered && emitter.postAttempted && !emitter.stopped)
                            {
                                AkSoundEngine.StopAll(emitter.gameObject);
                                emitter.stopped = true;
                            }
                            if (emitter.registrationAttempted && !emitter.unregistered)
                            {
                                if (AkSoundEngine.UnregisterGameObj(emitter.gameObject) != AKRESULT.AK_Success)
                                    continue;
                                emitter.unregistered = true;
                            }
                            UnityEngine.Object.Destroy(emitter.gameObject);
                        }
                        authoredAudioPlaybackCleanup.Remove(emitter);
                    }
                    catch
                    {
                        authoredAudioPlaybackFailures++;
                        authoredAudioDeliveryNeedsBaseline = true;
                    }
                }
            }
            finally { authoredAudioPlaybackCleaning = false; }
        }

        private bool AuthoredAudioPlaybackCurrent(object lease, ulong stream)
        {
            return EnsureAuthoredAudioDeliveryScope() && IsClient
                && object.ReferenceEquals(Instance, this)
                && object.ReferenceEquals(lease, authoredAudioPlaybackLease)
                && authoredAudioInbox.Stream == stream;
        }

        private void TickAuthoredAudioPlayback()
        {
            if (authoredAudioPlaybackBusy || authoredAudioPlaybackCleaning) return;
            authoredAudioPlaybackBusy = true;
            object lease = authoredAudioPlaybackLease;
            ulong stream = authoredAudioInbox.Stream;
            try
            {
                for (int i = 0; i < AuthoredAudioPlaybackBudget; i++)
                {
                    byte[] packet;
                    if (!AuthoredAudioPlaybackCurrent(lease, stream) || !authoredAudioInbox.TryPeek(out packet)) break;
                    AuthoredAudioDeliveryWire.Frame frame;
                    if (!AuthoredAudioDeliveryWire.TryRead(packet, ProtocolRevision, out frame)) break;
                    AuthoredAudioPlaybackEmitter emitter;
                    if (!authoredAudioPlaybackEmitters.TryGetValue(frame.EmitterLease, out emitter))
                    {
                        if (frame.Kind != AuthoredAudioDeliveryWire.Event)
                        {
                            authoredAudioDeliveryNeedsBaseline = true;
                            if (!authoredAudioInbox.Retire(stream, frame.Sequence)) break;
                            continue;
                        }
                        if (authoredAudioPlaybackEmitters.Count + authoredAudioPlaybackCleanup.Count
                            >= AuthoredAudioPlaybackEmitterLimit) break;
                        emitter = new AuthoredAudioPlaybackEmitter {
                            gameObject = new GameObject("EtgmAudio_" + stream + "_" + frame.EmitterLease),
                            ownerLease = frame.OwnerLease, ownerId = frame.OwnerId, guid = frame.Guid };
                        authoredAudioPlaybackEmitters.Add(frame.EmitterLease, emitter);
                        emitter.registrationAttempted = true;
                        try
                        {
                            emitter.registered = AkSoundEngine.RegisterGameObj(emitter.gameObject) == AKRESULT.AK_Success;
                            if (!emitter.registered) emitter.registrationAttempted = false;
                        }
                        catch
                        {
                            QueueAuthoredAudioPlaybackCleanup(frame.EmitterLease, emitter);
                            throw;
                        }
                        if (!emitter.registered)
                        {
                            QueueAuthoredAudioPlaybackCleanup(frame.EmitterLease, emitter);
                            break;
                        }
                    }
                    if (!AuthoredAudioPlaybackCurrent(lease, stream)) break;
                    if (emitter.gameObject == null || emitter.ownerLease != frame.OwnerLease
                        || emitter.ownerId != frame.OwnerId || emitter.guid != frame.Guid)
                    { authoredAudioDeliveryNeedsBaseline = true; break; }
                    if (frame.Kind == AuthoredAudioDeliveryWire.End)
                    {
                        if (!authoredAudioInbox.Retire(stream, frame.Sequence)) break;
                        QueueAuthoredAudioPlaybackCleanup(frame.EmitterLease, emitter);
                        continue;
                    }
                    // AkGameObj's default 2D projection uses y as the Wwise z coordinate.
                    emitter.gameObject.transform.position = new Vector3(frame.X, frame.Y, frame.Z);
                    if (AkSoundEngine.SetObjectPosition(emitter.gameObject, frame.X, frame.Y, frame.Y,
                        0f, 0f, 1f, 0f, 1f, 0f) != AKRESULT.AK_Success) break;
                    if (!AuthoredAudioPlaybackCurrent(lease, stream)) break;
                    // Once PostEvent is entered its outcome can be indeterminate. Never retry it blindly.
                    if (!authoredAudioInbox.Retire(stream, frame.Sequence)) break;
                    if (frame.Kind == AuthoredAudioDeliveryWire.Position) continue;
                    emitter.postAttempted = true;
                    AkSoundEngine.PostEvent(frame.Name, emitter.gameObject);
                    if (!AuthoredAudioPlaybackCurrent(lease, stream)) break;
                }
            }
            catch
            {
                authoredAudioPlaybackFailures++;
                authoredAudioDeliveryNeedsBaseline = true;
                EnsureAuthoredAudioDeliveryScope();
            }
            finally
            {
                authoredAudioPlaybackBusy = false;
                DrainAuthoredAudioPlaybackCleanup();
            }
        }

        private void QueueAuthoredAudioPlaybackCleanup(ulong id, AuthoredAudioPlaybackEmitter emitter)
        {
            AuthoredAudioPlaybackEmitter current;
            if (authoredAudioPlaybackEmitters.TryGetValue(id, out current) && object.ReferenceEquals(current, emitter))
                authoredAudioPlaybackEmitters.Remove(id);
            if (!authoredAudioPlaybackCleanup.Contains(emitter)) authoredAudioPlaybackCleanup.Add(emitter);
        }
    }
}
