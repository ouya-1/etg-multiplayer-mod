using System;
using System.Collections.Generic;
using EtgMultiplayer;

public static class TreadnaughtPresentationWireTests
{
    public static TreadnaughtPresentationWire.Frame Frame(uint sequence)
    {
        var value = new TreadnaughtPresentationWire.Frame { Enemy = 0, Sequence = sequence,
            Particles = new[] { new TreadnaughtPresentationWire.Particle { Path = 123, Resource = 456, Component = 0, Flags = 7 } },
            Sprites = new[] { new TreadnaughtPresentationWire.Sprite { Id = 0, Collection = 12, Material = 34,
                Kind = TreadnaughtPresentationWire.Flyer, Frame = 2, Layer = 9, Flags = 15,
                X = 1.5f, Y = -2.5f, Z = 3.5f, Angle = 90, ScaleX = .25f, ScaleY = .75f,
                Height = 7, R = 11, G = 22, B = 33, A = 44 } }, PathCount = 1 };
        value.PathHash = TreadnaughtPresentationWire.PathsHash(value.Particles); return value;
    }
    public static void Run(Action<bool, string> check, byte revision)
    {
        byte[] bytes = TreadnaughtPresentationWire.Encode(Frame(1), revision);
        TreadnaughtPresentationWire.Frame frame;
        check(bytes.Length == 88 && TreadnaughtPresentationWire.TryRead(bytes, revision, out frame), "wire roundtrip");
        TreadnaughtPresentationWire.TryRead(bytes, revision, out frame);
        var part = frame.Sprites[0];
        check(frame.Enemy == 0 && part.Id == 0 && frame.Sequence == 1 && frame.PathCount == 1
            && frame.Particles[0].Path == 123 && frame.Particles[0].Resource == 456 && frame.Particles[0].Flags == 7,
            "zero owner/source identity and native particle flags");
        check(part.Collection == 12 && part.Material == 34 && part.Frame == 2 && part.Kind == 1 && part.Layer == 9
            && part.Flags == 15 && part.X == 1.5f && part.Y == -2.5f && part.Z == 3.5f && part.Angle == 90
            && part.ScaleX == .25f && part.ScaleY == .75f && part.Height == 7 && part.R == 11 && part.G == 22
            && part.B == 33 && part.A == 44, "wire exact sprite resource pose layer color");
        for (int size = 0; size < bytes.Length; size++)
        { byte[] shortPacket = new byte[size]; Array.Copy(bytes, shortPacket, size); check(!TreadnaughtPresentationWire.Valid(shortPacket, revision), "wire strict length " + size); }
        byte[] longPacket = new byte[bytes.Length + 1]; Array.Copy(bytes, longPacket, bytes.Length);
        check(!TreadnaughtPresentationWire.Valid(longPacket, revision), "wire trailing rejected");
        foreach (int at in new[] { 0, 4, 5, 6, 7, 14, 15, 16, 20, 22, 23, 31, 85, 86, 87 })
        {
            byte[] bad = (byte[])bytes.Clone(); bad[at] ^= 0x40;
            check(!TreadnaughtPresentationWire.Valid(bad, revision), "wire header/reserved " + at);
        }
        var invalid = Frame(0); check(!TreadnaughtPresentationWire.ValidFrame(invalid), "wire zero sequence rejected");
        Action<TreadnaughtPresentationWire.Sprite>[] mutations = {
            p => p.Collection = 0, p => p.Material = 0, p => p.Kind = 3, p => p.Layer = 32, p => p.Flags = 16,
            p => p.X = float.NaN, p => p.Y = float.PositiveInfinity, p => p.Z = -10001,
            p => p.Angle = 361, p => p.ScaleX = 17, p => p.ScaleY = float.NaN, p => p.Height = 129
        };
        foreach (var change in mutations) { invalid = Frame(1); change(invalid.Sprites[0]); check(!TreadnaughtPresentationWire.ValidFrame(invalid), "wire invalid sprite field"); }
        invalid = Frame(1); invalid.Sprites = new[] { invalid.Sprites[0], invalid.Sprites[0] };
        check(!TreadnaughtPresentationWire.ValidFrame(invalid), "wire duplicate sprite");
        foreach (Action<TreadnaughtPresentationWire.Particle> change in new Action<TreadnaughtPresentationWire.Particle>[] {
            p => p.Path = 0, p => p.Resource = 0, p => p.Component = 24, p => p.Flags = 8 })
        { invalid = Frame(1); change(invalid.Particles[0]); invalid.PathHash = TreadnaughtPresentationWire.PathsHash(invalid.Particles); check(!TreadnaughtPresentationWire.ValidFrame(invalid), "wire invalid particle"); }
        invalid = Frame(1); invalid.Particles = new[] { invalid.Particles[0], invalid.Particles[0] }; invalid.PathCount = 2;
        invalid.PathHash = TreadnaughtPresentationWire.PathsHash(invalid.Particles);
        check(!TreadnaughtPresentationWire.ValidFrame(invalid), "wire duplicate particle");
        invalid = Frame(1); invalid.PathCount = 2; check(!TreadnaughtPresentationWire.ValidFrame(invalid), "wire path count bound");
        var full = Frame(1); full.Particles = new TreadnaughtPresentationWire.Particle[24]; full.PathCount = 24;
        for (int i = 0; i < 24; i++) full.Particles[i] = new TreadnaughtPresentationWire.Particle { Path = (uint)i + 1, Resource = 1 };
        full.PathHash = TreadnaughtPresentationWire.PathsHash(full.Particles); full.Sprites = new TreadnaughtPresentationWire.Sprite[8];
        for (int i = 0; i < 8; i++) { full.Sprites[i] = Frame(1).Sprites[0]; full.Sprites[i].Id = (uint)i; }
        check(TreadnaughtPresentationWire.Encode(full, revision).Length == 728, "wire maximum complete snapshot");
        full.Sprites = new TreadnaughtPresentationWire.Sprite[9]; check(!TreadnaughtPresentationWire.ValidFrame(full), "wire sprite capacity");
        full = Frame(1); full.Particles = new TreadnaughtPresentationWire.Particle[25]; check(!TreadnaughtPresentationWire.ValidFrame(full), "wire particle capacity");
        var replay = new TreadnaughtPresentationWire.Replay();
        check(replay.Accept(Frame(uint.MaxValue), 10, false) && replay.Accept(Frame(1), 10.1f, false), "replay wrap");
        check(!replay.Accept(Frame(1), 10.2f, false), "replay duplicate no lifetime refresh");
        check(!replay.Accept(Frame(uint.MaxValue), 10.2f, false), "replay reorder rejected");
        check(!replay.Accept(Frame(2), 10.2f, true), "replay tombstone");
        check(!replay.Accept(Frame(2), float.NaN, false) && !replay.Accept(Frame(2), 9, false), "replay invalid/backward clock");
        check(TreadnaughtPresentationWire.Fresh(10, 10.3f) && !TreadnaughtPresentationWire.Fresh(10, 10.36f)
            && !TreadnaughtPresentationWire.Fresh(10, 9), "replay stale");
        var end = Frame(2); end.Sprites = new TreadnaughtPresentationWire.Sprite[0]; end.Particles[0].Flags = 0;
        check(replay.Accept(end, 11, false) && !replay.Accept(Frame(1), 12, false), "replay end keeps watermark");
        replay.Clear();
        for (ushort i = 0; i < 32; i++) { var owner = Frame(1); owner.Enemy = i; check(replay.Accept(owner, 1, false), "replay owner " + i); }
        var overflow = Frame(1); overflow.Enemy = 32;
        check(!replay.Accept(overflow, 1, false), "replay owner bound");
        replay.Remove(0); check(replay.Accept(overflow, 1, false), "replay drop");
        replay.Clear(); check(replay.Accept(Frame(1), 0, false), "replay clear");
    }
}
