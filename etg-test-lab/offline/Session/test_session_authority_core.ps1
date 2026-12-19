$ErrorActionPreference = 'Stop'
function Resolve-EtgmSrc([string]$fileName) {
    $hits = @(Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot '../../../src') -Recurse -File -Force -Filter $fileName)
    if ($hits.Count -ne 1) { throw "Expected one $fileName under src, found $($hits.Count)" }
    $hits[0].FullName
}
$source = Resolve-EtgmSrc 'EtgMultiplayerSessionAuthorityCore.cs'
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe'
$work = Join-Path $env:TEMP ('etgm-session-authority-{0}-{1:N}' -f $PID, [Guid]::NewGuid())
$fixture = Join-Path $work 'SessionTrace.cs'
$exe = Join-Path $work 'SessionTrace.exe'

# A6 removes the bridge as a unit. The permanent traces never use it to seed the core.
$defines = @()
if (Select-String -LiteralPath $source -SimpleMatch 'MigrationSet' -Quiet) {
    $defines += '/define:A3_BRIDGE'
}

$trace = @'
using System;
using System.Reflection;
using EtgMultiplayer;

internal sealed class SessionTrace
{
    private readonly SessionAuthorityCore core = new SessionAuthorityCore();
    private static int snapshots;

    // Left-hand assignments replay the six old plugin fields at 68f9f7f9.
    private bool sessionStarted, hosting;
    private int hostFloorCounter, myFloor;
    private byte mySlot;
    private uint sessionEpoch;

    private static void Match(string step, string name, object expected, object actual)
    {
        if (!expected.Equals(actual))
            throw new Exception(step + ": " + name + " expected " + expected + ", got " + actual);
    }

    private void Check(string step)
    {
        Match(step, "SessionStarted", sessionStarted, core.SessionStarted);
        Match(step, "Hosting", hosting, core.Hosting);
        Match(step, "HostFloorCounter", hostFloorCounter, core.HostFloorCounter);
        Match(step, "MySlot", mySlot, core.MySlot);
        Match(step, "MyFloor", myFloor, core.MyFloor);
        Match(step, "SessionEpoch", sessionEpoch, core.SessionEpoch);
        snapshots++;
    }

    // Nonzero sentinels expose collateral writes, even across role changes.
    private void SeedClient()
    {
        mySlot = 3; core.AssignSlot(3);
        sessionEpoch = uint.MaxValue; sessionStarted = true; core.AcceptClientEpoch(uint.MaxValue);
        hostFloorCounter = 11; core.PublishHostFloor(11);
        myFloor = 7; core.PublishClientFloor(7);
        Check("seed");
    }

    // Caller-side serial rules from Mod:2539 and HostContinuation:337. The
    // production core installs the selected epoch; it never samples a clock.
    private static uint NextSessionEpoch(uint previous, uint candidate)
    {
        if (previous != 0 && unchecked((int)(candidate - previous)) <= 0)
            candidate = unchecked(previous + 1u);
        return candidate == 0 ? 1u : candidate;
    }

    private static uint NextContinuationEpoch(uint previous, uint clock)
    {
        uint next = unchecked((int)(clock - previous)) > 0 ? clock : unchecked(previous + 1u);
        return next == 0 ? 1u : next;
    }

    private void StartHost(uint clock, uint expectedEpoch)
    {
        sessionEpoch = expectedEpoch;
        core.InstallEpoch(NextSessionEpoch(core.SessionEpoch, clock));
        Check("start: before wire and recovery barrier");
        hostFloorCounter = 0; core.ResetHostFloorCounter();
        Check("start: before key reset and death hooks");
        sessionStarted = true; core.PublishSessionStart();
        Check("start: before lobby reset");
        myFloor = 0; core.ResetLocalFloor();
        Check("start: before heart storage reset");
        hostFloorCounter = 1; core.PublishHostFloor(1);
        Check("first host floor");
        hostFloorCounter = 4; core.PublishHostFloor(4);
        Check("later host floor");
    }

    private void ReturnToFoyer()
    {
        sessionStarted = false; sessionEpoch = 0; core.RetireRunFlags();
        Check("foyer: before heart storage reset");
        hostFloorCounter = myFloor = 0; core.ClearFloors();
        Check("foyer: keep role and seat");
    }

    private void ContinueHost(int generation, uint checkpointEpoch, uint clock, uint expectedEpoch)
    {
        SeedClient();
        hosting = false; sessionStarted = false; core.PrepareJoin();
        sessionEpoch = 0; core.InstallEpoch(0u);
        Check("zero installed verbatim");
        uint next = NextContinuationEpoch(checkpointEpoch, clock);
        Check("continuation: before persistence");
        sessionEpoch = expectedEpoch; core.InstallEpoch(next);
        Check("continuation: before wire and key import");
        hosting = sessionStarted = true; core.RestoreHost();
        Check("continuation: OnCultistSessionJoinedInFoyer");
        hostFloorCounter = generation - 1; myFloor = 0; core.RestoreHostFloors(generation);
        Check("continuation: generation minus one");
        hostFloorCounter = generation; core.PublishHostFloor(generation);
        Check("continuation: resumed floor");
        Leave();
    }

    private void Leave()
    {
        hosting = false; sessionStarted = false; sessionEpoch = 0; core.LeaveSessionFlags();
        Check("leave: cleanup before clearing floors");
        hostFloorCounter = myFloor = 0; core.ClearFloors();
        Check("leave: before explicit seat release");
        mySlot = 0; core.ReleaseSlot();
        Check("leave: complete");
    }

    private void Client(byte slot, uint epoch)
    {
        SeedClient();
        hosting = true; core.EnableAutoHost();
        Check("auto host changes hosting only");
        hosting = false; sessionStarted = false; core.PrepareJoin();
        Check("first join keeps epoch, floors and slot");
        mySlot = slot; core.AssignSlot(slot);
        Check("assign after binding cleanup");
        sessionEpoch = epoch; sessionStarted = true; core.AcceptClientEpoch(epoch);
        Check("client: before run reset");
        myFloor = 0; core.ResetLocalFloor();
        Check("client: before load input hold");
        myFloor = 1; core.PublishClientFloor(1);
        Check("client: first floor");
        myFloor = 9; core.PublishClientFloor(9);
        Check("client: later floor");
        mySlot = 0; core.ReleaseSlot();
        Check("disconnect keeps running session");
        mySlot = slot; core.AssignSlot(slot);
        Check("same-target rebind");
        ReturnToFoyer();
    }

#if A3_BRIDGE
    private void MigrationWrites()
    {
        sessionStarted = true; core.MigrationSetSessionStarted(true); Check("bridge started");
        hosting = true; core.MigrationSetHosting(true); Check("bridge hosting");
        hostFloorCounter = 13; core.MigrationSetHostFloorCounter(13); Check("bridge host floor");
        mySlot = 3; core.MigrationSetMySlot(3); Check("bridge slot");
        myFloor = 8; core.MigrationSetMyFloor(8); Check("bridge local floor");
        sessionEpoch = uint.MaxValue; core.MigrationSetSessionEpoch(uint.MaxValue); Check("bridge epoch");
        sessionStarted = false; core.MigrationSetSessionStarted(false); Check("bridge stop");
        hosting = false; core.MigrationSetHosting(false); Check("bridge leave");
        hostFloorCounter = 0; core.MigrationSetHostFloorCounter(0); Check("bridge clear host floor");
        mySlot = 0; core.MigrationSetMySlot(0); Check("bridge release");
        myFloor = 0; core.MigrationSetMyFloor(0); Check("bridge clear local floor");
        sessionEpoch = 0; core.MigrationSetSessionEpoch(0u); Check("bridge clear epoch");
    }
#endif

    public static void Main()
    {
        Type type = typeof(SessionAuthorityCore);
        PropertyInfo[] values = type.GetProperties(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        if (!type.IsNotPublic || values.Length != 6 || type.GetFields().Length != 0)
            throw new Exception("expected an internal core with six properties and no public fields");
        foreach (PropertyInfo value in values)
            if (value.CanWrite || !value.GetGetMethod(true).IsAssembly)
                throw new Exception("expected an internal read-only property: " + value.Name);

        SessionTrace host = new SessionTrace();
        host.Check("initial");
        host.hosting = true; host.core.EnableAutoHost();
        host.Check("auto host does not start a run");
        host.Leave();
        host.SeedClient();
        host.sessionStarted = false; host.hosting = true; host.core.OpenHostLobby();
        host.Check("open lobby");
        host.StartHost(uint.MaxValue, 1u);
        host.ReturnToFoyer();
        host.StartHost(0u, 1u);
        host.StartHost(1u, 2u);

        SessionTrace peer = new SessionTrace();
        peer.Check("second instance starts empty");
        peer.SeedClient();
        host.Check("isolation with distinct live floors and epochs");
        peer.Leave();
        peer.Client(0, 0u);
        peer.Client(1, uint.MaxValue);
        peer.Client(3, 1u);
        host.Check("host unaffected by client traces");
        peer.ContinueHost(1, uint.MaxValue, 0u, 1u);
        peer.ContinueHost(6, uint.MaxValue - 1u, uint.MaxValue, uint.MaxValue);
        host.Check("host unaffected by continuation and leave");

        int permanent = snapshots;
#if A3_BRIDGE
        new SessionTrace().MigrationWrites();
#endif
        Console.WriteLine("SessionAuthorityCore PASS snapshots={0} fields={1} permanent={2} bridge={3}",
            snapshots, snapshots * 6, permanent, snapshots - permanent);
    }
}
'@

New-Item -ItemType Directory -Path $work | Out-Null
try {
    [IO.File]::WriteAllText($fixture, $trace)
    & $csc /noconfig /nologo /langversion:5 /checked+ /warnaserror+ /target:exe "/out:$exe" @defines $source $fixture
    if ($LASTEXITCODE -ne 0) { throw "C# 5 compile failed: $LASTEXITCODE" }
    & $exe
    if ($LASTEXITCODE -ne 0) { throw "Session trace failed: $LASTEXITCODE" }
}
finally {
    [IO.File]::Delete($fixture)
    [IO.File]::Delete($exe)
    [IO.Directory]::Delete($work)
}
