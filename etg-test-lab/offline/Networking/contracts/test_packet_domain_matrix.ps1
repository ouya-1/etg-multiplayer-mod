#requires -Version 7.0
param(
    [ValidateSet('Inventory','Projection','Integrated','Final')][string]$Mode = 'Integrated',
    [ValidatePattern('^[0-9a-f]{8,40}$')][string]$Baseline = '68f9f7f9',
    [ValidateSet('All','Core','Session','Combat','Cross','B01','B02','B03','B04','B05','B06')][string]$Group = 'All'
)
$ErrorActionPreference = 'Stop'

. (Join-Path $PSScriptRoot '../../../contracts/PacketDomainProjection.ps1')

function Assert-Owners($Rows) {
    # Independent frozen test oracle: row = high nibble, column = low nibble.
    # Counts alone would accept a swap between two domains. 00 has no owner.
    $owners = @(
        '0211111111255115','4454433322446464','3323222222221233','3333223163333333'
        '6666666655665555','6666166666666666','2211622322665634','4333544333325515'
        '3221355555545566','4444226666666622','5555411111114454','3346644454344443'
        '3344414422444444','4444444222522546','4233322222265553','2224454455554423'
    ) -join ''
    $names = '','Session','Player','Combat','Actors','World','Economy'
    $map = @{}
    foreach ($row in $Rows) {
        $op = $row.Opcode
        if ($op -lt 1 -or $op -gt 255) { throw "Unexpected opcode $op" }
        if ($map.ContainsKey($op)) { throw ('Duplicate 0x{0:X2}' -f $op) }
        $map.Add($op,$row)
    }
    foreach ($op in 1..255) {
        if (!$map.ContainsKey($op)) { throw ('Missing 0x{0:X2}' -f $op) }
        $id = $owners[$op].ToString()
        $type = 'EtgMultiplayer.EtgMultiplayerPlugin+Packet' + $names[[int]$id]
        if ($map[$op].Domain -cne "B0$id" -or $map[$op].TypeName -cne $type) {
            throw ('WrongDomain 0x{0:X2}: expected B0{1}' -f $op,$id)
        }
    }
    $map
}

function Assert-Inventory($Index, $Label, $Map, $Reference) {
    $routes = Get-PacketLegacyCases $Index
    if (($routes.Counts.Values -join ',') -ne '255,39,61,42,21,13,33,23') {
        throw "$Label outer table counts: $($routes.Counts.Values -join ',')"
    }
    $controlField = Get-TestMember -Index $Index -TypeName EtgMultiplayer.WireProtocol -Kind Field -Name ControlScopedTypes
    $control = @($controlField.Node.Declaration.Variables[0].Initializer.Value.Initializer.Expressions | ForEach-Object { [int]$_.Token.Value })
    if ($control.Count -ne 20 -or 0x0C -notin $control -or 0xC5 -notin $control) { throw "$Label control set" }
    $same = $alias = $special = 0
    foreach ($op in 1..255) {
        $tag = '{0} 0x{1:X2}' -f $Label,$op
        $whole = $routes.Whole[$op]; $shape = $routes.Shape[$op]
        if (!$whole) { throw "$tag missing Whole" }
        if ($Reference -and ($whole.Name -cne $Reference.Whole[$op].Name -or $shape.Name -cne $Reference.Shape[$op].Name)) {
            throw "$tag baseline label mismatch"
        }
        if ($Map[$op].Special) {
            if ($shape) { throw "$tag special entered ordinary Shape" }
            switch ($Map[$op].Special) {
                Control { if ($op -notin $control -or $op -in 0x0C,0xC5) { throw "$tag control" } }
                Reject {
                    if ($op -notin 4,5 -or $whole.Section.Statements.ToString() -cne 'return false;') { throw "$tag rejection" }
                }
                Envelope { if ($op -ne 0x0F) { throw "$tag envelope" } }
                HitBatch { if ($op -ne 0x39) { throw "$tag batch" } }
                HitBatchAck { if ($op -ne 0x3A) { throw "$tag batch ACK" } }
                default { throw "$tag unknown special class" }
            }
            $special++
        } elseif (!$shape) { throw "$tag missing Shape" }
        elseif ($op -eq 0xF9) {
            if ($whole.Name -cne 'MsgMinigameAuthority' -or $shape.Name -cne 'MinigameAuthorityWire.Message') { throw "$tag alias" }
            $alias++
        } elseif ($whole.Name -ceq $shape.Name) { $same++ }
        else { throw "$tag unexpected alias: $($whole.Name) / $($shape.Name)" }
    }
    if ($routes.Whole.Count -ne 255 -or $routes.Shape.Count -ne 232 -or $same -ne 231 -or $alias -ne 1 -or $special -ne 23) {
        throw "$Label incomplete partition"
    }
    Write-Host "PASS $Label 255/255: Whole=255 Shape=232 same=$same alias=$alias (0xF9) special=$special (18+2+1+2)"
    $routes
}

# Metadata self-test only. No synthetic validator is counted as production coverage.
function Test-ValidatorLookup($Index) {
    $entry = Get-TestMember -Index $Index -Id 'T:EtgMultiplayer.PacketEntry'
    $parameters = 'byte[] data, int offset, int length, byte opcode, PacketEntry entry'
    $fixture = @"
namespace EtgMultiplayer {
    public partial class EtgMultiplayerPlugin {
        $($entry.Source)
        private static class PacketSession {
            internal static bool TryValidate(byte[] data) { throw new System.NotSupportedException(); }
            internal static bool TryValidate($parameters, out bool valid) { throw new System.NotSupportedException(); }
        }
        private static class PacketWorld {
            internal static bool TryValidate($parameters, ref bool valid) { throw new System.NotSupportedException(); }
        }
    }
}
"@
    $indexOnly = New-TestInputIndex -VirtualSource @(@{ Path='signature.cs'; Text=$fixture })
    $selected = Get-PacketDomainValidator $indexOnly B01
    if ($selected.Node.ParameterList.Parameters.Count -ne 6) { throw 'Wrong overload selected' }
    try { $null = Get-PacketDomainValidator $indexOnly B05 }
    catch { if ($_.Exception.Message -like 'TEST_INPUT_MISSING *PacketWorld.TryValidate*') { return }; throw }
    throw 'Lookup accepted ref instead of out'
}

function Test-InputAdapters($Index, $section) {
    # Use the production adapter, scratch, copy, slice and budget, with no game references.
    $type = 'EtgMultiplayer.EtgMultiplayerPlugin'
    $dispatcher = Get-TestMember -Index $Index -Id 'T:EtgMultiplayer.PacketValidationDispatcher'
    $declines = foreach ($name in 'PacketPlayer','PacketActors','WorldPacketShapePolicy','PacketEconomy','PacketSession') {
        "internal static class $name { internal static bool TryValidate(byte[] data,int offset,int length,byte opcode,PacketEntry entry,out bool valid) { valid=false; return false; } }"
    }
    $playerRules = Get-TestMember -Index $Index -Id 'T:EtgMultiplayer.PlayerPacketRules'
    $slice = Get-TestMember -Index $Index -Id 'T:EtgMultiplayer.PacketSlice'
    $packetInput = Get-PacketInputProjection $Index
    $wire = New-TestProjection -Index $Index -MemberIds @(
        'F:EtgMultiplayer.WireProtocol.DatagramBudget', 'F:EtgMultiplayer.WireProtocol.EnvelopeSize',
        'F:EtgMultiplayer.WireProtocol.MaxInnerPayload', 'F:EtgMultiplayer.WireProtocol.Revision',
        'F:EtgMultiplayer.WireProtocol.Magic', 'F:EtgMultiplayer.WireProtocol.MsgEnemyHitBatch'
    )
    $health = Get-TestMember -Index $Index -Id 'T:EtgMultiplayer.EnemyHealthWire'
    $projectile = Get-TestMember -Index $Index -Id 'T:EtgMultiplayer.ProjectileWire'
    $identityRevision = Get-TestMember -Index $Index -Id 'F:EtgMultiplayer.ParticipantIdentityFlow.ProtocolRevision'
    $revision = Get-TestMember -Index $Index -Id "F:$type.ProtocolRevision"
    $entry = Get-TestMember -Index $Index -Id 'T:EtgMultiplayer.PacketEntry'
    $program = @"
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
#if DISPATCH
$($dispatcher.Node.Parent.ToString())
#else
namespace EtgMultiplayer { $($entry.Source) }
#endif
namespace EtgMultiplayer {
$($packetInput.Usings)
#if DISPATCH
$($declines -join [Environment]::NewLine)
internal static class CombatPacketRules {
    internal static bool TryValidate(byte[] data,int offset,int length,byte opcode,bool whole,bool shape,out bool valid) {
        valid = whole && !shape;
        return opcode == WireProtocol.MsgEnemyHitBatch && !shape;
    }
}
#endif
$($packetInput.Source)
$($playerRules.Source)
internal static class ParticipantIdentityFlow { $($identityRevision.Source) }
$($slice.Source)
$($health.Source)
$($projectile.Source)
public static class WireProtocol { $($wire.Code) }
public static class PacketAdapterChecks {
    $($revision.Source)
    private static bool ActorsC2(byte[] data, int offset, int length, byte opcode, out bool valid) {
        switch (opcode) {
            $($section.ToString())
            default: valid = false; return false;
        }
    }
    private static int passed;
    private static void Check(bool ok, string label) {
        if (!ok) throw new Exception(label);
        passed++;
    }
    private static void Probe(byte[] packet, bool expected) {
        byte[] frame = new byte[packet.Length + 13];
        Buffer.BlockCopy(packet, 0, frame, 7, packet.Length);
        bool valid;
        Check(EnemyHealthWire.Validate(packet, ProtocolRevision) == expected, "C2 whole");
        Check(ActorsC2(frame, 7, packet.Length, 0xC2, out valid) && valid == expected, "C2 shifted");
    }
    private static void TestHealth() {
        Check(EnemyHealthWire.MaxRecords == 82, "capacity");
        foreach (int n in new int[] { 0, 1, 82, 83 }) {
            byte[] p = new byte[8 + 14*n];
            ProjectileWire.WriteUInt32(p, 0, WireProtocol.Magic);
            p[4] = 0xC2; p[6] = (byte)n; p[7] = ProtocolRevision;
            for (byte m = 0; m <= 3; m++) {
                p[5] = m;
                Probe(p, m <= 2 && (n == 1 || n == 82));
            }
            if (n != 82) continue;
            p[5] = 0;
            foreach (int i in new int[] { 0, 4, 7 }) {
                p[i] ^= 1; Probe(p, false); p[i] ^= 1;
            }
            foreach (int field in new int[] { 2, 6 }) {
                int at = 8 + 81*14 + field;
                foreach (float v in new float[] { float.NaN, float.PositiveInfinity, float.NegativeInfinity }) {
                    ProjectileWire.WriteSingle(p, at, v); Probe(p, false);
                }
                ProjectileWire.WriteSingle(p, at, -float.MaxValue); Probe(p, true);
            }
            byte[] shifted = new byte[p.Length + 11];
            Buffer.BlockCopy(p, 0, shifted, 5, p.Length);
            long start = 0;
            for (int i = -256; i < 8192; ++i) {
                if (i == 0) start = GC.GetAllocatedBytesForCurrentThread();
                bool valid;
                if (!EnemyHealthWire.Validate(p, ProtocolRevision)
                    || !ActorsC2(shifted, 5, p.Length, 0xC2, out valid) || !valid)
                    throw new Exception("C2 warmed validation failed");
            }
            long bytes = GC.GetAllocatedBytesForCurrentThread() - start;
            if (bytes != 0) throw new Exception("C2 allocated " + bytes);
            Check(!EnemyHealthWire.ValidateRange(p, int.MaxValue, p.Length, ProtocolRevision), "offset overflow");
            Check(!EnemyHealthWire.ValidateRange(p, 1, int.MaxValue, ProtocolRevision), "length overflow");
            Array.Resize(ref p, p.Length + 1); Probe(p, false);
            Array.Resize(ref p, p.Length - 2); Probe(p, false);
        }
    }
    public static void Main() {
        Check(string.Join(",", Enum.GetNames(typeof(PacketEntry))) == "Whole,Slice,Shape", "entry kinds");
#if DISPATCH
        byte[] hit = new byte[8];
        BitConverter.GetBytes(WireProtocol.Magic).CopyTo(hit, 0);
        hit[4] = WireProtocol.MsgEnemyHitBatch;
        bool valid;
        Check(PacketValidationDispatcher.IsCompletePacketCore(hit, 0, 8, PacketEntry.Whole), "Whole routed to probe");
        Check(!PacketValidationDispatcher.IsCompletePacket(hit, 0, 8), "exact Slice keeps caller mode");
        Check(!PacketValidationDispatcher.TryValidatePacketRange(hit, 0, 8, out valid) && !valid, "batch deferred");
        Check(!PacketValidationDispatcher.TryValidatePacketShape(hit, 0, 8, hit[4], out valid) && !valid, "Shape declines");
        hit[0] ^= 1;
        Check(PacketValidationDispatcher.TryValidatePacketRange(hit, 0, 8, out valid) && !valid, "bad header rejected");
#endif
        int n = WireProtocol.DatagramBudget;
        byte[] b = new byte[n + 19];
        for (int i = 0; i < b.Length; i++) b[i] = (byte)(i % 251);
        Check(PacketInput.Exact(b, 0, b.Length) == b, "exact array, even over budget");
        PacketSlice view = PacketInput.Slice(b, 17, 4);
        b[17] = 201;
        Check(view.Length == 4 && view[0] == 201 && view[3] == b[20], "borrowed slice");
        byte[] prefix = PacketInput.Exact(b, 0, 4);
        Check(prefix.Length == 4 && prefix[0] == b[0] && prefix[3] == b[3], "offset zero with tail");
        byte[] shifted = PacketInput.Exact(b, 17, 4);
        Check(shifted == prefix && shifted[0] == 201 && shifted[3] == b[20], "same-length scratch refreshed");
        byte[] edge = PacketInput.Exact(b, 17, n);
        Check(edge.Length == n && edge[0] == b[17] && edge[n - 1] == b[n + 16], "budget boundary");
        Check(edge == PacketInput.Exact(b, 0, n), "budget scratch reused");
        byte[] large = PacketInput.Exact(b, 17, n + 1);
        Check(large.Length == n + 1 && large[0] == 201 && large[n] == b[n + 17], "large slice copy");
        Check(large != PacketInput.Exact(b, 17, n + 1), "no large scratch");
        byte[] owned = PacketInput.CopyOwned(b, 17, 4);
        b[17] = 42;
        Check(owned != shifted && owned[0] == 201 && PacketInput.Exact(b, 17, 4)[0] == 42 && owned[0] == 201,
            "owned bytes survive source and scratch reuse");
        Check(PacketInput.CopyOwned(owned, 0, owned.Length) != owned, "even an exact owned copy is distinct");
        Check(PlayerPacketRules.IsCompleteRunStatsPacket(548, 2, ProtocolRevision, 268, 4)
            && !PlayerPacketRules.IsCompleteRunStatsPacket(548, 2, ProtocolRevision, 268, 1), "run stats limit");
        Check(PlayerPacketRules.IsCompleteSpectrePhasePacket(24, ProtocolRevision, 24)
            && !PlayerPacketRules.IsCompleteSpectrePhasePacket(25, ProtocolRevision, 24), "spectre exact size");
        Check(!PlayerPacketRules.IsCompleteVitals0x34Packet(125, 104)
            && PlayerPacketRules.IsCompleteVitals0x35Packet(125, 1, 104), "only snapshots allow a tail");
        byte[] frame = new byte[31];
        frame[10] = ProtocolRevision;
        frame[11] = 1;
        frame[22] = 128;
        Check(PlayerPacketRules.IsCompleteSuperhotPacket(frame, 3, 24, false, 24)
            && !PlayerPacketRules.IsCompleteSuperhotPacket(frame, 3, 24, true, 24), "signed count only on reports");
        TestHealth();
        Console.WriteLine(passed);
    }
}
}
"@
    $csc = Get-TestInputPlainItem (Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe')
    $parent = Get-TestInputPlainItem $env:TEMP
    $temp = Join-Path $parent.FullName ("etgm-b00-$PID-" + [Guid]::NewGuid().ToString('N'))
    $src = Join-Path $temp 'Adapter.cs'; $exe = Join-Path $temp 'Adapter.exe'
    $previous = $env:TEMP,$env:TMP
    $null = New-Item -Path $temp -ItemType Directory
    try {
        $env:TEMP = $env:TMP = $temp
        [IO.File]::WriteAllText($src, $program, [Text.UTF8Encoding]::new($true))
        & $csc.FullName /nologo /noconfig /langversion:5 /target:exe "/out:$exe" $src
        if ($LASTEXITCODE) { throw "C# 5 adapter compilation exit $LASTEXITCODE" }
        $count = & $exe
        if ($LASTEXITCODE -or $count -ne '76') { throw "Adapter exit $LASTEXITCODE checks=$count" }
        Write-Host "PASS input, player rules and C2 without plugin or dispatcher: $count; C2 warm=8192 allocated=0B (.NET Framework csc /langversion:5)"
        & $csc.FullName /nologo /noconfig /langversion:5 /define:DISPATCH /target:exe "/out:$exe" $src
        if ($LASTEXITCODE) { throw "C# 5 dispatcher compilation exit $LASTEXITCODE" }
        $count = & $exe
        if ($LASTEXITCODE -or $count -ne '81') { throw "Dispatcher exit $LASTEXITCODE checks=$count" }
        Write-Host 'PASS dispatcher without plugin: production header and entry modes, six domain probes'
    } finally {
        $env:TEMP,$env:TMP = $previous
        foreach ($path in $src,$exe) { if (Test-Path -LiteralPath $path) { (Get-TestInputPlainItem $path).Delete() } }
        (Get-TestInputPlainItem $temp).Delete()
    }
}

$rows = @(Get-PacketDomainMap | Sort-Object Opcode)
$map = Assert-Owners $rows
$swapped = @($rows | ForEach-Object { $_.PSObject.Copy() })
$swapped[0x24 - 1].Opcode = 0x37
$swapped[0x37 - 1].Opcode = 0x24
$negative = @{ Duplicate=($rows + $rows[0]); Missing=$rows[1..254]; WrongDomain=$swapped }
foreach ($name in $negative.Keys) {
    try { $null = Assert-Owners $negative[$name] }
    catch { if ($_.Exception.Message.StartsWith("$name ")) { continue }; throw }
    throw "Undetected $name"
}
$sets = @{ All='B01 B02 B03 B04 B05 B06'; Session='B01 B02 B03 B05'; Combat='B01 B03'; Cross='B03 B04 B05 B06' }
$focus = if ($Group -eq 'Core') { $sets.All } elseif ($sets[$Group]) { $sets[$Group] } else { $Group }
$summary = foreach ($domain in $focus.Split(' ')) { "$domain=$(@(Get-PacketDomainMap -Domain $domain).Count)" }
Write-Host "PASS owners 255/255 ($Group focus: $summary); negative controls 3/3 (duplicate, missing, wrong-domain swap)"
# Legacy tables exist only at the frozen commit, never in the current checkout.
if ($Mode -eq 'Inventory') {
    $commit = git --no-pager --no-optional-locks --no-replace-objects --no-lazy-fetch -C ([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../../..'))) rev-parse --verify "$Baseline^{commit}"
    if ($LASTEXITCODE -or $commit -cne '68f9f7f98818be122b3e271238a0345cee4ea23c') {
        throw 'Inventory requires the frozen 68f9f7f9 baseline.'
    }
    $old = New-PacketDomainIndex -Baseline $Baseline
    $null = Assert-Inventory $old $Baseline $map
}
$current = New-PacketDomainIndex

# Compare executable syntax only; comments cannot fake a route.
function Tokens($node) { ($node.DescendantTokens() | ForEach-Object Text) -join '' }
$owner = 'EtgMultiplayer.EtgMultiplayerPlugin'
function PluginMethod([string]$name) {
    Get-TestMember -Index $current -TypeName $owner -Kind Method -Name $name
}
$dispatcherOwner = 'EtgMultiplayer.PacketValidationDispatcher'
function DispatchMethod([string]$name) { Get-TestMember -Index $current -TypeName $dispatcherOwner -Kind Method -Name $name }
$core = DispatchMethod TryValidatePacketCore
$order = 'Player','Actors','Combat','World','Economy','Session'
$calls = foreach ($d in $order) {
    if ($d -ceq 'Combat') { 'CombatPacketRules.TryValidate(data,offset,length,opcode,entry==PacketEntry.Whole,entry==PacketEntry.Shape,outvalid)' }
    elseif ($d -ceq 'World') { 'WorldPacketShapePolicy.TryValidate(data,offset,length,opcode,entry,outvalid)' }
    else { "Packet$d.TryValidate(data,offset,length,opcode,entry,outvalid)" }
}
if ((Tokens $core.Node.Body) -cne ('{return' + ($calls -join '||') + ';}')) {
    throw 'PacketValidation: expected six ownership routes with unchanged arguments'
}
$entries = Get-PacketEntryMembers $current
$paths = @{
    Whole = 'returnIsCompletePacketCore(data,0,data==null?0:data.Length,PacketEntry.Whole);'
    Slice = 'returnglobal::EtgMultiplayer.PacketValidationDispatcher.IsCompletePacket(data,offset,length);'
    Range = 'returnglobal::EtgMultiplayer.PacketValidationDispatcher.TryValidatePacketRange(data,offset,length,outvalid);'
    Shape = 'returnglobal::EtgMultiplayer.PacketValidationDispatcher.TryValidatePacketShape(data,offset,length,opcode,outvalid);'
}
foreach ($key in $paths.Keys) {
    if ((Tokens $entries[$key].Node.Body.Statements.Last()) -cne $paths[$key]) { throw "Entry drift: $key" }
}
$dispatchRoutes = @{
    IsCompletePacket = 'returnIsCompletePacketCore(data,offset,length,PacketEntry.Slice);'
    TryValidatePacketRange = 'returnTryValidatePacketCore(data,offset,length,opcode,PacketEntry.Slice,outvalid);'
    TryValidatePacketShape = 'returnTryValidatePacketCore(data,offset,length,opcode,PacketEntry.Shape,outvalid);'
}
foreach($key in $dispatchRoutes.Keys) {
    if ((Tokens (DispatchMethod $key).Node.Body.Statements.Last()) -cne $dispatchRoutes[$key]) { throw "Dispatcher route drift: $key" }
}
$complete = DispatchMethod IsCompletePacketCore
if ((Tokens $complete.Node.Body.Statements.Last()) -cne 'returnTryReadPacketOpcode(data,offset,length,outopcode)&&TryValidatePacketCore(data,offset,length,opcode,entry,outvalid)&&valid;') {
    throw 'IsCompletePacketCore must require both ownership and validity'
}
$seen = @{}
foreach ($domain in $sets.All.Split(' ')) {
    $validator = switch ($domain) {
        B03 { Get-TestMember -Index $current -TypeName EtgMultiplayer.CombatPacketRules -Kind Method -Name TryValidate }
        default { Get-PacketDomainValidator $current $domain }
    }
    foreach ($case in Get-PacketOuterCases $current $validator) {
        $op = $case.Opcode
        if ($seen.ContainsKey($op)) { throw ('Duplicate case 0x{0:X2}' -f $op) }
        if (!$map.ContainsKey($op) -or $map[$op].Domain -cne $domain) { throw ('WrongDomain {0}: 0x{1:X2}' -f $domain,$op) }
        $seen.Add($op,$case)
    }
}
foreach ($op in 1..255) { if (!$seen.ContainsKey($op)) { throw ('Missing case 0x{0:X2}' -f $op) } }
Write-Host "PASS PacketValidation Whole/Slice/Range/Shape -> $order; unique labels=$($seen.Count)/255 duplicate cases=0"
$section = $seen[0xC2].Section
$wrapper = Get-TestMember -Index $current -Id 'M:EtgMultiplayer.EnemyHealthWire.Validate(System.Byte[],System.Byte)'
$handler = PluginMethod HandleEnemyHealth
$receive = Get-TestMember -Index $current -TypeName 'EtgMultiplayer.EnemyHealthReplication' -Kind Method -Name Receive
if ((Tokens $section) -cne 'caseEnemyHealthWire.Message:valid=EnemyHealthWire.ValidateRange(data,offset,length,WireProtocol.Revision);returntrue;' -or
    (Tokens $wrapper.Node.Body) -cne '{returnValidateRange(data,0,data==null?0:data.Length,revision);}' -or
    (Tokens $handler.Node.Body) -cne '{EnemyHealthReplication.Receive(newEnemyHealthPort(this),data);}' -or
    (Tokens $receive.Node.Body.Statements[1]) -cne 'if(!EnemyHealthWire.Validate(data,HealthPort.Revision))return;' -or
    !(Tokens $receive.Node.Body).Contains('EnemyHealthWire.ReadRecord(data,i,outrawId,outcurrent,outmax,outseq)')) {
    throw 'C2 must share EnemyHealthWire.ValidateRange before decoding'
}
Write-Host 'PASS 0xC2 PacketActors and HandleEnemyHealth share EnemyHealthWire.ValidateRange'
Test-ValidatorLookup $current
Test-InputAdapters $current $section
