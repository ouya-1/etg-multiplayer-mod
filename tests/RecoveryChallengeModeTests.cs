using System;

public enum ChallengeModeType { None, ChallengeMode, ChallengeMegaMode, GunslingKingTemporary }

public static class ChallengeManager
{
    public static ChallengeModeType mode;
    public static int reads;
    public static bool fail;
    public static ChallengeModeType ChallengeModeType
    {
        get
        {
            reads++;
            if (fail) throw new InvalidOperationException("native-getter");
            return mode;
        }
    }
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static int checks, failures;

        private static void Check(bool condition, string name)
        {
            checks++;
            if (!condition) { failures++; Console.WriteLine("FAIL " + name); }
        }

        public static int Main()
        {
            InvalidateRecoveryChallengeMode();
            Check(CaptureRecoveryChallengeMode() == 0, "first absence reads native None");
            Check(CaptureRecoveryChallengeMode() == 0 && ChallengeManager.reads == 1, "repeated absence skips getter");
            foreach (ChallengeModeType mode in new[] { ChallengeModeType.ChallengeMode, ChallengeModeType.ChallengeMegaMode,
                ChallengeModeType.GunslingKingTemporary })
            {
                RecoveryChallengeChangeBegin();
                ChallengeManager.mode = mode;
                Check(CaptureRecoveryChallengeMode() == (int)mode, "setter preStart mode " + mode);
                RecoveryChallengeChangeFinished(null);
                int before = ChallengeManager.reads;
                Check(CaptureRecoveryChallengeMode() == (int)mode, "native mode after setter " + mode);
                Check(CaptureRecoveryChallengeMode() == (int)mode && ChallengeManager.reads == before + 2,
                    "positive modes remain native " + mode);
            }
            RecoveryChallengeChangeBegin();
            ChallengeManager.mode = ChallengeModeType.None;
            Check(CaptureRecoveryChallengeMode() == 0, "absence during mutation");
            ChallengeManager.mode = ChallengeModeType.GunslingKingTemporary;
            Check(CaptureRecoveryChallengeMode() == 3, "second callback sees creation before setter finishes");
            RecoveryChallengeChangeBegin();
            Check(recoveryChallengeChangeDepth == 2, "nested setter depth");
            RecoveryChallengeChangeFinished(null);
            Check(CaptureRecoveryChallengeMode() == 3 && recoveryChallengeChangeDepth == 1, "outer mutation remains open");
            RecoveryChallengeChangeFinished(null);
            foreach (string boundary in new[] { "native Start", "OnDestroy", "QuickRestart", "scene load" })
            {
                ChallengeManager.mode = ChallengeModeType.None;
                InvalidateRecoveryChallengeMode();
                Check(CaptureRecoveryChallengeMode() == 0, "absent after " + boundary);
                ChallengeManager.mode = ChallengeModeType.ChallengeMegaMode;
                InvalidateRecoveryChallengeMode();
                Check(CaptureRecoveryChallengeMode() == 2, "refresh at " + boundary);
            }
            RecoveryChallengeChangeBegin();
            Exception error = new InvalidOperationException("setter");
            Check(ReferenceEquals(RecoveryChallengeChangeFinished(error), error), "setter exception preserved");
            Check(recoveryChallengeChangeDepth == 0 && !recoveryChallengeNoneKnown, "failed setter invalidates");
            ChallengeManager.fail = true;
            bool threw = false;
            try { CaptureRecoveryChallengeMode(); } catch (InvalidOperationException) { threw = true; }
            Check(threw && !recoveryChallengeNoneKnown, "native getter exception does not become None");
            ChallengeManager.fail = false;
            ChallengeManager.mode = ChallengeModeType.None;
            Check(CaptureRecoveryChallengeMode() == 0, "retry reads native after getter failure");
            Console.WriteLine("checks=" + checks + " failures=" + failures);
            return failures;
        }
    }
}
