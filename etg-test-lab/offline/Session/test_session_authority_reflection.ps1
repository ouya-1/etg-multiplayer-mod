#requires -Version 7.0
$ErrorActionPreference = 'Stop'
. (Join-Path ((Join-Path $PSScriptRoot '../../..')) 'tools/test_input_index.ps1')
$files = @(
    '../../probes/RealPlayProbe.cs',
    '../../probes/FourPlayerScenario.cs',
    '../../probes/FourPlayerFoyerScenario.cs',
    '../../support/RealPlayRoomSnapshotFixture.cs',
    '../../support/restored-companions/DropInfoVisualHarness.cs',
    '../../support/restored-companions/P527VisualHarness.cs',
    '../../support/restored-companions/ReportedIssuesProbe.cs',
    '../../support/WorldPacketOwnershipTests.cs',
    # Bind StateOwner's parameter against the actual product declaration; this is index-only.
    '../../../src/Session/EtgMultiplayerSessionAuthorityAccess.cs'
)
$index = New-TestInputIndex -SourceFiles @($files | ForEach-Object { Join-Path $PSScriptRoot $_ })

# Compile actual reflection helpers, including the two FourPlayer partials. Only the plugin shapes,
# Harmony field lookup and the Unity-dependent outer fixtures are substitutes.
function Members([string]$owner, [string]$names) {
    foreach ($name in $names.Split(' ')) {
        $kind = if ($name -in 'Hidden','AnyMember','Members') { 'Field' } else { 'Method' }
        (Get-TestMember -Index $index -TypeName $owner -Kind $kind -Name $name).Source
    }
}
$receiver = Get-TestMember -Index $index -TypeName WorldPacketOwnershipTests -Kind Method -Name NewReceiver
$setup = foreach ($statement in $receiver.Node.Body.Statements) {
    if ($statement -is [Microsoft.CodeAnalysis.CSharp.Syntax.ForEachStatementSyntax]) { break }
    $statement.ToString()
}
$source = @'
using System;
using System.Reflection;
using System.Globalization;
using EtgMultiplayer;
namespace EtgMultiplayer {
#if !A2
    // Standalone A1 contract for a checkout before A2. Never substitute for a present core.
    internal sealed class SessionAuthorityCore {
        private bool sessionStarted, hosting;
        private int hostFloorCounter, myFloor;
        private byte mySlot;
        private uint sessionEpoch;
        internal bool SessionStarted { get { return sessionStarted; } }
        internal bool Hosting { get { return hosting; } }
        internal int HostFloorCounter { get { return hostFloorCounter; } }
        internal byte MySlot { get { return mySlot; } }
        internal int MyFloor { get { return myFloor; } }
        internal uint SessionEpoch { get { return sessionEpoch; } }
    }
#endif
    internal sealed class EtgMultiplayerPlugin {
        private bool HasManualPeer;
        private object manualPeer;
        private Guid wireSessionId;
        // Receiver initialization uses the real generic recovery gate. Neither carried value is populated here.
        private readonly ClientRecoveryGateCore.State<object, object> clientRecoveryGate =
            new ClientRecoveryGateCore.State<object, object>();
        private bool IsClient { get { return HasManualPeer; } }
#if LEGACY
        private bool sessionStarted, hosting;
        private int hostFloorCounter, myFloor;
        private byte mySlot;
        private uint sessionEpoch;
#elif MODERN
        private readonly SessionAuthorityCore stateForTest = new SessionAuthorityCore();
        private bool sessionStarted { get { return stateForTest.SessionStarted; } }
        private bool hosting { get { return stateForTest.Hosting; } }
        private int hostFloorCounter { get { return stateForTest.HostFloorCounter; } }
        private byte mySlot { get { return stateForTest.MySlot; } }
        private int myFloor { get { return stateForTest.MyFloor; } }
        private uint sessionEpoch { get { return stateForTest.SessionEpoch; } }
#endif
    }
}
static class AccessTools {
    internal static FieldInfo Field(Type type, string name) {
        return type.GetField(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
    }
}
// Framework 4.x equivalent of the CoreCLR API used by the ownership test.
static class RuntimeHelpers {
    internal static object GetUninitializedObject(Type type) {
        return System.Runtime.Serialization.FormatterServices.GetUninitializedObject(type);
    }
}
'@
$readers = [ordered]@{
    RealPlayProbe = 'Hidden StateOwner StateField Field'
    FourPlayerScenario = 'Hidden Field IsSessionMember FieldOr ProductValue ProductCounter'
    DropInfoVisualHarness = 'Hidden AnyMember FieldObject Field'
    P527VisualHarness = 'Hidden AnyMember FieldObject Field'
    ReportedIssuesProbe = 'Field SessionCoreField Set'
}
foreach ($owner in $readers.Keys) {
    $extras = switch ($owner) {
        FourPlayerScenario {
            'void Log(string ignored) {}
             internal T Optional<T>(string name, T fallback) { return FieldOr<T>(name, fallback); }
             internal string Text(string name) { return ProductValue(name); }
             internal long Count(string name) { return ProductCounter(name); }'
        }
        ReportedIssuesProbe { 'internal void Write(string name, object value) { Set(name, value); }' }
    }
    $source += @"
class $owner {
    private EtgMultiplayerPlugin mod;
    internal $owner(EtgMultiplayerPlugin plugin) { mod = plugin; }
    $((Members $owner $readers[$owner]) -join [Environment]::NewLine)
    public T Read<T>(string name) { return Field<T>(name); }
    $extras
}
"@
}
$source += @"
class RoomSnapshotFixture {
    private object modInstance;
    private bool reflectedHosting, reflectedClient, reflectedSessionStarted, reflectedListening;
    private int reflectedPeers, reflectedMask, reflectedMembers, reflectedSlot, listeningPort;
    private string failure;
    private object FindModPluginInstance() { return null; }
    private void FailFoyer(string status, string detail) { failure = status; }
    internal RoomSnapshotFixture(object plugin) { modInstance = plugin; }
    $((Members RoomSnapshotFixture 'Hidden SessionValue ModField ModMember CounterValue RefreshReflectedState') -join [Environment]::NewLine)
    internal T Read<T>(string name) { return SessionValue<T>(name); }
    internal string Snapshot() {
        if (!RefreshReflectedState()) return failure;
        return reflectedHosting + ":" + reflectedSessionStarted + ":" + reflectedSlot;
    }
}
static class World {
    private static Type plugin = typeof(EtgMultiplayerPlugin);
    private static object peerHandle = new object();
    private static Guid Session = Guid.NewGuid();
    $((Members WorldPacketOwnershipTests 'Members Read SessionCoreField InitializeSessionCore Set') -join [Environment]::NewLine)
    internal static object Get(object p, string name) { return Read(p, name); }
    internal static void Write(object p, string name, object value) { Set(p, name, value); }
    internal static EtgMultiplayerPlugin Receiver(bool client) {
        $($setup -join [Environment]::NewLine)
        return (EtgMultiplayerPlugin)instance;
    }
}
"@
$source += @'
static class Verify {
    private static int passed;
    static void Check(string label, object expected, Func<object> run, Type error) {
        object actual;
        try { actual = run(); }
        catch (Exception e) {
            if (e.GetBaseException().GetType() != error) throw new Exception(label, e);
            passed++;
            return;
        }
        if (error != null || !object.Equals(expected, actual))
            throw new Exception(label + " expected " + (error == null ? expected : error) + " got " + actual);
        passed++;
    }
    static void ReadAll<T>(EtgMultiplayerPlugin p, string name, T value, Type error) {
        FourPlayerScenario four = new FourPlayerScenario(p);
        Check("real/" + name, value, delegate { return new RealPlayProbe(p).Read<T>(name); }, error);
        Check("four/" + name, value, delegate { return four.Read<T>(name); }, error);
        Check("optional/" + name, value, delegate { return four.Optional<T>(name, default(T)); }, error);
        Check("foyer/" + name, value.ToString(), delegate { return four.Text(name); }, error);
        Check("counter/" + name, Convert.ToInt64(value), delegate { return four.Count(name); }, error);
        Check("room/" + name, value, delegate { return new RoomSnapshotFixture(p).Read<T>(name); }, error);
        Check("drop/" + name, value, delegate { return new DropInfoVisualHarness(p).Read<T>(name); }, error);
        Check("p527/" + name, value, delegate { return new P527VisualHarness(p).Read<T>(name); }, error);
        Check("reported/" + name, value, delegate { return new ReportedIssuesProbe(p).Read<T>(name); }, error);
        Check("world/" + name, value, delegate { return World.Get(p, name); }, error);
    }
    static void RoundTrip<T>(EtgMultiplayerPlugin p, string name, T value, Type error) {
        ReportedIssuesProbe reported = new ReportedIssuesProbe(p);
        Type writeError = error == typeof(NullReferenceException) ? typeof(InvalidOperationException) : error;
        Check("world write/" + name, value, delegate { World.Write(p, name, value); return World.Get(p, name); }, writeError);
        ReadAll(p, name, value, error);
        Check("reported write/" + name, default(T), delegate {
            reported.Write(name, default(T)); return World.Get(p, name);
        }, writeError);
    }
    static void Exercise(EtgMultiplayerPlugin p, Type error) {
        RoundTrip(p, "sessionStarted", true, error);
        RoundTrip(p, "hosting", true, error);
        RoundTrip(p, "hostFloorCounter", 17, error);
        RoundTrip(p, "mySlot", (byte)3, error);
        RoundTrip(p, "myFloor", 23, error);
        RoundTrip(p, "sessionEpoch", uint.MaxValue, error);
        Check("snapshot", error == null ? "False:False:0" : "INVALID(fixture:session-reflection)",
            delegate { return new RoomSnapshotFixture(p).Snapshot(); }, null);
    }
    public static void Main() {
        EtgMultiplayerPlugin p = new EtgMultiplayerPlugin();
        FourPlayerScenario four = new FourPlayerScenario(p);
        Check("optional legacy counter", 27, delegate { return four.Optional<int>("absentCounter", 27); }, null);
        Check("optional diagnostic", "?", delegate { return four.Text("absentCounter"); }, null);
#if MISSING
        Exercise(p, typeof(MissingMemberException));
#else
        Exercise(p, null);
        EtgMultiplayerPlugin host = World.Receiver(false), client = World.Receiver(true);
        ReadAll(host, "hosting", true, null);
        ReadAll(client, "hosting", false, null);
        ReadAll(host, "sessionEpoch", 7u, null);
        ReadAll(client, "myFloor", 2, null);
        ReadAll(host, "hostFloorCounter", 2, null);
        World.Write(host, "mySlot", (byte)3);
        Check("receiver/host", "True:True:3", delegate { return new RoomSnapshotFixture(host).Snapshot(); }, null);
        Check("receiver/client", "False:True:0", delegate { return new RoomSnapshotFixture(client).Snapshot(); }, null);
        World.Write(client, "sessionStarted", false);
        ReadAll(client, "sessionStarted", false, null);
        ReadAll(host, "sessionStarted", true, null);
#endif
#if MODERN
        Exercise((EtgMultiplayerPlugin)RuntimeHelpers.GetUninitializedObject(typeof(EtgMultiplayerPlugin)),
            typeof(NullReferenceException));
#endif
        Console.WriteLine("PASS checks=" + passed);
    }
}
'@

$csc = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$temp = Get-TestInputPlainItem $env:TEMP
$scratch = Join-Path $temp.FullName ("etgm-a1-2478-$PID-" + [guid]::NewGuid().ToString('N'))
$oldTmp = $env:TMP
$null = New-Item -ItemType Directory -Path $scratch
try {
    $env:TMP = $env:TEMP = $scratch
    $path = Join-Path $scratch 'Reflection.cs'
    $exe = Join-Path $scratch 'Reflection.exe'
    [IO.File]::WriteAllText($path, $source, [Text.UTF8Encoding]::new($true))
    $gateSource = (Get-TestInputPlainItem (Join-Path $PSScriptRoot '../../../src/Session/EtgMultiplayerClientRecoveryGateCore.cs')).FullName
    $sources = @($path,$gateSource)
    $define = ''
    $core = @(Get-EtgmSourceFile (Join-Path $PSScriptRoot '../../../src') | Where-Object Name -eq 'EtgMultiplayerSessionAuthorityCore.cs')
    if ($core.Count -gt 1) { throw 'Ambiguous EtgMultiplayerSessionAuthorityCore.cs' }
    if ($core.Count -eq 1) {
        $sources += (Get-TestInputPlainItem $core[0].FullName).FullName
        $define = ';A2'
        'Core: A2 source; plugin aliases: fixture'
    } else { 'Core: pre-A2 fixture; plugin aliases: fixture' }
    foreach ($shape in 'LEGACY','MODERN','MISSING') {
        & $csc /nologo /noconfig /langversion:5 /target:exe /nowarn:0169,0414,0649 "/define:$shape$define" "/out:$exe" @sources
        if ($LASTEXITCODE) { throw "$shape compilation failed: $LASTEXITCODE" }
        "$shape (.NET Framework C# 5)"
        & $exe
        if ($LASTEXITCODE) { throw "$shape reflection contract failed: $LASTEXITCODE" }
    }
} finally {
    $env:TEMP = $temp.FullName
    $env:TMP = $oldTmp
    [IO.File]::Delete($path)
    [IO.File]::Delete($exe)
    [IO.Directory]::Delete($scratch)
}
