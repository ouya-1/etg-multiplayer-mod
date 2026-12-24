using System;
using System.Collections;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using Dungeonator;
using EtgMultiplayer;
using UnityEngine;

public sealed partial class RuntimeSmokeTests
{
    private static byte[] ViewportMessage(byte slot, Guid process, uint sequence, Rect bounds)
    {
        var packet = new byte[44];
        PickupStaticCall("BuildPlayerViewport", slot, process, sequence, bounds, packet);
        return packet;
    }

    private void TestRemoteViewport(AIActor enemy, SpeculativeRigidbody body, UdpClient sender, IDictionary connections)
    {
        object peer = connections[(IPEndPoint)sender.Client.LocalEndPoint];
        Guid process = Guid.NewGuid();
        SetField(peer, "processIdentity", process);
        Rect bounds = new Rect(body.UnitCenter.x - 11f, body.UnitCenter.y - 6f, 24f, 12f);
        byte[] packet = ViewportMessage(1, process, 4, bounds);
        Check(IsComplete(packet) && packet.Length == 44 && (bool)PickupStaticCall("IsWorldPayload", (byte)0x7B),
            "player viewports have a fixed bounded layout inside the session/floor envelope");
        byte[] invalid = (byte[])packet.Clone();
        Put(invalid, 28, BitConverter.GetBytes(float.NaN));
        Check(!IsComplete(invalid), "non-finite camera bounds are rejected before use");
        invalid = (byte[])packet.Clone();
        Put(invalid, 36, BitConverter.GetBytes(bounds.xMin));
        Check(!IsComplete(invalid), "zero-width viewports cannot enter the target cache");
        invalid = (byte[])packet.Clone();
        Put(invalid, 40, BitConverter.GetBytes(bounds.yMin + 1000f));
        Check(!IsComplete(invalid), "unbounded gameplay rectangles are rejected");
        invalid = (byte[])packet.Clone();
        Put(invalid, 8, Guid.Empty.ToByteArray());
        Check(!IsComplete(invalid), "viewport reports require a concrete process identity");
        invalid = new byte[45];
        Array.Copy(packet, invalid, packet.Length);
        byte[] truncated = new byte[43];
        Array.Copy(packet, truncated, truncated.Length);
        Check(!IsComplete(invalid) && !IsComplete(truncated), "viewport reports reject an extended or truncated wire layout");
        invalid = (byte[])packet.Clone();
        invalid[7] ^= 1;
        Check(!IsComplete(invalid), "viewport reports require the exact protocol revision");

        SendThroughModSocket(sender, WorldEnvelope(packet, 556, 1));
        object view = GateValue<object>(peer, "viewport");
        Check(view != null && GateValue<Rect>(view, "bounds") == bounds,
            "a real UDP viewport report is retained for its assigned participant");
        if (view == null) return;
        SendThroughModSocket(sender, WorldEnvelope(ViewportMessage(2, process, 5, bounds), 556, 1));
        Check(ReferenceEquals(view, GateValue<object>(peer, "viewport")),
            "a viewport cannot claim another participant's slot");
        SendThroughModSocket(sender, WorldEnvelope(ViewportMessage(1, Guid.NewGuid(), 5, bounds), 556, 1));
        Check(ReferenceEquals(view, GateValue<object>(peer, "viewport")),
            "a previous or unknown process cannot publish this participant's camera");
        SendThroughModSocket(sender, WorldEnvelope(ViewportMessage(1, process, 5, bounds), 555, 1));
        SendThroughModSocket(sender, WorldEnvelope(ViewportMessage(1, process, 5, bounds), 556, 2));
        Check(ReferenceEquals(view, GateValue<object>(peer, "viewport")),
            "old-session and other-floor cameras cannot replace the active viewport");
        SendThroughModSocket(sender, WorldEnvelope(packet, 556, 1));
        SendThroughModSocket(sender, WorldEnvelope(ViewportMessage(1, process, 3, bounds), 556, 1));
        Check(ReferenceEquals(view, GateValue<object>(peer, "viewport")),
            "duplicate and late camera reports cannot refresh or roll back the viewport sample");
        using (UdpClient stranger = NewTestSocket())
            SendThroughModSocket(stranger, WorldEnvelope(ViewportMessage(1, process, 5, bounds), 556, 1));
        Check(ReferenceEquals(view, GateValue<object>(peer, "viewport")),
            "an unassigned UDP endpoint cannot replace another player's viewport");
        SetField(peer, "recoveryRequired", true);
        SendThroughModSocket(sender, WorldEnvelope(ViewportMessage(1, process, 5, bounds), 556, 1));
        SetField(peer, "recoveryRequired", false);
        Check(ReferenceEquals(view, GateValue<object>(peer, "viewport")),
            "a recovering participant cannot publish a default new-process camera");

        TeleportBehavior teleport = new TeleportBehavior { AllowCrossRoomTeleportation = true };
        FieldInfo actorField = (FieldInfo)typeof(EtgMultiplayerPlugin).GetField("NativeBehaviorActor", PickupStatic).GetValue(null);
        actorField.SetValue(teleport, enemy);
        Vector3 normal = BraveUtility.ViewportToWorldpoint(Vector2.zero, ViewportType.Gameplay);
        Vector3 nativeCamera = BraveUtility.ViewportToWorldpoint(Vector2.zero, ViewportType.Camera);
        object previous = null;
        EtgMultiplayerPlugin.EnemyViewportPrefix(teleport, ref previous);
        try
        {
            Check((Vector2)BraveUtility.ViewportToWorldpoint(Vector2.zero, ViewportType.Gameplay) == bounds.min
                && (Vector2)BraveUtility.ViewportToWorldpoint(Vector2.one, ViewportType.Gameplay) == bounds.max,
                "native enemy gameplay queries use the target client's actual rectangle within the scope");
            Check(BraveUtility.ViewportToWorldpoint(Vector2.zero, ViewportType.Camera) == nativeCamera,
                "remote gameplay queries never move or replace the host's real camera");
            Check(EtgMultiplayerPlugin.EnemyTeleportPlayerBody(GameManager.Instance.PrimaryPlayer) == body
                && EtgMultiplayerPlugin.EnemyTeleportPlayerBody(enemy) == enemy.specRigidbody,
                "respawn player bounds use the target proxy without replacing the enemy's own body");
            RoomHandler other = null;
            foreach (RoomHandler room in GameManager.Instance.Dungeon.data.rooms)
                if (room != enemy.ParentRoom) { other = room; break; }
            IntVector2? cell = other.GetRandomAvailableCell(IntVector2.One, CellTypes.FLOOR);
            Check(cell.HasValue && GameManager.Instance.Dungeon.data.GetAbsoluteRoomFromPosition(cell.Value) == enemy.ParentRoom,
                "cross-room teleport sampling uses the target room instead of the queried host room");
            Check(!other.GetRandomAvailableCell(IntVector2.One, CellTypes.FLOOR, false,
                delegate(IntVector2 point) { return false; }).HasValue,
                "redirected native cell sampling still respects the original collider validator");
            enemy.OverrideTarget = GameManager.Instance.PrimaryPlayer.specRigidbody;
            object nested = null;
            EtgMultiplayerPlugin.EnemyViewportPrefix(teleport, ref nested);
            try
            {
                Check(BraveUtility.ViewportToWorldpoint(Vector2.zero, ViewportType.Gameplay) == normal,
                    "a nested local-target operation uses the unmodified native viewport");
            }
            finally
            {
                EtgMultiplayerPlugin.EnemyViewportFinalizer(null, nested);
                enemy.OverrideTarget = body;
            }
            Check((Vector2)BraveUtility.ViewportToWorldpoint(Vector2.zero, ViewportType.Gameplay) == bounds.min,
                "nested scope cleanup restores the outer remote viewport");
        }
        finally { EtgMultiplayerPlugin.EnemyViewportFinalizer(null, previous); }
        Check(BraveUtility.ViewportToWorldpoint(Vector2.zero, ViewportType.Gameplay) == normal,
            "finishing a native teleport restores ordinary gameplay viewport queries");
        previous = null;
        EtgMultiplayerPlugin.EnemyViewportPrefix(teleport, ref previous);
        Exception fault = new InvalidOperationException("viewport cleanup fixture");
        Check(ReferenceEquals(fault, EtgMultiplayerPlugin.EnemyViewportFinalizer(fault, previous))
            && BraveUtility.ViewportToWorldpoint(Vector2.zero, ViewportType.Gameplay) == normal,
            "scope cleanup propagates native faults without leaking a remote camera context");

        SetField(view, "receivedAt", Time.unscaledTime - 2f);
        previous = null;
        EtgMultiplayerPlugin.EnemyViewportPrefix(teleport, ref previous);
        try
        {
            Check(BraveUtility.ViewportToWorldpoint(Vector2.zero, ViewportType.Gameplay) == normal,
                "an expired viewport cannot drive a later enemy teleport");
        }
        finally { EtgMultiplayerPlugin.EnemyViewportFinalizer(null, previous); }
        Guid nextProcess = Guid.NewGuid();
        SetField(peer, "processIdentity", nextProcess);
        SendThroughModSocket(sender, WorldEnvelope(ViewportMessage(1, nextProcess, 1, bounds), 556, 1));
        object resumed = GateValue<object>(peer, "viewport");
        SendThroughModSocket(sender, WorldEnvelope(ViewportMessage(1, process, 100, bounds), 556, 1));
        Check(resumed != view && ReferenceEquals(resumed, GateValue<object>(peer, "viewport"))
            && GateValue<uint>(resumed, "sequence") == 1,
            "a new process can restart its camera sequence while late prior-process samples stay rejected");
    }
}
