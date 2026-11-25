using System;
using EtgMultiplayer;
using UnityEngine;

internal static class PlayerDownwellAfterImageWireTests
{
    private static int checks, failures;
    private static void Check(bool value, string name)
    { checks++; if (!value) { failures++; Console.WriteLine("FAIL " + name); } }

    private static PlayerDownwellAfterImageWire.Frame Sample()
    {
        return new PlayerDownwellAfterImageWire.Frame { Slot = 2, Character = 3, Ship = 0, Layer = 17,
            Source = 5, Instance = 17, Generation = 3, Sequence = 29, SourceTick = 31,
            Flags = PlayerDownwellAfterImageWire.Alive | PlayerDownwellAfterImageWire.Visible | PlayerDownwellAfterImageWire.Active,
            Sprite = 101, Material = 1, CollectionGuid = "f611ca19483f2cb4f87fcf5ae901d94c",
            Shader = "Brave/Internal/DownwellAfterImage", RenderQueue = 3000, SortingLayer = 1, SortingOrder = 2,
            Position = new Vector3(1.25f, -2f, -3.75f), Euler = new Vector3(0f, 0f, 45f),
            TransformScale = new Vector3(1f, 1f, 1f), SpriteScale = new Vector3(1f, -2f, 1f), Height = -2f,
            Remaining = 0.21f, Lifetime = 0.3f, Opacity = 0.7312345f, Emission = 100.125f,
            EmissiveColorPower = 7.25f, PerpendicularValue = 1f,
            Color = new Color(0.3f, 0.4f, 0.5f, 0.6f), DashColor = new Color(1f, 0f, 0f, 1f),
            OverrideColor = new Color(1f, 1f, 1f, 0f), TextureScale = new Vector2(1f, 1f), TextureOffset = new Vector2(0.25f, 0.5f) };
    }

    public static int Main()
    {
        PlayerDownwellAfterImageWire.Frame source = Sample();
        byte[] state = PlayerDownwellAfterImageWire.Encode(source, 255, false);
        Check(state != null && state[4] == 0xC8 && PlayerDownwellAfterImageWire.Valid(state, 255),
            "fixed state opcode and packet shape");
        PlayerDownwellAfterImageWire.Frame decoded = PlayerDownwellAfterImageWire.ReadValidated(state);
        Check(decoded.Slot == source.Slot && decoded.Source == source.Source && decoded.Instance == source.Instance
            && decoded.Generation == source.Generation && decoded.CollectionGuid == source.CollectionGuid
            && decoded.Shader == source.Shader && decoded.Sprite == source.Sprite && decoded.Material == source.Material,
            "source, reused native identity, and exact collection binding survive");
        Check(decoded.Position.z == source.Position.z && decoded.SpriteScale.y == source.SpriteScale.y
            && decoded.Height == source.Height && decoded.PerpendicularValue == source.PerpendicularValue
            && decoded.SortingOrder == source.SortingOrder, "captured world z and rendering pose survive without depth recalc");
        Check(BitConverter.ToInt32(state, 112) == BitConverter.ToInt32(BitConverter.GetBytes(source.Opacity), 0)
            && BitConverter.ToInt32(state, 116) == BitConverter.ToInt32(BitConverter.GetBytes(source.Emission), 0)
            && decoded.Opacity == source.Opacity && decoded.Emission == source.Emission,
            "shader float values remain bit-exact");
        byte[] lifecycle = PlayerDownwellAfterImageWire.Encode(source, 255, true);
        Check(lifecycle[4] == 0x24 && PlayerDownwellAfterImageWire.Valid(lifecycle, 255),
            "fixed reliable lifecycle opcode and packet shape");
        source.Flags = PlayerDownwellAfterImageWire.Alive | PlayerDownwellAfterImageWire.ControllerAlive;
        byte[] hidden = PlayerDownwellAfterImageWire.Encode(source, 255, true);
        Check(PlayerDownwellAfterImageWire.Valid(hidden, 255) && PlayerDownwellAfterImageWire.ReadValidated(hidden).Flags == source.Flags,
            "pool-hidden remains a live sprite, not destroyed");
        source.Flags = PlayerDownwellAfterImageWire.Alive | PlayerDownwellAfterImageWire.Visible | PlayerDownwellAfterImageWire.Active;
        byte[] frozen = PlayerDownwellAfterImageWire.Encode(source, 255, true);
        Check(PlayerDownwellAfterImageWire.Valid(frozen, 255) && PlayerDownwellAfterImageWire.ReadValidated(frozen).Flags == source.Flags,
            "controller end can preserve a visible frozen shadow");
        source.Flags = PlayerDownwellAfterImageWire.NativeDestroyed;
        byte[] destroyed = PlayerDownwellAfterImageWire.Encode(source, 255, true);
        Check(PlayerDownwellAfterImageWire.Valid(destroyed, 255)
            && PlayerDownwellAfterImageWire.ReadValidated(destroyed).Flags == PlayerDownwellAfterImageWire.NativeDestroyed,
            "Unity-destroyed sprite is distinct from controller OnDestroy and pool inactivity");
        Check(!PlayerDownwellAfterImageWire.Valid(state, 254), "negotiated wire revision checked");
        state[4] = 0xC5;
        Check(!PlayerDownwellAfterImageWire.Valid(state, 255), "retired C5 never accepted");
        state = PlayerDownwellAfterImageWire.Encode(Sample(), 255, false); state[7] = 0;
        Check(!PlayerDownwellAfterImageWire.Valid(state, 255), "collection guid required");
        state = PlayerDownwellAfterImageWire.Encode(Sample(), 255, false);
        Buffer.BlockCopy(BitConverter.GetBytes(float.NaN), 0, state, 112, 4);
        Check(!PlayerDownwellAfterImageWire.Valid(state, 255), "nonfinite shader float rejected");
        Console.WriteLine("PLAYER-DOWNWELL-AFTERIMAGE checks=" + checks + " failures=" + failures);
        return failures == 0 ? 0 : 1;
    }
}
