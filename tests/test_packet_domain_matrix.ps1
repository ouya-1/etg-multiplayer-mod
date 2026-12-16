#requires -Version 7.0
param(
    [ValidateSet('Inventory','Projection','Integrated','Final')][string]$Mode = 'Inventory',
    [ValidatePattern('^[0-9a-f]{8,40}$')][string]$Baseline = '68f9f7f9',
    [ValidateSet('All','Core','Session','Combat','Cross','B01','B02','B03','B04','B05','B06')][string]$Group = 'All'
)
$ErrorActionPreference = 'Stop'
if ($Mode -ne 'Inventory') { throw "NOT RUN: $Mode ($Group) needs the later domain fixtures and integration gates." }
. (Join-Path $PSScriptRoot 'PacketDomainProjection.ps1')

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
    $entry = Get-TestMember -Index $Index -Id 'T:EtgMultiplayer.EtgMultiplayerPlugin.PacketEntry'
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

function Test-InputAdapters($Index) {
    # Use the production adapter, scratch, copy, slice and budget, with no game references.
    $type = 'EtgMultiplayer.EtgMultiplayerPlugin'
    $members = New-TestProjection -Index $Index -MemberIds @(
        "T:$type.PacketEntry", "T:$type.PacketInput", "T:$type.CompletePacketScratch",
        "M:$type.CopyPacket(System.Byte[],System.Int32,System.Int32)"
    )
    $slice = Get-TestMember -Index $Index -Id 'T:EtgMultiplayer.PacketSlice'
    $budget = Get-TestMember -Index $Index -Id 'F:EtgMultiplayer.WireProtocol.DatagramBudget'
    $program = @"
using System;
namespace EtgMultiplayer {
$($slice.Source)
public static class WireProtocol { $($budget.Source) }
public partial class EtgMultiplayerPlugin {
$($members.Code)
    private static int passed;
    private static void Check(bool ok, string label) {
        if (!ok) throw new Exception(label);
        passed++;
    }
    public static void Main() {
        Check(string.Join(",", Enum.GetNames(typeof(PacketEntry))) == "Whole,Slice,Shape", "entry kinds");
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
        Console.WriteLine(passed);
    }
}
}
"@
    $csc = Get-TestInputPlainItem (Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe')
    $parent = Get-TestInputPlainItem (Split-Path -Parent (Split-Path -Parent $PSScriptRoot))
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
        if ($LASTEXITCODE -or $count -ne '9') { throw "Adapter exit $LASTEXITCODE checks=$count" }
        Write-Host "PASS adapter $count/9 (.NET Framework csc /langversion:5)"
    } finally {
        $env:TEMP,$env:TMP = $previous
        foreach ($path in $src,$exe) { if (Test-Path -LiteralPath $path) { (Get-TestInputPlainItem $path).Delete() } }
        (Get-TestInputPlainItem $temp).Delete()
    }
}

$commit = git --no-pager --no-optional-locks --no-replace-objects --no-lazy-fetch -C (Split-Path -Parent $PSScriptRoot) rev-parse --verify "$Baseline^{commit}"
if ($LASTEXITCODE -or $commit -cne '68f9f7f98818be122b3e271238a0345cee4ea23c') {
    throw 'Inventory requires the frozen 68f9f7f9 baseline.'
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
$old = New-PacketDomainIndex -Baseline $Baseline
$reference = Assert-Inventory $old $Baseline $map
$current = New-PacketDomainIndex
$null = Assert-Inventory $current 'worktree' $map $reference
# B00 precedes the six validators. Check each real nested type when it exists;
# an absent domain is pending, never a passing production projection.
$present = 0
foreach ($domain in $sets.All.Split(' ')) {
    $expected = @(Get-PacketDomainMap -Domain $domain)
    if (!$current.Compilation.GetTypeByMetadataName($expected[0].TypeName)) { continue }
    $validator = Get-PacketDomainValidator $current $domain
    $seen = @{}
    foreach ($case in Get-PacketOuterCases $current $validator) {
        if ($map[$case.Opcode].Domain -cne $domain) { throw ('WrongDomain {0}: 0x{1:X2}' -f $domain,$case.Opcode) }
        if ($seen.ContainsKey($case.Opcode)) { throw ('Duplicate {0}: 0x{1:X2}' -f $domain,$case.Opcode) }
        $seen[$case.Opcode] = $true
    }
    foreach ($op in $expected.Opcode) {
        if (!$seen.ContainsKey($op)) { throw ('Missing {0}: 0x{1:X2}' -f $domain,$op) }
    }
    $present++
}
Write-Host "Candidate validator tables found=$present/6 pending=$(6-$present)"
Test-ValidatorLookup $current
Write-Host 'PASS metadata self-test 2/2 (overload, ref/out; fixture only)'
Test-InputAdapters $current
Write-Host 'PASS Inventory only. Domain behavior, entry integration and final cleanup NOT RUN.'
