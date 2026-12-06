using System;
using EtgMultiplayer;

public static class PastSceneWireTests
{
    private static int checks;
    private static void Check(bool condition, string name)
    {
        checks++;
        if (!condition) throw new Exception(name);
    }

    private static PastSceneWire.Frame Complete(PastSceneWire.Frame frame)
    {
        PastSceneWire.Assembler assembler = new PastSceneWire.Assembler();
        PastSceneWire.Frame decoded = null;
        byte[][] packets = PastSceneWire.Encode(frame, WireProtocol.Revision);
        for (int fragment = packets.Length - 1; fragment >= 0; fragment--)
        {
            Check(PastSceneWire.ValidPacket(packets[fragment], WireProtocol.Revision), "valid fragment " + fragment);
            Check(packets[fragment].Length + WireProtocol.EnvelopeSize <= WireProtocol.DatagramBudget, "datagram budget");
            decoded = assembler.Accept(packets[fragment]);
            Check(fragment == 0 || decoded == null, "partial frame never visible");
        }
        Check(decoded != null, "complete frame");
        Check(assembler.Accept(packets[0]) == null, "duplicate frame");
        return decoded;
    }

    private static PastSceneWire.Frame Frame(byte kind, int values)
    {
        return new PastSceneWire.Frame { Kind = kind, Id = 73, Sequence = 15, Floor = 7,
            Visible = true, Layer = 23, SortingLayer = 137, SortingOrder = -12, Source = "真实场景/来源",
            Text = "主机实际对白", Values = new float[values] };
    }

    public static int Main()
    {
        try
        {
            Run();
            return 0;
        }
        catch (Exception error)
        {
            Console.Error.WriteLine("PastSceneWireTests FAIL checks=" + checks + " " + error.GetType().Name + ": " + error.Message);
            return 1;
        }
    }

    private static void Run()
    {
        Check(WireProtocol.ScopeOf(PastSceneWire.Message) == WireProtocol.ScopeRun, "scene is run scoped");
        Check(WireProtocol.ScopeOf(PastSceneWire.MsgPastSceneControl) == WireProtocol.ScopeRun, "control is run scoped");
        Check(!PastSceneWire.ValidPacket(null, WireProtocol.Revision), "null packet");
        Check(!PastSceneWire.ValidPacket(new byte[27], WireProtocol.Revision), "short packet");
        byte[] kinds = { PastSceneWire.View, PastSceneWire.Label, PastSceneWire.Dialogue, PastSceneWire.Warp,
            PastSceneWire.FloorBreak, PastSceneWire.Outcome, PastSceneWire.Clockhair, PastSceneWire.End,
            PastSceneWire.Credits, PastSceneWire.Door, PastSceneWire.Camera, PastSceneWire.Rigidbody,
            PastSceneWire.Fog, PastSceneWire.World, PastSceneWire.Tunnel, PastSceneWire.PitTiles, PastSceneWire.Player };
        int[] lengths = { 26, 6, 4, 3, 2, 6, 8, 0, 8, 2, 21, 6, 3, 2, 23, 5, 5 };
        for (int index = 0; index < kinds.Length; index++)
        {
            PastSceneWire.Frame source = Frame(kinds[index], lengths[index]);
            byte expectedOpcode = PastSceneWire.IsControl(source.Kind) ? PastSceneWire.MsgPastSceneControl : PastSceneWire.Message;
            byte[][] encoded = PastSceneWire.Encode(source, WireProtocol.Revision);
            Check(encoded.Length > 0 && encoded[0][4] == expectedOpcode, "opcode split " + source.Kind);
            PastSceneWire.Frame decoded = Complete(source);
            Check(decoded.Kind == source.Kind && decoded.Id == source.Id && decoded.Sequence == source.Sequence
                && decoded.Floor == 7, "identity " + source.Kind);
            Check(decoded.Source == source.Source && decoded.Text == source.Text, "UTF8 " + source.Kind);
            Check(decoded.Layer == 23 && decoded.SortingLayer == 137 && decoded.SortingOrder == -12, "render identity");
        }
        PastSceneWire.Frame mesh = Frame(PastSceneWire.Mesh, 9);
        mesh.Vertices = new float[480 * 3];
        mesh.Uv = new float[480 * 2];
        mesh.Uv2 = new float[480 * 2];
        mesh.Normals = new float[480 * 3];
        mesh.Colors = new byte[480 * 4];
        mesh.Triangles = new[] { new[] { 0, 1, 2 }, new[] { 477, 478, 479 } };
        mesh.Materials = new[] { new PastSceneWire.MaterialState { Shader = "Brave/PlayerShaderEevee", Texture = "ship_atlas",
            Keywords = new[] { "BRIGHTNESS_CLAMP_ON" }, Properties = new[] {
                new PastSceneWire.Property { Name = "_PositionX", Type = 0, Values = new[] { 12.75f } },
                new PastSceneWire.Property { Name = "_LocalTime", Type = 1, Values = new[] { 1f, 2f, 3f, 4f } },
                new PastSceneWire.Property { Name = "_EeveeTex", Type = 2, Texture = "cosmic" } } },
            new PastSceneWire.MaterialState { Shader = "Brave/LitTk2dCustomFalloff", Texture = "eyes_atlas" } };
        mesh.Vertices[1439] = -19.25f; mesh.Uv[957] = 0.375f; mesh.Uv2[953] = -0.25f; mesh.Normals[1438] = 0.75f; mesh.Colors[1919] = 23;
        PastSceneWire.Frame captured = Complete(mesh);
        Check(captured.Vertices[1439] == -19.25f && captured.Uv[957] == 0.375f && captured.Normals[1438] == 0.75f, "final geometry");
        Check(captured.Colors[1919] == 23 && captured.Triangles[1][2] == 479, "color and indices");
        Check(captured.Uv2[953] == -0.25f, "portal UV2");
        Check(captured.Materials[0].Properties[0].Values[0] == 12.75f
            && captured.Materials[0].Properties[1].Values[3] == 4f
            && captured.Materials[0].Properties[2].Texture == "cosmic", "material actual values");
        mesh.Triangles[0][2] = 480;
        byte[][] invalid = PastSceneWire.Encode(mesh, WireProtocol.Revision);
        PastSceneWire.Assembler invalidAssembler = new PastSceneWire.Assembler();
        foreach (byte[] packet in invalid) Check(invalidAssembler.Accept(packet) == null, "out of range index rejected");
        mesh.Triangles[0][2] = 2;
        mesh.Values[2] = float.NaN;
        invalid = PastSceneWire.Encode(mesh, WireProtocol.Revision);
        invalidAssembler = new PastSceneWire.Assembler();
        foreach (byte[] packet in invalid) Check(invalidAssembler.Accept(packet) == null, "nonfinite rejected");
        PastSceneWire.Frame particles = Frame(PastSceneWire.Particles, 9);
        particles.Vertices = new[] { 11f, 12f, 13f, 1.25f, 73f, 5f, 2.75f, 65535f, 137f, 2f };
        particles.Colors = new byte[] { 13, 29, 51, 193 };
        particles.Materials = new[] { new PastSceneWire.MaterialState { Shader = "Brave/ParticleLit", Texture = "portal_atlas" } };
        captured = Complete(particles);
        Check(captured.Vertices[6] == 2.75f && captured.Vertices[7] == 65535f && captured.Colors[3] == 193, "particle lifetime seed RGBA");
        foreach (int offset in new[] { 0, 4, 6, 7, 8, 18, 20, 22, 24 })
        {
            byte[] packet = PastSceneWire.Encode(Frame(PastSceneWire.End, 0), WireProtocol.Revision)[0];
            packet[offset] = offset == 8 ? (byte)0 : (byte)(packet[offset] + 1);
            Check(!PastSceneWire.ValidPacket(packet, WireProtocol.Revision), "header " + offset);
        }
        PastSceneWire.Frame earlier = Frame(PastSceneWire.Warp, 3);
        earlier.Sequence = uint.MaxValue;
        PastSceneWire.Assembler ordered = new PastSceneWire.Assembler();
        Check(ordered.Accept(PastSceneWire.Encode(earlier, WireProtocol.Revision)[0]) != null, "initial sequence");
        earlier.Sequence = 1;
        Check(ordered.Accept(PastSceneWire.Encode(earlier, WireProtocol.Revision)[0]) != null, "wrap ordering");
        earlier.Sequence = uint.MaxValue;
        Check(ordered.Accept(PastSceneWire.Encode(earlier, WireProtocol.Revision)[0]) == null, "old sequence");
        ordered.Clear();
        Check(ordered.Accept(PastSceneWire.Encode(earlier, WireProtocol.Revision)[0]) != null, "reset sequence");
        PastSceneWire.Frame seqTrans = Frame(PastSceneWire.SequentialTransition, 20);
        seqTrans.Visible = true;
        seqTrans.Source = "fs_pilot";
        seqTrans.Text = "Pilot";
        seqTrans.Values = new[] { 1f, 0f, 2f, 2.4f };
        Check(PastSceneWire.IsControl(PastSceneWire.SequentialTransition), "SequentialTransition is control frame");
        PastSceneWire.Frame seqOut = Complete(seqTrans);
        Check(seqOut != null && seqOut.Kind == PastSceneWire.SequentialTransition && seqOut.Visible
            && seqOut.Source == "fs_pilot" && seqOut.Text == "Pilot"
            && seqOut.Values.Length == 4 && seqOut.Values[0] == 1f && seqOut.Values[2] == 2f,
            "SequentialTransition roundtrip");
        Console.WriteLine("PastSceneWireTests PASS " + checks);
    }
}
