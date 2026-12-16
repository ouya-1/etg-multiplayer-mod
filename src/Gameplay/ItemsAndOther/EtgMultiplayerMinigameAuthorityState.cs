using System;

namespace EtgMultiplayer
{
    public sealed class MinigameAuthorityState
    {
        public MinigameKind Kind { get; private set; }
        public byte Phase { get; private set; }
        public byte ControllerSlot { get; private set; }
        public byte SpectatorMask { get; private set; }
        public byte Round { get; private set; }
        public byte ConnectedMask { get; private set; }

        public bool IsActive { get { return Kind != MinigameKind.None; } }
        public bool IsController(byte slot) { return IsActive && slot == ControllerSlot; }
        public bool IsSpectator(byte slot) { return IsActive && (SpectatorMask & (1 << slot)) != 0; }

        public void Reset()
        {
            Kind = MinigameKind.None;
            Phase = 0;
            ControllerSlot = 0;
            SpectatorMask = 0;
            Round = 0;
            ConnectedMask = 0;
        }

        public void Apply(MinigameKind kind, byte phase, byte controllerSlot, byte spectatorMask,
            byte round, byte connectedMask)
        {
            Kind = kind;
            Phase = phase;
            ControllerSlot = controllerSlot;
            SpectatorMask = spectatorMask;
            Round = round;
            ConnectedMask = connectedMask;
        }

        public bool BeginPunchout(byte[] connectedSlots, int count, byte startSlot)
        {
            if (connectedSlots == null || count <= 0 || count > MinigameAuthorityWire.MaxSlots) return false;
            SortSlots(connectedSlots, count);
            Kind = MinigameKind.Punchout;
            Phase = 1;
            Round = 1;
            ControllerSlot = startSlot;
            SpectatorMask = 0;
            ConnectedMask = 0;
            for (int index = 0; index < count; index++)
            {
                ConnectedMask |= (byte)(1 << connectedSlots[index]);
                if (connectedSlots[index] != ControllerSlot)
                    SpectatorMask |= (byte)(1 << connectedSlots[index]);
            }
            return true;
        }

        public bool AdvanceController(byte[] connectedSlots, int count, byte phase)
        {
            if (!IsActive || Kind != MinigameKind.Punchout || connectedSlots == null || count <= 0) return false;
            SortSlots(connectedSlots, count);
            int current = -1;
            for (int index = 0; index < count; index++)
                if (connectedSlots[index] == ControllerSlot) { current = index; break; }
            if (current < 0) return false;
            ControllerSlot = connectedSlots[(current + 1) % count];
            Phase = phase;
            Round++;
            SpectatorMask = 0;
            ConnectedMask = 0;
            for (int index = 0; index < count; index++)
            {
                ConnectedMask |= (byte)(1 << connectedSlots[index]);
                if (connectedSlots[index] != ControllerSlot)
                    SpectatorMask |= (byte)(1 << connectedSlots[index]);
            }
            return true;
        }

        public void AdvanceTo(byte slot)
        {
            if (!IsActive || Kind != MinigameKind.Punchout) return;
            ControllerSlot = slot;
            ConnectedMask |= (byte)(1 << slot);
            SpectatorMask = 0;
            Round++;
        }

        public bool AcceptAction(byte slot, byte actionMask, byte round)
        {
            return IsActive && Kind == MinigameKind.Punchout && slot == ControllerSlot
                && round == Round && actionMask != 0
                && (actionMask & ~((1 << MinigameAuthorityWire.ActionCount) - 1)) == 0;
        }

        public void ApplyPhase(byte phase)
        {
            if (!IsActive || Kind != MinigameKind.Punchout) return;
            Phase = phase;
        }

        public void ApplySpectators(byte spectators)
        {
            if (!IsActive || Kind != MinigameKind.Punchout) return;
            SpectatorMask = (byte)(spectators & MinigameAuthorityWire.MaxSpectatorMask);
        }

        public void Clear()
        {
            Reset();
        }

        private static void SortSlots(byte[] slots, int count)
        {
            for (int index = 1; index < count; index++)
            {
                byte value = slots[index];
                int at = index - 1;
                while (at >= 0 && slots[at] > value) { slots[at + 1] = slots[at]; at--; }
                slots[at + 1] = value;
            }
        }
    }
}
