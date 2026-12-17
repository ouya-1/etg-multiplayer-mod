using System;
using System.Collections.Generic;
using Dungeonator;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private void TickRatTrapdoors(float dt)
        {
            foreach (RatTrapdoorBinding binding in ratTrapdoors.Values)
            {
                if (binding.Door == null) continue;
                if (IsClient)
                {
                    RatTrapdoorMirror mirror;
                    if (ratTrapdoorMirrors.TryGetValue(binding.Id, out mirror)) ApplyRatTrapdoorMirror(binding, mirror);
                }
                if (Time.unscaledTime < binding.SendAt) continue;
                binding.SendAt = Time.unscaledTime + 0.1f;
                if (IsClient)
                {
                    if (binding.Digs.Count != 0)
                    {
                        List<RatTrapdoorDig> batch = new List<RatTrapdoorDig>();
                        foreach (KeyValuePair<int, float> dig in binding.Digs)
                        {
                            if (dig.Value <= 0f) continue;
                            batch.Add(new RatTrapdoorDig { Pixel = (ushort)dig.Key, Radius = 10, Amount = dig.Value });
                            if (batch.Count == RatTrapdoorWire.MaxDigs)
                            {
                                SendRatTrapdoorRequest(binding, new RatTrapdoorMessage { Operation = RatTrapdoorWire.Dig, Digs = batch.ToArray() });
                                batch.Clear();
                            }
                        }
                        if (batch.Count != 0)
                            SendRatTrapdoorRequest(binding, new RatTrapdoorMessage { Operation = RatTrapdoorWire.Dig, Digs = batch.ToArray() });
                        binding.Digs.Clear();
                    }
                    if (binding.GoopPending)
                    {
                        SendRatTrapdoorRequest(binding, new RatTrapdoorMessage { Operation = RatTrapdoorWire.Goop, Pixels = binding.PendingGoop });
                        Array.Clear(binding.PendingGoop, 0, binding.PendingGoop.Length);
                        binding.GoopPending = false;
                    }
                    continue;
                }
                PublishRatTrapdoor(binding);
            }
        }

        private void PublishRatTrapdoor(RatTrapdoorBinding binding)
        {
            ResourcefulRatMinesHiddenTrapdoor door = binding.Door;
            RatTrapdoorMessage state = binding.State;
            bool[] changed = binding.ChangedChunks;
            Array.Clear(changed, 0, changed.Length);
            bool dirty = state.Sequence == 0;
            if (binding.MaskChanged)
            {
                Color[] colors = (Color[])RatBlendColors.GetValue(door);
                for (int pixel = 0; pixel < colors.Length; pixel++)
                {
                    byte amount = (byte)Mathf.RoundToInt(Mathf.Clamp01(colors[pixel].r) * 255f);
                    byte goop = (byte)Mathf.RoundToInt(Mathf.Clamp01(colors[pixel].g) * 255f);
                    if (state.Pixels[pixel * 2] == amount && state.Pixels[pixel * 2 + 1] == goop) continue;
                    state.Pixels[pixel * 2] = amount;
                    state.Pixels[pixel * 2 + 1] = goop;
                    changed[pixel / RatTrapdoorWire.ChunkPixels] = true;
                    dirty = true;
                }
                binding.MaskChanged = false;
            }
            RoomHandler room = (RoomHandler)RatCreatedRoom.GetValue(door);
            byte flags = (byte)((room != null ? RatTrapdoorWire.Open : 0) | (!door.Lock.Suppress ? RatTrapdoorWire.LockVisible : 0));
            if (state.Reveal != door.RevealPercentage || state.Flags != flags)
            {
                state.Reveal = door.RevealPercentage;
                state.Flags = flags;
                state.TargetX = room == null ? 0 : room.area.basePosition.x;
                state.TargetY = room == null ? 0 : room.area.basePosition.y;
                changed[0] = true;
                dirty = true;
            }
            if (dirty)
            {
                state.Sequence++;
                if (state.Sequence == 0) state.Sequence++;
                for (byte chunk = 0; chunk < RatTrapdoorWire.Chunks; chunk++)
                    if (changed[chunk])
                    {
                        state.Chunk = chunk;
                        BroadcastWorldPacket(RatTrapdoorWire.Build(state, ProtocolRevision));
                    }
            }
            if (binding.SnapshotCursor < 0 && Time.unscaledTime >= binding.SnapshotAt) binding.SnapshotCursor = 0;
            if (binding.SnapshotCursor >= 0 && state.Reveal >= 1f)
            {
                if (!dirty || !changed[0])
                {
                    state.Chunk = 0;
                    BroadcastWorldPacket(RatTrapdoorWire.Build(state, ProtocolRevision));
                }
                binding.SnapshotCursor = -1;
                binding.SnapshotAt = Time.unscaledTime + 3f;
                return;
            }
            for (int sent = 0; sent < 2 && binding.SnapshotCursor >= 0;)
            {
                int chunk = binding.SnapshotCursor++;
                if (!dirty || !changed[chunk])
                {
                    state.Chunk = (byte)chunk;
                    BroadcastWorldPacket(RatTrapdoorWire.Build(state, ProtocolRevision));
                    sent++;
                }
                if (binding.SnapshotCursor == RatTrapdoorWire.Chunks)
                {
                    binding.SnapshotCursor = -1;
                    binding.SnapshotAt = Time.unscaledTime + 3f;
                }
            }
        }

        private void HandleRatTrapdoorState(RatTrapdoorMessage value)
        {
            RatTrapdoorMirror mirror;
            if (!ratTrapdoorMirrors.TryGetValue(value.Id, out mirror))
            {
                mirror = new RatTrapdoorMirror();
                ratTrapdoorMirrors.Add(value.Id, mirror);
            }
            if (mirror.State == null || unchecked((int)(value.Sequence - mirror.State.Sequence)) > 0)
                mirror.State = value;
            uint previous = mirror.ChunkSequences[value.Chunk];
            if (previous != 0 && unchecked((int)(value.Sequence - previous)) <= 0) return;
            mirror.ChunkSequences[value.Chunk] = value.Sequence;
            int start = value.Chunk * RatTrapdoorWire.ChunkBytes;
            for (int offset = 0; offset < value.Pixels.Length; offset++)
            {
                if (mirror.Pixels[start + offset] == value.Pixels[offset]) continue;
                mirror.Pixels[start + offset] = value.Pixels[offset];
                mirror.MaskChanged = true;
            }
        }

        private void ApplyRatTrapdoorMirror(RatTrapdoorBinding binding, RatTrapdoorMirror mirror)
        {
            ResourcefulRatMinesHiddenTrapdoor door = binding.Door;
            RatTrapdoorMessage state = mirror.State;
            if (state == null) return;
            if (!mirror.MaskChanged && binding.AppliedSequence == state.Sequence) return;
            if (mirror.MaskChanged)
            {
                Color[] colors = (Color[])RatBlendColors.GetValue(door);
                for (int pixel = 0; pixel < colors.Length; pixel++)
                {
                    float goop = mirror.Pixels[pixel * 2 + 1] / 255f;
                    colors[pixel] = new Color(mirror.Pixels[pixel * 2] / 255f, goop, goop, 1f);
                }
                Texture2D texture = (Texture2D)RatBlendTexture.GetValue(door);
                texture.SetPixels(colors);
                texture.Apply();
                mirror.MaskChanged = false;
            }
            if (door.RevealPercentage != state.Reveal)
            {
                door.RevealPercentage = state.Reveal;
                door.BlendMaterial.SetFloat("_BlendMin", state.Reveal);
                door.LockBlendMaterial.SetFloat("_BlendMin", state.Reveal);
                RatUpdateDust.Invoke(door, null);
            }
            if ((state.Flags & RatTrapdoorWire.LockVisible) != 0 && door.Lock.Suppress)
            {
                door.Lock.Suppress = false;
                Minimap.Instance.RegisterRoomIcon(door.transform.position.GetAbsoluteRoom(), door.MinimapIcon);
            }
            if ((state.Flags & RatTrapdoorWire.Open) != 0 && !(bool)RatHasCreatedRoom.GetValue(door))
            {
                ratTrapdoorReplay = state;
                try { door.Open(); }
                finally { ratTrapdoorReplay = null; }
            }
            binding.AppliedSequence = state.Sequence;
        }

        private void ClearRatTrapdoors()
        {
            ratTrapdoors.Clear();
            ratTrapdoorMirrors.Clear();
            ratTrapdoorReplay = null;
            ratTrapdoorBlankContext.ClearTarget();
        }
    }
}
