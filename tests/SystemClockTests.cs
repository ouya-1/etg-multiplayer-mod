using System;
using System.Globalization;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private bool sessionStarted, hosting;
        private static int checks, failures;
        private static void Check(bool ok, string label)
        {
            checks++;
            if (!ok) { failures++; Console.WriteLine("FAIL " + label); }
        }
        public static int Main()
        {
            EtgMultiplayerPlugin mod = new EtgMultiplayerPlugin();
            DateTimeOffset stamp = new DateTimeOffset(2026, 10, 3, 23, 59, 59, 123, TimeSpan.FromHours(8));
            System.Threading.Thread.CurrentThread.CurrentCulture = new CultureInfo("ar-SA");
            mod.DrawSystemClock();
            Check(GUI.labels == 0, "layout skipped");
            Event.current.type = EventType.Repaint;
            GUI.matrix = new Matrix4x4 { value = 99 };
            GUI.depth = 17;
            GUI.color = new Color(.1f, .2f, .3f, .4f);
            GUI.contentColor = new Color(.5f, .6f, .7f, .8f);
            Color color = GUI.color, content = GUI.contentColor;
            mod.DrawSystemClockAt(stamp);
            Check(GUI.text == "23:59:59.123", "offline invariant system time");
            Check(GUI.bounds.x == 834 && GUI.bounds.y == 6 && GUI.bounds.width == 120
                && GUI.bounds.height == 20, "stable top-right 960x540 bounds");
            Check(GUI.matrix.value == 99 && GUI.depth == 17 && GUI.color.Equals(color)
                && GUI.contentColor.Equals(content), "state restored");
            GUIStyle style = GUI.style;
            mod.sessionStarted = mod.hosting = true;
            mod.DrawSystemClockAt(stamp);
            Check(GUI.text == "H 23:59:59.123", "host role");
            mod.hosting = false;
            mod.DrawSystemClockAt(stamp);
            Check(GUI.text == "C 23:59:59.123", "role changes at the same millisecond");
            string cached = GUI.text;
            mod.DrawSystemClockAt(stamp.AddTicks(1));
            Check(ReferenceEquals(cached, GUI.text), "sub-millisecond repaint reuses displayed text");
            mod.DrawSystemClockAt(stamp.ToOffset(TimeSpan.FromHours(7)));
            Check(GUI.text == "C 22:59:59.123", "offset changes wall time even at the same UTC instant");
            mod.DrawSystemClockAt(stamp.AddSeconds(1));
            Check(GUI.text == "C 00:00:00.123", "client role and midnight");
            DateTimeOffset midnight = stamp.AddSeconds(1).AddMilliseconds(-123);
            for (int tick = 0; tick < 200; tick++) mod.DrawSystemClockAt(midnight.AddMilliseconds(tick));
            Func<long> allocated = (Func<long>)Delegate.CreateDelegate(typeof(Func<long>),
                typeof(GC).GetMethod("GetAllocatedBytesForCurrentThread", Type.EmptyTypes));
            long before = allocated();
            for (int tick = 0; tick < 10000; tick++) mod.DrawSystemClockAt(midnight.AddMilliseconds(199));
            long unchanged = allocated() - before;
            before = allocated();
            for (int tick = 0; tick < 10000; tick++) mod.DrawSystemClockAt(midnight.AddMilliseconds(tick));
            long changed = allocated() - before;
            var chars = new char[14];
            string comparison = null;
            before = allocated();
            for (int tick = 0; tick < 10000; tick++) comparison = new string(chars);
            long oneString = allocated() - before;
            GC.KeepAlive(comparison);
            Console.WriteLine("SYSTEM_CLOCK draws=10000 stable_bytes=" + unchanged + " changed_bytes=" + changed);
            Check(unchanged == 0 && changed == oneString && GUI.text == "C 00:00:09.999", "exact clock text costs one string only when it changes");
            Check(Object.ReferenceEquals(style, GUI.style) && style.fontSize == 12 && !style.wordWrap,
                "cached fixed-size nonwrapping style");
            foreach (int width in new int[] { 640, 1280, 1920, 2560, 3840 })
            {
                Screen.width = width;
                mod.DrawSystemClockAt(stamp);
                Check(GUI.bounds.x == width - 126 && GUI.bounds.width == 120, "width " + width);
            }
            int labels = GUI.labels;
            mod.suppressSystemClock = true;
            mod.DrawSystemClock();
            Check(GUI.labels == labels, "probe suppression");
            mod.suppressSystemClock = false;
            Screen.width = 100;
            mod.DrawSystemClock();
            Check(GUI.labels == labels, "tiny viewport skipped");
            Screen.width = 960;
            Event.current = null;
            mod.DrawSystemClock();
            Check(GUI.labels == labels, "null event skipped");
            GUI.fail = true;
            try { mod.DrawSystemClockAt(stamp); } catch (InvalidOperationException) { }
            Check(GUI.matrix.value == 99 && GUI.depth == 17 && GUI.color.Equals(color)
                && GUI.contentColor.Equals(content), "draw failure restores state");
            TestConsumablesHud();
            Console.WriteLine("SYSTEM-CLOCK checks=" + checks + " failures=" + failures);
            return failures == 0 ? 0 : 1;
        }
    }
}
