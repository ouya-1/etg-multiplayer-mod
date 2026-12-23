using System;
using EtgMultiplayer;

class PressureDoorWireTests
{
    const uint Magic = 0x4D475445;
    const byte Protocol = 112;
    static int checks;
    static void Check(bool condition, string name)
    {
        checks++;
        if (!condition)
        {
            Console.WriteLine("FAIL: " + name);
            Environment.Exit(1);
        }
    }
    static PressureDoorEvent Event(bool request)
    {
        return new PressureDoorEvent { DoorId = 123, Sequence = uint.MaxValue,
            Slot = (byte)(request ? 2 : 0), DoorX = -10.25f, DoorY = 52.5f, PlateX = -8f, PlateY = 48.5f };
    }
    static void Reject(byte[] packet, bool request, string name)
    {
        PressureDoorEvent parsed;
        Check(!PressureDoorWire.TryRead(packet, Magic, Protocol, request, out parsed), name);
        Check(parsed.DoorId == 0 && parsed.Sequence == 0 && parsed.PlateX == 0,
            "failure exposes no partial event: " + name);
    }
    static void Main()
    {
        foreach (bool request in new[] { true, false })
        {
            var input = Event(request);
            byte[] packet = PressureDoorWire.Build(Magic, Protocol, request, input);
            PressureDoorEvent parsed;
            Check(packet.Length == 40, "exact packet length");
            Check(PressureDoorWire.TryRead(packet, Magic, Protocol, request, out parsed), "roundtrip");
            Check(parsed.DoorId == input.DoorId && parsed.Sequence == input.Sequence && parsed.Slot == input.Slot
                && parsed.DoorX == input.DoorX && parsed.DoorY == input.DoorY
                && parsed.PlateX == input.PlateX && parsed.PlateY == input.PlateY
                && parsed.Held == input.Held, "all fields preserved");
            Check(packet[24] == (request ? 6 : 5) && packet[25] == 8, "direction and object kind");
            Reject(packet, !request, "opposite direction");
            Reject(null, request, "null");
            for (int length = 0; length <= 41; length++)
            {
                if (length == 40) continue;
                byte[] wrong = new byte[length];
                Array.Copy(packet, wrong, Math.Min(length, packet.Length));
                Reject(wrong, request, "length " + length);
            }
            foreach (int offset in new[] { 0, 4, 6, 7, 24, 25, 27, 36, 37, 38, 39 })
            {
                byte[] wrong = (byte[])packet.Clone();
                wrong[offset] ^= 1;
                Reject(wrong, request, "header or reserved byte " + offset);
            }
            for (int held = 0; held <= 255; held++)
            {
                byte[] changed = (byte[])packet.Clone();
                changed[26] = (byte)held;
                bool valid = request ? held == 0 : held <= 1;
                bool accepted = PressureDoorWire.TryRead(changed, Magic, Protocol, request, out parsed);
                Check(accepted == valid, "hold domain " + held);
                if (accepted) Check(parsed.Held == (held == 1), "hold flag preserved");
                else Check(parsed.DoorId == 0 && !parsed.Held, "bad hold exposes no partial event");
            }
            var heldInput = input;
            heldInput.Held = true;
            if (request)
            {
                bool threw = false;
                try { PressureDoorWire.Build(Magic, Protocol, true, heldInput); }
                catch (ArgumentException) { threw = true; }
                Check(threw, "request cannot assert host hold");
            }
            else
            {
                byte[] heldPacket = PressureDoorWire.Build(Magic, Protocol, false, heldInput);
                Check(heldPacket[26] == 1
                    && PressureDoorWire.TryRead(heldPacket, Magic, Protocol, false, out parsed)
                    && parsed.Held, "held state builder roundtrip");
            }
            foreach (int offset in new[] { 16, 20, 28, 32 })
                foreach (float invalid in new[] { float.NaN, float.PositiveInfinity, float.NegativeInfinity })
                {
                    byte[] wrong = (byte[])packet.Clone();
                    Array.Copy(BitConverter.GetBytes(invalid), 0, wrong, offset, 4);
                    Reject(wrong, request, "nonfinite coordinate at " + offset);
                }
            foreach (int offset in new[] { 8, 12 })
            {
                byte[] wrong = (byte[])packet.Clone();
                Array.Clear(wrong, offset, 4);
                Reject(wrong, request, "zero identity or sequence");
            }
            byte[] negativeId = (byte[])packet.Clone();
            Array.Copy(BitConverter.GetBytes(-1), 0, negativeId, 8, 4);
            Reject(negativeId, request, "negative door id");
            for (int slot = 0; slot <= 255; slot++)
            {
                byte[] changed = (byte[])packet.Clone();
                changed[5] = (byte)slot;
                bool valid = request ? slot >= 1 && slot <= 3 : slot == 0;
                Check(PressureDoorWire.TryRead(changed, Magic, Protocol, request, out parsed) == valid,
                    "slot domain " + slot);
            }
            foreach (int bad in new[] { 0, 1, 2, 3, 4, 5 })
            {
                var invalid = input;
                if (bad == 0) invalid.DoorId = 0;
                if (bad == 1) invalid.Sequence = 0;
                if (bad == 2) invalid.Slot = 255;
                if (bad == 3) invalid.PlateX = float.NaN;
                if (bad == 4) invalid.DoorY = float.PositiveInfinity;
                if (bad == 5) invalid.PlateY = float.NegativeInfinity;
                bool threw = false;
                try { PressureDoorWire.Build(Magic, Protocol, request, invalid); }
                catch (ArgumentException) { threw = true; }
                Check(threw, "builder rejects invalid input " + bad);
            }
        }
        Console.WriteLine("checks=" + checks + " failures=0 nativeUnityExecution=false adapterInstalled=false");
    }
}
