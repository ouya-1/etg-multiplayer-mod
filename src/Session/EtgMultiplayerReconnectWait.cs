using System;
using UnityEngine;

namespace EtgMultiplayer
{
    // One host decision for one missing participant on this floor. A subsequent outage never opts in.
    internal sealed class ReconnectWait
    {
        internal interface IHost
        {
            bool WaitClient { get; }
            int ActiveWaitFloor();
            bool WaitTargetDone(object target, int floor);
            PlayerController PrepareWaitInput(ref GameObject clock);
            void LockWaitInput(GameObject clock, PlayerController player);
            void UnlockWaitInput(GameObject clock, PlayerController player);
            void AdvanceWaitRevision();
            void BroadcastWaitDecision();
            bool DrawWaitOverlay(ReconnectWait wait);
        }

        public const string InputKey = "etgm-reconnect-wait";
        public PlayerController LockedPlayer { get; private set; }
        public byte Slot { get; private set; } // 0 = continue; host is never a wait target
        private int floor;
        private object target;
        private GameObject clock;

        private void Set(IHost host, byte slot, int generation)
        {
            if (Slot == slot && (slot == 0 || floor == generation)) return;
            Slot = slot;
            floor = generation;
            if (slot == 0)
            {
                target = null;
                host.UnlockWaitInput(clock, LockedPlayer);
                LockedPlayer = null;
            }
            else
            {
                LockedPlayer = host.PrepareWaitInput(ref clock);
                host.LockWaitInput(clock, LockedPlayer);
            }
            if (!host.WaitClient) host.AdvanceWaitRevision();
        }

        internal void PauseFor(IHost host, object seat, byte slot, int generation)
        {
            target = seat;
            Set(host, slot, generation);
        }

        public void Clear(IHost host) { Set(host, 0, 0); }

        public void Tick(IHost host)
        {
            if (Slot == 0) return;
            bool done = host.ActiveWaitFloor() != floor;
            if (!done && !host.WaitClient) done = host.WaitTargetDone(target, floor);
            if (!done) return;
            Clear(host);
            if (!host.WaitClient) host.BroadcastWaitDecision();
        }

        // Roster admission already checks the host, wire session, epoch and revision.
        // Generation applies to both wait and continue, including slot zero.
        public void Accept(IHost host, byte[] packet)
        {
            int generation = BitConverter.ToUInt16(packet, 22);
            if (generation != 0 && generation == host.ActiveWaitFloor()) Set(host, packet[16], generation);
        }

        public bool Draw(IHost host) { return host.DrawWaitOverlay(this); }
    }
}
