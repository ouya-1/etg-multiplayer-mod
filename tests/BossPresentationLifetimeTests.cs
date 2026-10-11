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
        BossPresentationLifetime host = new BossPresentationLifetime(false, 10f);
        Check(!host.Finished(10f), "host starts");
        Check(!host.AcceptFrame(11f, false), "host ignores inbound end");
        host.ObserveSource(12f, true);
        Check(!host.Ended, "native source still running");
        host.ObserveSource(13f, false);
        Check(host.Ended && !host.Finished(13f), "source destruction starts end repetition");
        host.ObserveSource(14.9f, false);
        Check(!host.Finished(14.9f) && host.Finished(15f), "end repetition is bounded and not extended");

        host = new BossPresentationLifetime(false, 0f);
        host.ObserveSource(44.99f, true);
        Check(!host.Ended, "native long show retained");
        host.ObserveSource(45f, true);
        Check(host.Ended && !host.Finished(46f) && host.Finished(47f), "host display watchdog");

        BossPresentationLifetime client = new BossPresentationLifetime(true, 0f);
        client.ObserveSource(1f, false);
        Check(!client.Ended, "client local source not authority");
        for (int i = 1; i < 45; i++)
            Check(client.AcceptFrame(i, true), "client accepts streamed frame " + i);
        Check(!client.Finished(44.99f), "long show retained with fresh frames");
        Check(client.Finished(45f) && !client.AcceptFrame(45f, true), "fresh frames cannot defeat hard deadline");

        client = new BossPresentationLifetime(true, 10f);
        Check(!client.Finished(12.99f) && client.Finished(13f), "lost stream timeout");
        Check(!client.AcceptFrame(13f, true) && client.Finished(13f), "late frame cannot revive timed out show");
        client = new BossPresentationLifetime(true, 0f);
        Check(client.AcceptFrame(2f, true) && !client.Finished(4.99f), "fresh complete frame extends stale deadline");
        Check(client.AcceptFrame(3f, false) && client.Finished(3f), "authoritative empty frame closes show");
        Check(!client.AcceptFrame(3.1f, true) && !client.AcceptFrame(3.2f, false), "end cannot reopen");
        Console.WriteLine("BOSS_PRESENTATION_LIFETIME PASS checks=" + checks);
    }
}
