#requires -Version 7.0
using namespace Microsoft.CodeAnalysis.CSharp
using namespace Microsoft.CodeAnalysis.CSharp.Syntax
$ErrorActionPreference = 'Stop'
$src = Join-Path $PSScriptRoot '../../../src'
foreach ($dll in 'Microsoft.CodeAnalysis','Microsoft.CodeAnalysis.CSharp') {
    Add-Type -Path (Join-Path $PSHOME "$dll.dll")
}
$options = [CSharpParseOptions]::Default.WithLanguageVersion([LanguageVersion]::CSharp5)
$keys = 'clientFloorWaitWire','clientFloorWaitHost','clientFloorWaitSlot','clientReadyAdvertisedEpoch','clientReadyAdvertisedFloor'
$pattern = '\b(' + ($keys -join '|') + ')\b'
function One($s,$regex) {
    $found = [regex]::Matches($s,$regex)
    if ($found.Count -ne 1) { throw "Expected exactly once: $regex" }
    $found[0].Value
}
function Audit($source,$path,$isCore) {
    $tree = [CSharpSyntaxTree]::ParseText($source,$options,$path)
    foreach ($d in $tree.GetDiagnostics()) { if ($d.Severity -eq 'Error') { throw "$path : $d" } }
    # Reject any field token outside the namespace-level owner, including assignments, ref/out and reads.
    if (!$isCore -and $source -cnotmatch $pattern -and $source -cnotmatch '\\[uU]') { return }
    $root = $tree.GetRoot()
    if ($isCore) {
        $ns = $root.Members[0]
        if ($root.Members.Count -ne 1 -or $ns -isnot [NamespaceDeclarationSyntax] -or
            $ns.Name.ToString() -cne 'EtgMultiplayer' -or $ns.Members.Count -ne 1) { throw 'Expected one type in namespace EtgMultiplayer' }
        $owner = $ns.Members[0]
        if ($owner -isnot [ClassDeclarationSyntax] -or $owner.Identifier.ValueText -cne 'FloorReadyCore' -or
            $owner.Modifiers.ToString() -cne 'internal sealed') { throw 'Core is not namespace-level internal sealed' }
        $fields = @()
        foreach ($m in $owner.Members) {
            if ($m -is [FieldDeclarationSyntax]) {
                if ($m.Modifiers.ToString() -cne 'private') { throw 'Exposed or shared storage' }
                foreach ($v in $m.Declaration.Variables) { $fields += $v.Identifier.ValueText }
            } elseif ($m -isnot [MethodDeclarationSyntax] -or $m.ReturnType.ToString() -cnotin 'bool','void' -or
                $m.ParameterList.ToString() -match '\b(ref|out)\b') { throw 'Unsafe surface' }
        }
        if ($fields.Count -ne 5 -or (Compare-Object $keys $fields -CaseSensitive)) { throw 'Unexpected fields' }
    }
    foreach ($token in $root.DescendantTokens()) {
        if ($token.ValueText -cin $keys -and (!$isCore -or !$owner.Span.Contains($token.Span))) {
            throw "External access: $path $($token.ValueText)"
        }
    }
}
$files = @(Get-ChildItem -LiteralPath $src -File -Recurse -Filter '*.cs')
$corePath = (Resolve-Path (Join-Path $src 'World/EtgMultiplayerFloorReadyCore.cs')).Path
$counts = @{}
foreach ($file in $files) {
    $s = [IO.File]::ReadAllText($file.FullName)
    Audit $s $file.FullName ($file.FullName -eq $corePath)
    if ($file.Name -cin 'EtgMultiplayerFloors.cs','EtgMultiplayerSession.cs') {
        $plugin = [CSharpSyntaxTree]::ParseText($s,$options).GetRoot().Members[0].Members[0]
        $n = 0
        foreach ($m in $plugin.Members) {
            if ($m -is [FieldDeclarationSyntax] -and $m.Modifiers.ToString() -notmatch '\b(static|const)\b') {
                $n += $m.Declaration.Variables.Count
            }
        }
        $counts[$file.Name] = $n
    }
}
if ($files.Count -lt 800 -or $counts.Count -ne 2) { throw 'Incomplete src scan' }
foreach ($bad in 'p.clientFloorWaitWire = wire;', 'F(ref clientFloorWaitSlot);', 'F(out clientReadyAdvertisedEpoch);') {
    try { Audit "class Outside { void Bad() { $bad } }" 'negative' $false }
    catch { if ($_.Exception.Message -like 'External access:*') { continue }; throw }
    throw "Missed negative $bad"
}
$f = [IO.File]::ReadAllText((Join-Path $src 'World/EtgMultiplayerFloors.cs'))
$s = [IO.File]::ReadAllText((Join-Path $src 'Session/EtgMultiplayerSession.cs'))
$core = [IO.File]::ReadAllText($corePath)
$transport = [IO.File]::ReadAllText((Join-Path $src 'Networking/EtgMultiplayerTransport.cs'))
$peer = One $transport '(?ms)^    public struct PeerHandle : IEquatable<PeerHandle>.*?^    \}'
$descriptorHeader = One $f '(?m)^        (?:private|internal) sealed class FloorDescriptor$'
$ownerField = One $f 'private readonly FloorReadyCore floorReadyCore = new FloorReadyCore\(\);'
$reset = One $f 'currentFloorDescriptor = null;\s*clientLoadingFloor = null;\s*floorReadyCore.ForgetAdvertisement\(\);\s*clientFloorWait = null;\s*floorReadyCore.ClearWait\(\);\s*floorsState.clientFloorWaitStartedAt = 0f;\s*floorsState.clientFloorNativeWaitStarted = floorsState.clientFloorWaitFailed = false;'
$assign = One $s '(?s)if \(firstSlotAssignment\) floorReadyCore.ForgetAdvertisement\(\);.*?floorReadyCore.RebindWait\(clientFloorWait, sessionEpoch, myFloor, manualPeer, wireSessionId, mySlot\);'
$null = One $f '(?s)SendTo\(ready, manualPeer\);.*?!floorReadyCore.HasAdvertised\(sessionEpoch, myFloor\)\)\s*RepublishLocalDoctorPresentation\(\);\s*floorReadyCore.RecordReadySent\(sessionEpoch, myFloor\);'
$null = One $core 'clientFloorWaitWire = Guid.Empty;\s*clientFloorWaitHost = default\(PeerHandle\);\s*clientFloorWaitSlot = 0;'
$methods = foreach ($name in 'BeginClientFloorWait','ClientFloorWaitMatches','ClientFloorWaitBelongsToCurrentFloor',
        'ClientFloorEstablished','ClientFloorWaitAllowsReady','ExplicitFloorRecoveryReady','ClientFloorWaitExpired') {
    One $f "(?ms)^        private (?:bool|void) $name\([^)]*\)\s*\{.*?^        \}"
}
$after = $counts['EtgMultiplayerFloors.cs']
"Roslyn C#5: $($files.Count) sources, Floors $($after+4)->$after, Session $($counts['EtgMultiplayerSession.cs']) unchanged, external assignment/ref/out=0, negatives=3"
# Compile real Core, actual wait/ready gates and PeerHandle; stub game dependencies only.
$code = $core + @"
namespace EtgMultiplayer {
    using System.Net;
    $peer
    public partial class EtgMultiplayerPlugin {
        $ownerField
        $($methods -join [Environment]::NewLine)
        void Assign(bool firstSlotAssignment) { $assign }
        void Reset() { $reset }
$descriptorHeader { public uint epoch; public int generation; }
        sealed class FloorState {
            public float clientFloorWaitStartedAt;
            public bool clientFloorNativeWaitStarted, clientFloorWaitFailed;
        }
        readonly FloorState floorsState = new FloorState();
        const float ClientFloorWaitSeconds = 180f;
        static class Time { public static float realtimeSinceStartup; }
        void ClearBossRevival() {}
        void ClearChestRevival() {}
        void ClearCookieRevival() {}
        void SetCoopChestMode(bool b) {}
        void ClearHeroSacrifice() {}
        bool FloorAlreadyStandsHere(FloorDescriptor f) { return true; }
        bool NativeFloorReady(FloorDescriptor f) { return true; }
        uint LocalLayoutHash() { return 1u; }
        bool RatMazeBaselineReady = true;
        FloorDescriptor clientFloorWait, currentFloorDescriptor, clientLoadingFloor;
        uint sessionEpoch;
        int myFloor, lastFollowedFloor;
        Guid wireSessionId;
        byte mySlot;
        PeerHandle manualPeer;
        static int checks;
        static void Check(bool ok, string label) {
            if (!ok) throw new Exception(label);
            ++checks;
        }
        bool DefaultReady() {
            return floorReadyCore.HasAdvertised(0u,-1) && !floorReadyCore.HasAdvertised(0u,0)
                && floorReadyCore.MatchesWait(Guid.Empty,default(PeerHandle),0,false);
        }
        public static void Run() {
            var a = new EtgMultiplayerPlugin();
            var b = new EtgMultiplayerPlugin();
            Check(a.DefaultReady() && b.DefaultReady() && a.floorReadyCore != b.floorReadyCore,"defaults");
            var oldWire = Guid.NewGuid();
            var oldHost = new PeerHandle { id = 4 };
            var floor = new FloorDescriptor { epoch = 7, generation = 8 };
            a.wireSessionId = oldWire; a.manualPeer = oldHost;
            a.currentFloorDescriptor = floor; a.sessionEpoch = 7;
            a.myFloor = a.lastFollowedFloor = 8;
            Time.realtimeSinceStartup = 2f;
            a.BeginClientFloorWait(floor);
            Check(a.ClientFloorWaitMatches() && !a.ExplicitFloorRecoveryReady(),"wait before assignment, no Ready");
            a.floorReadyCore.RecordReadySent(7,8);
            Check(a.ClientFloorEstablished() && b.DefaultReady(),"advertisement isolation");
            a.mySlot = 2;
            Check(!a.ClientFloorWaitMatches() && !a.ClientFloorWaitBelongsToCurrentFloor(),"wrong slot");
            a.Assign(true);
            Check(!a.ClientFloorEstablished() && a.floorReadyCore.HasAdvertised(0,-1) && a.ExplicitFloorRecoveryReady(),"first seat");
            a.mySlot = 0;
            Check(!a.ClientFloorWaitMatches() && a.ClientFloorWaitBelongsToCurrentFloor() && !a.ExplicitFloorRecoveryReady(),"slot zero only relaxes floor membership");
            a.wireSessionId = Guid.NewGuid();
            Check(!a.ClientFloorWaitBelongsToCurrentFloor() && !a.ClientFloorWaitAllowsReady(),"wrong wire");
            a.wireSessionId = oldWire; a.manualPeer = new PeerHandle { id = 5 };
            Check(!a.ClientFloorWaitBelongsToCurrentFloor(),"wrong host");
            a.manualPeer = oldHost; a.mySlot = 2; a.sessionEpoch = 9;
            Check(!a.ClientFloorWaitMatches() && !a.ClientFloorWaitAllowsReady(),"stale epoch");
            a.mySlot = 3; a.Assign(false); a.sessionEpoch = 7;
            Check(!a.ClientFloorWaitMatches(),"stale epoch cannot rebind");
            a.myFloor = 9; a.Assign(false); a.myFloor = 8;
            Check(!a.ClientFloorWaitMatches(),"stale generation cannot rebind");
            a.floorReadyCore.RecordReadySent(7,8);
            a.wireSessionId = Guid.NewGuid(); a.manualPeer = new PeerHandle { id = 8 };
            a.Assign(false);
            Check(a.ClientFloorWaitMatches() && a.ClientFloorEstablished(),"rebind preserves advertised");
            Check(!a.floorReadyCore.HasAdvertised(6,8) && !a.floorReadyCore.HasAdvertised(7,9),"exact advertised pair");
            var newWire = a.wireSessionId; a.wireSessionId = oldWire;
            Check(!a.ClientFloorWaitMatches() && !a.ClientFloorWaitBelongsToCurrentFloor(),"retired wire");
            a.wireSessionId = newWire;
            a.currentFloorDescriptor = new FloorDescriptor { epoch = 7, generation = 8 };
            Check(!a.ClientFloorWaitMatches(),"descriptor identity");
            a.currentFloorDescriptor = floor; Time.realtimeSinceStartup = 182f;
            Check(!a.ClientFloorWaitAllowsReady(),"expiry");
            a.floorsState.clientFloorWaitFailed = true;
            b.floorReadyCore.RecordReadySent(2,3);
            a.Reset(); a.Reset();
            Check(a.DefaultReady() && a.clientFloorWait == null && a.ClientFloorWaitAllowsReady()
                && a.floorsState.clientFloorWaitStartedAt == 0f && b.floorReadyCore.HasAdvertised(2,3),"idempotent reset isolation");
            a.Assign(false);
            Check(a.DefaultReady(),"absent waiter cannot rebind");
            Console.WriteLine("PASS T3-P2-W1-08: {0} C#5 checks; defaults, isolation, wire/epoch, slot zero, rebind, reset order",checks);
        }
    }
}
"@
$type = Add-Type -TypeDefinition $code -CompilerOptions '/langversion:5' -PassThru | Where-Object Name -ceq 'EtgMultiplayerPlugin'
$type::Run()
