using System;
using EtgMultiplayer;

public static class BossPresentationLifetimeTests
{
    private static int checks;
    private static void Check(bool condition, string name)
    {
        checks++;
        if (!condition) { Console.Error.WriteLine("FAIL " + name); throw new Exception(name); }
    }

    public static void Main()
    {
        BossPresentationLifetime host = new BossPresentationLifetime(false, 10f, 10f);
        Check(!host.Finished(10f, 10f), "host starts");
        Check(!host.AcceptFrame(11f, 11f, false), "host ignores inbound end");
        host.ObserveSource(12f, 12f, true);
        Check(!host.Ended, "native source still running");
        host.ObserveSource(13f, 13f, false);
        Check(host.Ended && !host.Finished(13f, 13f), "source destruction starts end repetition");
        host.ObserveSource(14.9f, 14.9f, false);
        Check(!host.Finished(14.9f, 14.9f) && host.Finished(15f, 15f), "end repetition is bounded and not extended");

        host = new BossPresentationLifetime(false, 0f, 0f);
        host.ObserveSource(44.99f, 44.99f, true);
        Check(!host.Ended, "native long show retained");
        host.ObserveSource(45f, 45f, true);
        Check(host.Ended && !host.Finished(46f, 46f) && host.Finished(47f, 47f), "host display watchdog");

        BossPresentationLifetime client = new BossPresentationLifetime(true, 0f, 0f);
        client.ObserveSource(1f, 1f, false);
        Check(!client.Ended, "client local source not authority");
        for (int i = 1; i < 45; i++)
            Check(client.AcceptFrame(i, i, true), "client accepts streamed frame " + i);
        Check(!client.Finished(44.99f, 44.99f), "long show retained with fresh frames");
        Check(client.Finished(45f, 45f) && !client.AcceptFrame(45f, 45f, true), "fresh frames cannot defeat hard deadline");

        client = new BossPresentationLifetime(true, 10f, 10f);
        Check(!client.Finished(12.99f, 12.99f) && client.Finished(13f, 13f), "lost stream timeout");
        Check(!client.AcceptFrame(13f, 13f, true) && client.Finished(13f, 13f), "late frame cannot revive timed out show");
        client = new BossPresentationLifetime(true, 0f, 0f);
        Check(client.AcceptFrame(2f, 2f, true) && !client.Finished(4.99f, 4.99f), "fresh complete frame extends stale deadline");
        Check(client.AcceptFrame(3f, 3f, false) && client.Finished(3f, 3f), "authoritative empty frame closes show");
        Check(!client.AcceptFrame(3.1f, 3.1f, true) && !client.AcceptFrame(3.2f, 3.2f, false), "end cannot reopen");

        host = new BossPresentationLifetime(false, 100f, 1000f);
        client = new BossPresentationLifetime(true, 100f, 1000f);
        bool accepted = true;
        for (int tick = 1; tick <= 100; tick++)
        {
            host.ObserveSource(100f + tick, 1000f + tick * .01f, true);
            accepted &= client.AcceptFrame(100f + tick, 1000f + tick * .01f, true);
        }
        Check(accepted && !host.Ended && !client.Finished(200f, 1001f), "continuous slow stream survives old wall deadline");
        Check(!client.Finished(202.99f, 1001f) && client.Finished(203f, 1001f), "pause keeps three-second wall stale boundary");
        Check(!client.AcceptFrame(203f, 1001f, true), "stale paused stream cannot restart");
        host.ObserveSource(203f, 1001f, false);
        host.ObserveSource(204f, 1001f, false);
        Check(host.Ended && !host.Finished(204.99f, 1001f) && host.Finished(205f, 1001f),
            "pause keeps two-second wall end repetition without renewal");
        host = new BossPresentationLifetime(false, 500f, 20f);
        host.ObserveSource(501f, 64.99f, true);
        Check(!host.Ended, "game deadline uses start game origin");
        host.ObserveSource(502f, 65f, true);
        Check(host.Ended && !host.Finished(503.99f, 65f) && host.Finished(504f, 65f), "game deadline preserves bounded end tail");
        client = new BossPresentationLifetime(true, 500f, 20f);
        Check(client.AcceptFrame(501f, 64.99f, true), "fresh client survives until game deadline");
        Check(client.Finished(502f, 65f) && !client.AcceptFrame(502f, 65f, true), "fresh packets cannot extend game maximum");
        Console.WriteLine("BOSS_PRESENTATION_LIFETIME PASS checks=" + checks);
    }
}
