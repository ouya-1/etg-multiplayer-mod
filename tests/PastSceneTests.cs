using System;
using EtgMultiplayer;

public static class PastSceneTests
{
    public static int Checks;
    public static int Failures;

    public static void Check(bool condition, string name)
    {
        Checks++;
        if (!condition) { Failures++; Console.WriteLine("FAIL " + name); }
    }

    public static void Case(string name, Action action)
    {
        try { action(); }
        catch (Exception error)
        {
            Check(false, name + " unexpected " + error.GetType().Name + ": " + error.Message);
        }
    }

    public static PastSceneWire.Frame View(int flags)
    {
        return new PastSceneWire.Frame { Kind = PastSceneWire.View, Id = 1, Floor = 6, Sequence = 1,
            Visible = true, Values = new[] { 23f, 27f, -10f, 2f, 2f, 0.4f, 1f, 1f, 1f, 1f,
                1f, 1f, 1f, 1f, 1f, 0f, 1f, 0f, 1f, 0.5f, 1f, 0f, 1f, 0f, 0f, (float)flags } };
    }

    public static PastSceneWire.Frame Decode(PastSceneWire.Frame source)
    {
        PastSceneWire.Assembler assembler = new PastSceneWire.Assembler();
        PastSceneWire.Frame result = null;
        foreach (byte[] packet in PastSceneWire.Encode(source, WireProtocol.Revision))
        {
            Check(PastSceneWire.ValidPacket(packet, WireProtocol.Revision), "real codec valid envelope");
            PastSceneWire.Frame frame = assembler.Accept(packet);
            if (frame != null) result = frame;
        }
        return result;
    }

    public static void RunCodec()
    {
        for (int flags = 0; flags <= 63; flags++)
        {
            PastSceneWire.Frame result = Decode(View(flags));
            Check(result != null && result.Values.Length == 26 && result.Values[25] == flags,
                "View26 flags roundtrip " + flags);
            Check(result != null && result.Values[0] == 23f && result.Values[11] == 1f
                && result.Values[12] == 1f && result.Values[24] == 0f, "View existing fields preserved " + flags);
        }
        foreach (float invalid in new[] { -1f, 64f, 1.5f, float.NaN, float.PositiveInfinity })
        {
            PastSceneWire.Frame source = View(0);
            source.Values[25] = invalid;
            Check(Decode(source) == null, "invalid View flags rejected " + invalid);
        }
        PastSceneWire.Frame old = View(0);
        old.Values = new float[25];
        Check(Decode(old) == null, "View25 rejected by current codec");
        PastSceneWire.Frame fragmented = View(31);
        fragmented.Text = new string('x', 4096);
        byte[][] packets = PastSceneWire.Encode(fragmented, WireProtocol.Revision);
        Check(packets.Length > 1, "View fragmentation exercised");
        PastSceneWire.Assembler receiver = new PastSceneWire.Assembler();
        PastSceneWire.Frame complete = null;
        for (int index = packets.Length - 1; index >= 0; index--)
        {
            complete = receiver.Accept(packets[index]);
            Check(index == 0 || complete == null, "fragmented View not applied early");
        }
        Check(complete != null && complete.Values[25] == 31f, "fragmented View flags retained");
        Check(receiver.Accept(packets[0]) == null, "duplicate View ignored");
        fragmented.Sequence = 2;
        fragmented.Values[25] = 0f;
        foreach (byte[] packet in PastSceneWire.Encode(fragmented, WireProtocol.Revision))
        {
            PastSceneWire.Frame result = receiver.Accept(packet);
            if (result != null) complete = result;
        }
        Check(complete != null && complete.Values[25] == 0f, "newer View can clear flags");
        foreach (byte[] packet in packets) Check(receiver.Accept(packet) == null, "old View cannot restore hidden state");
        Check(Decode(new PastSceneWire.Frame { Kind = PastSceneWire.Player, Id = 10, Floor = 6,
            Sequence = 1, Values = new float[5], Text = "idle" }) != null, "non-Ark Player5 remains valid");
        Check(Decode(new PastSceneWire.Frame { Kind = PastSceneWire.End, Id = 40, Floor = 6,
            Sequence = 1, Source = "ArkController/Ark/held-gun" }) != null, "Ark visual End uses existing codec");
        foreach (float[] state in new[] { new[] { 1f, 0f }, new[] { 0f, 0f }, new[] { 0f, 1f } })
        {
            PastSceneWire.Frame world = Decode(new PastSceneWire.Frame { Kind = PastSceneWire.World, Id = 7,
                Floor = 6, Sequence = 1, Values = state });
            Check(world != null && world.Values[0] == state[0] && world.Values[1] == state[1], "World2 preserves active and destroy");
        }
        foreach (float[] state in new[] { new[] { 0f }, new[] { 0f, 2f }, new[] { 0f, 0.5f }, new[] { -1f, 0f } })
            Check(Decode(new PastSceneWire.Frame { Kind = PastSceneWire.World, Id = 7, Floor = 6,
                Sequence = 1, Values = state }) == null, "malformed World rejected");
    }
}
