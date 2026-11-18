using System;
using System.Collections.Generic;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed class RoomHandler { public ChargeTemplate template; }
        private readonly Dictionary<int, StatueEyeView> statueEyeViews = new Dictionary<int, StatueEyeView>();
        private int statueEyeDrawn;
        private static ChargeTemplate StatueEyeTemplate(RoomHandler room) { return room.template; }
        private static void MeduziCases() { throw new NotSupportedException(); }

        public static int RunFrameChecks()
        {
            WireCases(); HostCases(); ClientCases(); CannonbalrogEyeCases();
            var plugin = Plugin(true);
            var actor = plugin.enemyStates[0].actor;
            var source = NativeSprite(actor.GetComponent<BeholsterController>().chargeUpVfx);
            var room = new RoomHandler { template = new ChargeTemplate { source = source } };
            AddChargeCollection(room.template, source.Collection);
            var frame = Frame(1, 1);
            for (int step = 0; step < 4; step++)
            {
                frame.Sequence = (uint)step + 1;
                if (step == 2) frame.Sprites[0].Angle += 12f;
                if (step == 3) frame.Sprites[0].ScaleY = -2f;
                plugin.DrawBeholsterCharge(0, actor, frame);
                plugin.DrawStatueEye(0, actor, frame, room);
                int expected = step == 0 ? 1 : step;
                Check(plugin.chargeViews[0].sprites[1].orientationBuilds == expected, "charge stable/turn/scale " + step);
                Check(plugin.statueEyeViews[0].sprites[1].orientationBuilds == expected, "eye stable/turn/scale " + step);
            }
            frame.Sequence++;
            frame.Sprites = new BeholsterChargeWire.Sprite[0];
            plugin.DrawBeholsterCharge(0, actor, frame);
            plugin.DrawStatueEye(0, actor, frame, room);
            Check(plugin.chargeViews[0].sprites.Count == 0 && plugin.statueEyeViews[0].sprites.Count == 0, "empty frame retires both views");
            Console.WriteLine("Specialized charge/eye: " + checks + " checks, " + failures + " failures.");
            return failures == 0 ? 0 : 1;
        }
    }
}

internal static class SpecializedChargeEntry
{
    public static int Main() { return EtgMultiplayer.EtgMultiplayerPlugin.RunFrameChecks(); }
}
