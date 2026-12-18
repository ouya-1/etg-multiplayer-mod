using System;
using System.Net;
using UnityEngine;

namespace EtgMultiplayer
{
    internal static class FoyerRestartCoordinator
    {
        internal const byte MsgRestartFoyer = 0x83;
        internal sealed class State
        {
            internal readonly CoordinatedRestartFlagsCore restartFlags = new CoordinatedRestartFlagsCore();
            internal bool enteringFoyerRestart;
            internal byte foyerRestartSequence;
            internal byte appliedFoyerRestartSequence;
            internal byte[] foyerRestartPacket;
            internal int foyerRestartRemaining;
            internal float foyerRestartRetryAt = -1f;
            internal bool recoveringIntoFoyer;
            internal byte foyerRecoveryCharacter, foyerRecoverySlot;
            internal Guid foyerRecoveryHost;
        }

        internal interface IPort
        {
            bool CanStart { get; }
            bool DeferExit();
            bool HasParadox { get; }
            uint Epoch { get; }
            float Now { get; }
            byte[] Build(byte tag);
            void Broadcast(byte[] packet);
            void EndAckWait();
            void Enter();
            bool Returning { get; }
            bool Authorized(byte[] packet, PeerHandle from);
            bool ExistingFoyer { get; }
            bool Started { get; }
            bool ReadyToEnter { get; }
            void ClearGate();
            void Log(string message);
            void RetireRecovery();
            void ApplyParadox();
            void TickGunslinger();
            void TickRecovery();
        }

        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Explicit)]
        private struct RestartBytes
        {
            [System.Runtime.InteropServices.FieldOffset(0)] public uint bits;
            [System.Runtime.InteropServices.FieldOffset(0)] public byte b0;
            [System.Runtime.InteropServices.FieldOffset(1)] public byte b1;
            [System.Runtime.InteropServices.FieldOffset(2)] public byte b2;
            [System.Runtime.InteropServices.FieldOffset(3)] public byte b3;
        }

        private static void RestartWrite32(byte[] packet, int offset, uint value)
        {
            if (packet == null) throw new ArgumentNullException("destinationArray");
            if (offset > packet.Length - 4) throw new ArgumentException();
            RestartBytes bytes = default(RestartBytes);
            bytes.bits = value;
            packet[offset] = bytes.b0;
            packet[offset + 1] = bytes.b1;
            packet[offset + 2] = bytes.b2;
            packet[offset + 3] = bytes.b3;
        }

        internal static void Reset(State s, IPort p)
        {
            p.EndAckWait();
            s.enteringFoyerRestart = s.recoveringIntoFoyer = false;
            s.restartFlags.ClearFoyerRequest();
            s.foyerRestartSequence = s.appliedFoyerRestartSequence = 0;
            s.foyerRestartPacket = null;
            s.foyerRestartRemaining = 0;
            s.foyerRestartRetryAt = -1f;
        }

        internal static void Request(State s, IPort p, bool skipRewardAckWait)
        {
            if (!p.CanStart || (!skipRewardAckWait && p.DeferExit()) || s.enteringFoyerRestart) return;
            s.enteringFoyerRestart = true;
            try
            {
                p.Log("Host requested a coordinated return to the foyer.");
                byte[] packet = p.Build(MsgRestartFoyer);
                if (p.HasParadox) RestartWrite32(packet, 8, p.Epoch);
                packet[6] = ++s.foyerRestartSequence;
                if (packet[6] == 0) packet[6] = ++s.foyerRestartSequence;
                s.foyerRestartPacket = packet;
                s.foyerRestartRemaining = 4;
                s.foyerRestartRetryAt = p.Now + 0.5f;
                p.Broadcast(packet);
                p.Enter();
            }
            finally { s.enteringFoyerRestart = false; }
        }

        internal static void Relay(State s, IPort p)
        {
            if (s.foyerRestartPacket == null) return;
            if (s.foyerRestartRemaining <= 0 && !p.Returning) { s.foyerRestartPacket = null; return; }
            if (p.Now < s.foyerRestartRetryAt) return;
            p.Broadcast(s.foyerRestartPacket);
            if (s.foyerRestartRemaining > 0) s.foyerRestartRemaining--;
            s.foyerRestartRetryAt = p.Now + 0.5f;
        }

        internal static void Receive(State s, IPort p, byte[] packet, PeerHandle from)
        {
            if (!p.Authorized(packet, from)) return;
            byte sequence = packet[6];
            if (sequence == 0 || (s.appliedFoyerRestartSequence != 0
                && unchecked((sbyte)(sequence - s.appliedFoyerRestartSequence)) <= 0)) return;
            s.appliedFoyerRestartSequence = sequence;
            p.ClearGate();
            p.Log("Host requested a coordinated return to the foyer.");
            if (p.ExistingFoyer)
            {
                p.RetireRecovery();
                p.Log("Return acknowledged in the existing foyer; native character entry retained.");
                return;
            }
            if (p.Started && BitConverter.ToUInt32(packet, 8) == p.Epoch) p.ApplyParadox();
            s.restartFlags.RequestFoyerRestart();
        }

        internal static void Tick(State s, IPort p)
        {
            p.TickGunslinger();
            Relay(s, p);
            if (s.recoveringIntoFoyer) p.TickRecovery();
            if (!s.restartFlags.FoyerRestartPending || !p.ReadyToEnter) return;
            s.restartFlags.ClearFoyerRequest();
            p.Enter();
        }
    }
}
