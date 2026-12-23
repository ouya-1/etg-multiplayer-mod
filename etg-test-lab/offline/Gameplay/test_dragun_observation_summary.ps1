# Offline self-check for the Dragun presentation observer summarizer (tests-only, no game launch).
# Extracts the exact <DRAGUN-SUMMARY-BEGIN>..<DRAGUN-SUMMARY-END> region from the probe file,
# compiles it with csc (no Unity references) and drives synthetic snapshots:
#   S1 full run            -> every N1..N5 carries real numbers, status INCOMPLETE(readings)
#   S2 intro only          -> N1 numeric; N3/N4/N5 == unobserved(phase-absent)
#   S3 near-death only     -> N3 numeric; N1/N4/N5 phase-absent
#   S4 negative control    -> death phase with CrackMax=NaN must report unobserved(input-missing:crack)
#   S5 vocabulary guard    -> no output may contain not-implemented anywhere
$ErrorActionPreference = "Stop"
$tests = $PSScriptRoot
$repo = Split-Path -Parent $tests
$probe = Join-Path $tests "../World/RealPlayBossPresentationDragun.cs"
$stamp = Get-Date -Format "yyyyMMdd-HHmmss-fff"
$out = Join-Path ([IO.Path]::GetTempPath()) ("dragun-summary-" + $stamp)
$null = New-Item -ItemType Directory -Path $out -Force
$text = [IO.File]::ReadAllText($probe)
$begin = $text.IndexOf("// <DRAGUN-SUMMARY-BEGIN>")
$end = $text.IndexOf("// <DRAGUN-SUMMARY-END>")
if ($begin -lt 0 -or $end -lt 0 -or $end -le $begin) { throw "DRAGUN-SUMMARY markers missing" }
$region = $text.Substring($begin, $end - $begin + "// <DRAGUN-SUMMARY-END>".Length)
$summary = Join-Path $out "DragunObservationSummary.cs"
[IO.File]::WriteAllText($summary, $region, [Text.UTF8Encoding]::new($false))
$harness = Join-Path $out "Harness.cs"
$harnessText = @'
using System;
public static class DragunSummaryHarness
{
    private static int checks;
    private static int failures;
    private static string firstFailure = "";
    private static int negativeControls;
    private static int phaseAbsentCases;
    // denominators are declared here so a shrinking suite cannot shrink its own evidence
    private const int ExpectedNegativeControls = 8;
    private const int ExpectedPhaseAbsentCases = 4;
    private static void NegativeControl(bool ok, string label)
    {
        negativeControls++;
        Check(ok, label);
    }
    private static void PhaseAbsentCase(bool ok, string label)
    {
        phaseAbsentCases++;
        Check(ok, label);
    }
    private static void Check(bool ok, string label)
    {
        checks++;
        if (!ok) { failures++; if (firstFailure.Length == 0) firstFailure = label; }
    }
    private static DragunObservationSummary.Host FullHost()
    {
        DragunObservationSummary.Host h = new DragunObservationSummary.Host();
        h.Role = "A"; h.HpFirst = 1200f; h.HpLast = 0f; h.HpMax = 1200f;
        h.CrackMax = 0.85f; h.CharMax = 1f; h.ZoomMin = 0.75f;
        h.FadeMin = 0.02f; h.FadeMinNearDeath = 0.01f;
        h.AmbientFirst = 0.45f; h.AmbientMax = 0.92f; h.AmbientLast = 0.45f;
        h.BodyOn = 240; h.BodyOff = 30; h.NearDeathFrames = 40; h.TransitionFrames = 12; h.Samples = 90;
        h.NearDeathSeen = true; h.TransitionSeen = true; h.Dead = true; h.DeathView = true;
        h.BridgeTerminal = true; h.Retired = true; h.Bound = true;
        h.IntroClip = "intro"; h.TransitionClip = "roar"; h.DeathClip = "death"; h.BodyClip = "idle";
        h.IntroDummyId = 301; h.TransitionDummyId = 302; h.DeathDummyId = 303;
        return h;
    }
    private static DragunObservationSummary.Client FullClient()
    {
        DragunObservationSummary.Client c = new DragunObservationSummary.Client();
        c.BodyOn = 200; c.BodyOff = 20; c.IntroFrames = 24; c.TransitionFrames = 10; c.Samples = 90;
        c.CrackMax = 0.8f; c.FadeMin = 0.02f;
        c.AmbientFirst = 0.45f; c.AmbientMax = 0.9f; c.AmbientLast = 0.45f;
        c.NearDeathSeen = true; c.Retired = true; c.Seen = true;
        c.IntroDummyId = 401; c.TransitionDummyId = 402;
        return c;
    }
    private static DragunObservationSummary.Inputs FullInputs()
    {
        DragunObservationSummary.Inputs i = new DragunObservationSummary.Inputs();
        i.IntroSeen = true; i.IntroStart = 10; i.IntroEnd = 40; i.ClientPhases = 3; i.ClientIntroSprites = 4;
        return i;
    }
    private static bool Numeric(string[] n)
    {
        for (int i = 0; i < n.Length; i++)
        {
            if (string.IsNullOrEmpty(n[i])) return false;
            if (n[i].IndexOf("unobserved(", StringComparison.Ordinal) >= 0) return false;
            if (n[i].IndexOf("not-implemented", StringComparison.Ordinal) >= 0) return false;
            bool hasDigit = false;
            for (int c = 0; c < n[i].Length; c++)
            {
                if (char.IsDigit(n[i][c])) { hasDigit = true; break; }
            }
            if (!hasDigit) return false;
        }
        return true;
    }
    private static bool AllAbsent(string[] n, int[] indexes)
    {
        for (int i = 0; i < indexes.Length; i++)
        {
            string expected = "unobserved(phase-absent)";
            if (n[indexes[i]] != expected) return false;
        }
        return true;
    }
    private static bool NoSentinelLeak(string line)
    {
        if (line == null) return false;
        if (line.IndexOf("=-1", StringComparison.Ordinal) >= 0) return false;
        if (line.IndexOf("=NaN", StringComparison.Ordinal) >= 0) return false;
        return true;
    }
    private static void NoNotImplemented(string[] n, string label)
    {
        for (int i = 0; i < n.Length; i++)
        {
            Check(n[i] != null && n[i].IndexOf("not-implemented", StringComparison.Ordinal) < 0, label + " n" + (i + 1) + " vocabulary");
        }
    }
    public static int Main()
    {
        // S1: every phase present -> every field carries a real value.
        DragunObservationSummary.Result full = DragunObservationSummary.Build(FullHost(), FullClient(), FullInputs());
        Check(Numeric(full.N), "S1 every n1..n5 numeric");
        Check(full.Status.IndexOf("INCOMPLETE(", StringComparison.Ordinal) == 0, "S1 status prefix");
        Check(full.Status.IndexOf("input-missing", StringComparison.Ordinal) < 0, "S1 status without input-missing");
        Check(full.N[0].IndexOf("introSeen=1", StringComparison.Ordinal) >= 0, "S1 n1 intro seen");
        Check(full.N[1].IndexOf("crackMax=0.85", StringComparison.Ordinal) >= 0, "S1 n2 crack value");
        Check(full.N[2].IndexOf("whiteFlashMin=0.01", StringComparison.Ordinal) >= 0, "S1 n3 flash value");
        Check(full.N[3].IndexOf("deathView=1", StringComparison.Ordinal) >= 0, "S1 n4 death view");
        Check(full.N[4].IndexOf("ambientRestoredDelta=0.000", StringComparison.Ordinal) >= 0, "S1 n5 restored delta");
        NoNotImplemented(full.N, "S1");
        // S2: intro only -> near-death/death/retire phases are absent, not missing inputs.
        DragunObservationSummary.Host introHost = new DragunObservationSummary.Host();
        introHost.Role = "A"; introHost.BodyOn = 60; introHost.BodyOff = 12; introHost.Samples = 30;
        introHost.BodyClip = "idle"; introHost.IntroClip = "intro"; introHost.IntroDummyId = 301;
        introHost.HpFirst = 1200f; introHost.HpLast = 1200f; introHost.CrackMax = 0f; introHost.CharMax = 1f;
        introHost.AmbientFirst = 0.45f; introHost.AmbientMax = 0.45f; introHost.AmbientLast = 0.45f;
        DragunObservationSummary.Client introClient = new DragunObservationSummary.Client();
        introClient.BodyOn = 50; introClient.IntroFrames = 20; introClient.IntroDummyId = 401;
        introClient.CrackMax = 0f; introClient.AmbientFirst = 0.45f; introClient.AmbientLast = 0.45f;
        introClient.FadeMin = 1f;
        DragunObservationSummary.Inputs introInputs = new DragunObservationSummary.Inputs();
        introInputs.IntroSeen = true; introInputs.IntroStart = 10; introInputs.IntroEnd = 40;
        introInputs.ClientPhases = 1; introInputs.ClientIntroSprites = 2;
        DragunObservationSummary.Result intro = DragunObservationSummary.Build(introHost, introClient, introInputs);
        Check(!intro.PhaseAbsent[0], "S2 intro phase present");
        Check(intro.N[0].IndexOf("introSeen=1", StringComparison.Ordinal) >= 0, "S2 n1 numeric");
        PhaseAbsentCase(AllAbsent(intro.N, new int[] { 2, 3, 4 }), "S2 n3/n4/n5 phase-absent");
        Check(intro.Status.IndexOf("input-missing", StringComparison.Ordinal) < 0, "S2 no input-missing for absent phases");
        NoNotImplemented(intro.N, "S2");
        // S3: near-death only -> n3 numeric, neighbours phase-absent.
        DragunObservationSummary.Host ndHost = new DragunObservationSummary.Host();
        ndHost.Role = "A"; ndHost.BodyOn = 40; ndHost.BodyOff = 4; ndHost.NearDeathFrames = 10; ndHost.TransitionFrames = 6;
        ndHost.NearDeathSeen = true; ndHost.TransitionSeen = true; ndHost.Samples = 20;
        ndHost.TransitionClip = "roar"; ndHost.TransitionDummyId = 302; ndHost.FadeMinNearDeath = 0.02f;
        ndHost.FadeMin = 0.02f; ndHost.AmbientFirst = 0.45f; ndHost.AmbientMax = 0.9f; ndHost.AmbientLast = 0.9f;
        ndHost.CrackMax = 0.6f; ndHost.CharMax = 1f; ndHost.BodyClip = "idle";
        DragunObservationSummary.Client ndClient = new DragunObservationSummary.Client();
        ndClient.BodyOn = 30; ndClient.FadeMin = 0.02f; ndClient.AmbientFirst = 0.45f; ndClient.AmbientLast = 0.9f;
        DragunObservationSummary.Inputs ndInputs = new DragunObservationSummary.Inputs();
        ndInputs.ClientPhases = 2;
        DragunObservationSummary.Result nd = DragunObservationSummary.Build(ndHost, ndClient, ndInputs);
        Check(nd.PhaseAbsent[2] == false, "S3 near-death phase present");
        Check(nd.N[2].IndexOf("whiteFlashMin=0.02", StringComparison.Ordinal) >= 0, "S3 n3 flash numeric");
        PhaseAbsentCase(AllAbsent(nd.N, new int[] { 3, 4 }), "S3 n4/n5 phase-absent");
        NoNotImplemented(nd.N, "S3");
        // S4: negative control - death phase present but the crack input is destroyed.
        DragunObservationSummary.Host broken = FullHost();
        broken.CrackMax = float.NaN;
        DragunObservationSummary.Result neg = DragunObservationSummary.Build(broken, FullClient(), FullInputs());
        NegativeControl(neg.Status == "INCOMPLETE(input-missing)", "S4 status explicit input-missing");
        NegativeControl(neg.N[1].IndexOf("unobserved(input-missing:crack)", StringComparison.Ordinal) >= 0, "S4 n2 flags crack");
        NegativeControl(neg.N[3].IndexOf("unobserved(input-missing:crack)", StringComparison.Ordinal) >= 0, "S4 n4 flags crack");
        NegativeControl(neg.N[3].IndexOf("crackMax=0", StringComparison.Ordinal) < 0, "S4 no silent zero");
        NoNotImplemented(neg.N, "S4");
        // S6: window verdict - closed-set line with required phases and a real denominator.
        string fullVerdict = DragunObservationSummary.WindowVerdict(full);
        Check(fullVerdict.IndexOf("verdict=PASS", StringComparison.Ordinal) >= 0, "S6 full verdict PASS");
        Check(fullVerdict.IndexOf("required=1,2,3,4", StringComparison.Ordinal) >= 0, "S6 required phases echoed");
        Check(fullVerdict.IndexOf("missing=[]", StringComparison.Ordinal) >= 0, "S6 no missing phase");
        Check(fullVerdict.IndexOf("fields=" + DragunObservationSummary.FieldCount, StringComparison.Ordinal) >= 0, "S6 denominator echoed");
        Check(fullVerdict.IndexOf("n5=observed", StringComparison.Ordinal) >= 0, "S6 n5 observed echoed");
        // intact N1..N4 but a concrete-phase input destroyed -> not a pass
        string missingInputVerdict = DragunObservationSummary.WindowVerdict(neg);
        Check(missingInputVerdict.IndexOf("verdict=INCOMPLETE(input-missing)", StringComparison.Ordinal) >= 0, "S6 missing input blocks pass");
        // intro-only window: N3/N4 are required, so an absent phase must fail the verdict
        string introVerdict = DragunObservationSummary.WindowVerdict(intro);
        Check(introVerdict.IndexOf("verdict=INCOMPLETE(phase-absent:3,4)", StringComparison.Ordinal) >= 0, "S6 absent required phase blocks pass");
        Check(introVerdict.IndexOf("missing=[3,4]", StringComparison.Ordinal) >= 0, "S6 missing list echoed");
        Check(introVerdict.IndexOf("n5=phase-absent:5", StringComparison.Ordinal) >= 0, "S6 n5 absent echoed");
        // ---- S9: role scoping. A peer receipt must be judged against the peer's own inventory.
        // Before this, a *perfect* client window reported unobserved(input-missing:host*) on every
        // host-only cell and could never pass, so no dual-end Dragun window was winnable.
        DragunObservationSummary.Host bHost = new DragunObservationSummary.Host();
        bHost.Role = "B";                       // this receipt is the client's own
        DragunObservationSummary.Client bClient = new DragunObservationSummary.Client();
        bClient.BodyOn = 200; bClient.BodyOff = 20; bClient.IntroFrames = 24; bClient.TransitionFrames = 10;
        bClient.Samples = 90; bClient.CrackMax = 0.8f; bClient.FadeMin = 0.02f;
        bClient.AmbientFirst = 0.45f; bClient.AmbientMax = 0.9f; bClient.AmbientLast = 0.45f;
        bClient.NearDeathSeen = true; bClient.DeathSeen = true; bClient.Retired = true; bClient.Seen = true;
        bClient.IntroDummyId = 401; bClient.TransitionDummyId = 402;
        DragunObservationSummary.Result bFull = DragunObservationSummary.Build(bHost, bClient, FullInputs());
        Check(bFull.Status.IndexOf("input-missing", StringComparison.Ordinal) < 0, "S9 client status has no input-missing");
        string bVerdict = DragunObservationSummary.WindowVerdict(bFull);
        Check(bVerdict.IndexOf("role=B", StringComparison.Ordinal) >= 0, "S9 client verdict is role scoped");
        Check(bVerdict.IndexOf("verdict=PASS", StringComparison.Ordinal) >= 0, "S9 client full window passes");
        Check(bVerdict.IndexOf("fields=" + DragunObservationSummary.ClientFieldCount, StringComparison.Ordinal) >= 0, "S9 client denominator echoed");
        Check(bFull.N[0].IndexOf("hostIntroClip", StringComparison.Ordinal) < 0, "S9 no authority cell on the peer line");
        Check(bFull.N[0].IndexOf("clientPhases=3", StringComparison.Ordinal) >= 0, "S9 client cell present");
        Check(full.N[2].IndexOf("client", StringComparison.Ordinal) < 0, "S9 no peer cell on the authority line");
        // peer death phase must be readable on its own, not inherited from retirement
        DragunObservationSummary.Client bClientNoDeath = new DragunObservationSummary.Client();
        bClientNoDeath.BodyOn = 200; bClientNoDeath.BodyOff = 20; bClientNoDeath.IntroFrames = 24;
        bClientNoDeath.TransitionFrames = 10; bClientNoDeath.Samples = 90; bClientNoDeath.CrackMax = 0.8f;
        bClientNoDeath.FadeMin = 0.02f; bClientNoDeath.AmbientFirst = 0.45f;
        bClientNoDeath.AmbientMax = 0.9f; bClientNoDeath.AmbientLast = 0.45f;
        bClientNoDeath.NearDeathSeen = true; bClientNoDeath.IntroDummyId = 401; bClientNoDeath.TransitionDummyId = 402;
        DragunObservationSummary.Result bNoDeath = DragunObservationSummary.Build(bHost, bClientNoDeath, FullInputs());
        PhaseAbsentCase(bNoDeath.N[3] == "unobserved(phase-absent)", "S9 client death absent without a death reading");
        PhaseAbsentCase(DragunObservationSummary.WindowVerdict(bNoDeath).IndexOf("verdict=INCOMPLETE(phase-absent:4)",
            StringComparison.Ordinal) >= 0, "S9 client missing death blocks pass");
        // negative control: the peer's crack input destroyed must not silently read as 0
        DragunObservationSummary.Client bBroken = new DragunObservationSummary.Client();
        bBroken.BodyOn = 200; bBroken.BodyOff = 20; bBroken.IntroFrames = 24; bBroken.TransitionFrames = 10;
        bBroken.Samples = 90; bBroken.CrackMax = float.NaN; bBroken.FadeMin = 0.02f;
        bBroken.AmbientFirst = 0.45f; bBroken.AmbientMax = 0.9f; bBroken.AmbientLast = 0.45f;
        bBroken.NearDeathSeen = true; bBroken.DeathSeen = true; bBroken.Retired = true; bBroken.Seen = true;
        bBroken.IntroDummyId = 401; bBroken.TransitionDummyId = 402;
        DragunObservationSummary.Result bNeg = DragunObservationSummary.Build(bHost, bBroken, FullInputs());
        NegativeControl(bNeg.Status == "INCOMPLETE(input-missing)", "S9 client input-missing status");
        NegativeControl(bNeg.N[1].IndexOf("unobserved(input-missing:crack)", StringComparison.Ordinal) >= 0, "S9 client flags crack");
        Check(DragunObservationSummary.WindowVerdict(bNeg).IndexOf("verdict=INCOMPLETE(input-missing)", StringComparison.Ordinal) >= 0, "S9 client missing input blocks pass");
        // negative control: an unknown role must not borrow either inventory
        DragunObservationSummary.Host unknownHost = new DragunObservationSummary.Host();
        unknownHost.Role = "Z";
        DragunObservationSummary.Result unknown = DragunObservationSummary.Build(unknownHost, bClient, FullInputs());
        NegativeControl(unknown.Status == "INCOMPLETE(role-unknown)", "S9 unknown role is named");
        NegativeControl(unknown.N[0] == "unobserved(role-unknown)", "S9 unknown role emits no empty line");
        Check(DragunObservationSummary.WindowVerdict(unknown).IndexOf("verdict=INCOMPLETE(role-unknown)", StringComparison.Ordinal) >= 0, "S9 unknown role blocks pass");
        Check(bFull.N[4].IndexOf("clientSamples=", StringComparison.Ordinal) >= 0, "S9 client sample denominator present");
        Check(bVerdict.IndexOf("concrete=" + DragunObservationSummary.ClientFieldCount, StringComparison.Ordinal) >= 0,
            "S9 client all-concrete arithmetic");
        // arithmetic: concrete + phaseAbsent + inputMissing == FieldCount, on all three verdicts
        string[] verdicts = { fullVerdict, missingInputVerdict, introVerdict, bVerdict,
            DragunObservationSummary.WindowVerdict(bNoDeath), DragunObservationSummary.WindowVerdict(bNeg) };
        for (int v = 0; v < verdicts.Length; v++)
        {
            int c = 0, p2 = 0, m2 = 0, denom = -1;
            // The denominator is read from the line itself: the authority and the peer have
            // different inventories, so a hard-coded FieldCount would silently stop checking one
            // of the two roles.
            string[] parts = verdicts[v].Split(' ');
            for (int q = 0; q < parts.Length; q++)
            {
                if (parts[q].StartsWith("concrete=", StringComparison.Ordinal)) c = int.Parse(parts[q].Substring(9));
                if (parts[q].StartsWith("phaseAbsent=", StringComparison.Ordinal)) p2 = int.Parse(parts[q].Substring(12));
                if (parts[q].StartsWith("inputMissing=", StringComparison.Ordinal)) m2 = int.Parse(parts[q].Substring(13));
                if (parts[q].StartsWith("fields=", StringComparison.Ordinal)) denom = int.Parse(parts[q].Substring(7));
            }
            Check(denom > 0, "S6 denominator present v" + v);
            Check(c + p2 + m2 == denom, "S6 arithmetic v" + v);
        }
        // S7: sentinel leak - a raw -1 / NaN must never reach the receipt lines
        string[] receipt = { full.N[0], full.N[1], full.N[2], full.N[3], full.N[4], fullVerdict,
            neg.N[1], neg.N[3], missingInputVerdict, introVerdict };
        for (int r = 0; r < receipt.Length; r++)
            Check(NoSentinelLeak(receipt[r]), "S7 no sentinel leak r" + r);
        Check(NoSentinelLeak("crackMax=unobserved(input-missing:crack)"), "S7 sentinel-leak positive control");
        Check(DragunObservationSummary.FieldNamesN1.Length + DragunObservationSummary.FieldNamesN2.Length
            + DragunObservationSummary.FieldNamesN3.Length + DragunObservationSummary.FieldNamesN4.Length
            + DragunObservationSummary.FieldNamesN5.Length == DragunObservationSummary.FieldCount,
            "S8 authority field inventory drift");
        Check(DragunObservationSummary.ClientFieldNamesN1.Length + DragunObservationSummary.ClientFieldNamesN2.Length
            + DragunObservationSummary.ClientFieldNamesN3.Length + DragunObservationSummary.ClientFieldNamesN4.Length
            + DragunObservationSummary.ClientFieldNamesN5.Length == DragunObservationSummary.ClientFieldCount,
            "S8 client field inventory drift");
        // the two inventories must not share a cell name: a shared name means one role is being
        // judged against the other role's contract again
        bool disjoint = true;
        for (int ia = 0; ia < 5; ia++)
        {
            string[] an = DragunObservationSummary.InventoryFor("A", ia);
            string[] bn = DragunObservationSummary.InventoryFor("B", ia);
            for (int x = 0; x < an.Length; x++)
                for (int y = 0; y < bn.Length; y++)
                    if (an[x] == bn[y]) disjoint = false;
        }
        Check(disjoint, "S8 role inventories are disjoint");
        Check(negativeControls == ExpectedNegativeControls, "S8 negative control count");
        Check(phaseAbsentCases == ExpectedPhaseAbsentCases, "S8 phase-absent case count");
        Check(fullVerdict.IndexOf("=-1", StringComparison.Ordinal) < 0 && fullVerdict.IndexOf("=NaN", StringComparison.Ordinal) < 0, "S8 verdict leak free");
        // S5: vocabulary guard - the forbidden marker never appears in any status.
        Check(full.Status.IndexOf("not-implemented", StringComparison.Ordinal) < 0, "S5 full status vocabulary");
        Check(neg.Status.IndexOf("not-implemented", StringComparison.Ordinal) < 0, "S5 negative status vocabulary");
        Console.WriteLine("DRAGUN-SUMMARY-COUNTS negativeControls=" + negativeControls + "/" + ExpectedNegativeControls
            + " phaseAbsentCases=" + phaseAbsentCases + "/" + ExpectedPhaseAbsentCases);
        Console.WriteLine("DRAGUN-SUMMARY-SELFCHECK finished checks=" + checks + " failures=" + failures
            + (failures == 0 ? " failed=[]" : " failed=[" + firstFailure + "...]"));
        Console.WriteLine("DRAGUN-SUMMARY-S6 " + fullVerdict);
        Console.WriteLine("DRAGUN-SUMMARY-S6 " + introVerdict);
        Console.WriteLine("DRAGUN-SUMMARY-S1 " + full.N[0]);
        Console.WriteLine("DRAGUN-SUMMARY-S1 " + full.N[2]);
        Console.WriteLine("DRAGUN-SUMMARY-S4 " + neg.N[3]);
        Console.WriteLine("DRAGUN-SUMMARY-STATUS full=" + full.Status + " negative=" + neg.Status);
        return failures == 0 ? 0 : 1;
    }
}
'@
[IO.File]::WriteAllText($harness, $harnessText, [Text.UTF8Encoding]::new($false))
$exe = Join-Path $out "dragun-summary-selfcheck.exe"
$csc = Join-Path $env:WINDIR "Microsoft.NET\Framework64\v4.0.30319\csc.exe"
& $csc -nologo -langversion:5 -codepage:65001 "-out:$exe" $summary $harness 2>&1 | Set-Content -LiteralPath (Join-Path $out "compile.log") -Encoding utf8
if ($LASTEXITCODE -ne 0) { Get-Content -LiteralPath (Join-Path $out "compile.log") | Select-Object -Last 8; throw "DRAGUN-SUMMARY-COMPILE-FAILED" }
$runOutput = & $exe
$exit = $LASTEXITCODE
$runOutput | Tee-Object -FilePath (Join-Path $out "output.txt")
"DRAGUN-SUMMARY-OUT=$out"
$line = @($runOutput | Where-Object { $_ -match "^DRAGUN-SUMMARY-SELFCHECK finished" })
if ($line.Count -ne 1) { throw "DRAGUN-SUMMARY-SELFCHECK-NO-VERDICT" }
$m = [regex]::Match($line[0], "checks=(\d+) failures=(\d+)")
if (-not $m.Success) { throw "DRAGUN-SUMMARY-SELFCHECK-NO-COUNTS" }
$checked = [int]$m.Groups[1].Value
$failed = [int]$m.Groups[2].Value
if ($exit -ne 0 -or $failed -ne 0) { throw "DRAGUN-SUMMARY-SELFCHECK-FAILED exit=$exit failed=$failed" }
$countsLine = @($runOutput | Where-Object { $_ -match "^DRAGUN-SUMMARY-COUNTS" })
if ($countsLine.Count -ne 1) { throw "DRAGUN-SUMMARY-NO-COUNTS" }
$cm = [regex]::Match($countsLine[0], "negativeControls=(\d+)/(\d+) phaseAbsentCases=(\d+)/(\d+)")
if (-not $cm.Success) { throw "DRAGUN-SUMMARY-COUNTS-UNPARSABLE" }
$nc = $cm.Groups[1].Value + "/" + $cm.Groups[2].Value
$pac = $cm.Groups[3].Value + "/" + $cm.Groups[4].Value
if ($cm.Groups[1].Value -ne $cm.Groups[2].Value) { throw "DRAGUN-SUMMARY-NEGATIVE-CONTROL-DRIFT $nc" }
if ($cm.Groups[3].Value -ne $cm.Groups[4].Value) { throw "DRAGUN-SUMMARY-PHASE-ABSENT-DRIFT $pac" }
"DRAGUN-OBSERVATION-GATE-CHECKS checked=$checked negativeControls=$nc phaseAbsentCases=$pac failed=[] nativeUnityExecution=False"
"DRAGUN-SUMMARY-SELFCHECK PASS nativeUnityExecution=False"
