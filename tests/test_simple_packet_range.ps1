#requires -Version 7.0
param([string]$SnapshotRoot = '', [switch]$ProjectionOnly)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'PacketDomainProjection.ps1')

# Shared by the five Stage 3 and two Stage 6 probes. Cut only unexercised
# labels: keep guards, grouped statements, fallthrough and real defaults.
function Select-B08Cases($Index, $Member, [int[]]$Codes, [int[]]$Owners, [string]$Fallback) {
    $switches = @($Member.Node.Body.Statements | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.SwitchStatementSyntax] })
    if ($switches.Count -ne 1) { throw "Expected one outer switch in $($Member.Id)" }
    $switch = $switches[0]
    $cases = @(Get-PacketOuterCases $Index $Member $switch.Expression.ToString())
    if (0 -in $cases.Opcode -or ($Owners -and (Compare-Object $Owners $cases.Opcode))) {
        throw "Unexpected ownership in $($Member.Id)"
    }
    $keep = @($cases | Where-Object Opcode -in $Codes)
    if ($keep.Count -ne $Codes.Count -or ($Codes -and (Compare-Object $Codes $keep.Opcode))) {
        throw "Missing or duplicate labels in $($Member.Id): $Codes"
    }
    $body = foreach ($section in $switch.Sections) {
        if ($section.Labels | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.DefaultSwitchLabelSyntax] }) {
            if ($Fallback) { "default: $Fallback" } else { $section.ToString() }
            continue
        }
        $labels = @($section.Labels | Where-Object { $_.Value.ToString() -cin $keep.Name })
        if ($labels.Count) {
            $labels | ForEach-Object ToString
            $section.Statements.ToString()
        }
    }
    # PacketCombat declines after its switch rather than in a default arm.
    if (!$body -and $switch.Expression.ToString() -ceq 'opcode') {
        return $Member.Node.ToString().Replace($switch.ToString(), '')
    }
    $Member.Node.ToString().Replace($switch.ToString(), "switch ($($switch.Expression)) { " + ($body -join [Environment]::NewLine) + ' }')
}

function Get-B08SimpleGroup($Index) {
    # This is the frozen 61-opcode cohort, not a new hand-maintained list.
    $old = Get-PacketLegacyCases $Index
    $rows = @($old.Shape.Values | Where-Object { $_.Member.Node.Identifier.ValueText -ceq 'TryValidateSimplePacketRange' } | Sort-Object Line)
    if ($rows.Count -ne 61 -or $old.Counts.SimplePacket -ne 61) { throw 'Expected 61 distinct simple cases, disjoint from Shape' }
    @{ Codes = $rows.Opcode; Method = $rows[0].Member.Node; Whole = $old.Members.Whole }
}

function Get-B08Core($Entries) {
    # After integration, follow the actual calls from both overloads, Range
    # and Shape. Do not invent a dispatcher or assume a new core method name.
    $members = @($Entries.Whole.Node.Parent.Members; $Entries.Slice.Node.Parent.Members)
    $queue = [Collections.Generic.Queue[object]]::new()
    $seen = @{}
    foreach ($key in 'Whole','Slice','Range','Shape') { $queue.Enqueue($Entries[$key].Node) }
    while ($queue.Count) {
        $node = $queue.Dequeue()
        $key = $node.Identifier.ValueText + $node.ParameterList.ToString()
        if ($seen[$key]) { continue }
        $seen[$key] = $true
        $node.ToString()
        foreach ($call in $node.Body.DescendantNodes()) {
            if ($call -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.InvocationExpressionSyntax] -or
                $call.Expression -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.IdentifierNameSyntax]) { continue }
            $name = $call.Expression.Identifier.ValueText
            if ($name -ceq 'CopyPacket') { continue }
            foreach ($m in $members) {
                if ($m.Identifier.ValueText -ceq $name -and $m.ParameterList.Parameters.Count -eq $call.ArgumentList.Arguments.Count) {
                    $queue.Enqueue($m)
                }
            }
        }
    }
}

function Assert-B08Calls([string]$Source, [string[]]$Expected) {
    if (!$Expected) { return }
    $root = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText("class Projection { $Source }").GetRoot()
    $calls = foreach ($node in $root.DescendantNodes()) {
        if ($node -is [Microsoft.CodeAnalysis.CSharp.Syntax.InvocationExpressionSyntax]) {
            ($node.Expression.DescendantTokens() | ForEach-Object ValueText) -join ''
        }
    }
    foreach ($name in $Expected) { if ($name -cnotin $calls) { throw "Projected code bypasses $name" } }
}

function Resolve-B08Source([string]$fileName) {
    $hits = @(Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot '../src') -Recurse -File -Force -Filter $fileName)
    if ($hits.Count -ne 1) { throw "Expected one $fileName under src, found $($hits.Count)" }
    $hits[0].FullName
}

function New-B08Projection {
    param([int[]]$Codes, [string[]]$Predicates, [switch]$Simple, [switch]$ModTest, $Index = (New-PacketDomainIndex))
    $entries = Get-PacketEntryMembers $Index
    foreach ($method in $entries.Whole.Node,$entries.Slice.Node) {
        if ($method.Modifiers.ToString() -cne 'private static' -or $method.ReturnType.ToString() -cne 'bool') {
            throw 'Expected private static bool IsCompletePacket overloads'
        }
    }
    $legacy = @($entries.Whole.Node.Body.Statements | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.SwitchStatementSyntax] })
    $map = @(Get-PacketDomainMap)
    $shapeCodes = @($map | Where-Object { !$_.Special -and $_.Opcode -in $Codes } | ForEach-Object Opcode)
    # Pruning can leave unused header locals or a switch with just its default.
    '#pragma warning disable 0162, 0219'
    if ($legacy) {
        $whole = Select-B08Cases $Index $entries.Whole $Codes
        $fallback = 'return false;'
        if ($Simple) {
            $live = Get-B08SimpleGroup $Index
            if (Compare-Object $Codes $live.Codes) { throw 'Legacy shape coverage changed' }
            $live.Method.Parent.Members | ForEach-Object ToString
            $fallback = "return $($live.Method.Identifier.ValueText)(data, offset, length, opcode, out valid);"
            $shapeCodes = @()
        }
        $shape = Select-B08Cases $Index $entries.Shape $shapeCodes -Fallback $fallback
        Assert-B08Calls $whole $Predicates
        Assert-B08Calls $shape $Predicates
        $whole
        $entries.Slice.Node.ToString()
        $entries.Range.Node.ToString()
        $shape
    } else {
        $core = (Get-B08Core $entries) -join [Environment]::NewLine
        Assert-B08Calls $core @($map.TypeName | Sort-Object -Unique | ForEach-Object { $_.Split('+')[-1] + '.TryValidate' })
        $core
    }
    $input = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText(
        [IO.File]::ReadAllText((Resolve-B08Source 'EtgMultiplayerPacketInput.cs'))).GetRoot()
    $input.Members.Members.Members | ForEach-Object ToString
    if (!$Simple) {
        [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText(
            [IO.File]::ReadAllText((Resolve-B08Source 'EtgMultiplayerPacketSlice.cs'))).GetRoot().Members.Members | ForEach-Object ToString
    }
    $calls = foreach ($domain in ($map | Group-Object Domain)) {
        $validator = Get-PacketDomainValidator $Index $domain.Name
        $class = $validator.Node.Parent.Identifier.ValueText
        $selected = @($domain.Group.Opcode | Where-Object { $_ -in $Codes })
        $code = Select-B08Cases $Index $validator $selected $domain.Group.Opcode
        foreach ($helper in $validator.Node.Parent.Members) {
            if ($helper.Identifier.ValueText -cne 'TryValidate' -and $code.Contains($helper.Identifier.ValueText + '(')) {
                $code += [Environment]::NewLine + $helper.ToString()
            }
        }
        [pscustomobject]@{ Code = "private static class $class { $code }"; Call = "$class.TryValidate(data, offset, length, opcode, entry, out valid)" }
    }
    $domains = $calls.Code -join [Environment]::NewLine
    Assert-B08Calls $domains $Predicates
    $domains
    '#pragma warning restore 0162, 0219'
    # Also exercise the real domain bodies before they become the live front end.
    "private static bool ProjectedDomains(byte[] data, int offset, int length, byte opcode, PacketEntry entry, out bool valid) {
        return $($calls.Call -join ' || ');
    }"
    if ($ModTest) {
        $entries.Slice.Node.Parent.Members | Where-Object { $_.Identifier.ValueText -cin 'CompletePacketScratch','CopyPacket' } | ForEach-Object ToString
        'private static bool IsCompleteWorldEnvelopeRange(byte[] d, int o, int n) { throw new InvalidOperationException("Unexpected world packet"); }'
    }
    if (!$Simple) {
@'
private static void CheckDomains(byte[] packet, byte[] carrier, int offset, bool expected, bool shape)
{
    // Like production callers, never pass an unchecked header to a domain.
    int n = packet.Length;
    if (n < 8 || BitConverter.ToUInt32(packet, 0) != Magic) return;
    byte op = packet[4];
    bool valid;
    if (!ProjectedDomains(packet, 0, n, op, PacketEntry.Whole, out valid) || valid != expected
        || !ProjectedDomains(carrier, offset, n, op, PacketEntry.Slice, out valid) || valid != expected
        || ProjectedDomains(carrier, offset, n, op, PacketEntry.Shape, out valid) != shape || valid != (shape && expected))
        throw new InvalidOperationException("Domain entry mismatch for " + op.ToString("X2") + " length=" + n);
}
'@
    }
}
if ($ProjectionOnly) { return }

function Select-Member($RootNode, [string]$Class, [string]$Name) {
    $matchesFound = @($RootNode.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and
        $_.Parent.Identifier.ValueText -ceq $Class -and $_.Identifier.ValueText -ceq $Name
    })
    if ($matchesFound.Count -ne 1) { throw "Expected one $Class.$Name (found $($matchesFound.Count))" }
    $matchesFound[0]
}

function Get-SimpleUnit($Index, [string]$code, [switch]$Historical) {
    # Compile each side with its own fields, wire code and helper methods.
    # Neither side imports a built assembly or a generated file.
    $wire = 'Protocol','ReliableStream','ProjectileWire','DeathStreamWire','EnemyHealthWire','ProjectileDescriptor','GunSoulResetWire','PacketSlice'
    $fieldSources = @('Mod','World','Floors','Combat','Vitals','Identity','Corpses','Currency','Pickups','PickupState','SellDelivery',
        'SellPresentation','ActiveEffects','Clover','Spice','Blanks','RocketSync','BossAssembly','Sharing','Lifecycle','Scoreboard',
        'PlayerMeshes','Environment','MineCart','Magnificence','Weapons')
    $roots = @{}
    $names = $wire + $fieldSources + @('CompanionAdmission','CoinNamespace')
    foreach ($tree in $Index.Compilation.SyntaxTrees) {
        if ($tree.FilePath -cmatch 'EtgMultiplayer(\w+)\.cs$' -and $Matches[1] -cin $names) {
            $roots[$Matches[1]] = $tree.GetRoot()
        }
    }
    foreach ($name in $names) { if (!$roots[$name]) { throw "Missing fixture input: $name" } }
    $helpers = [ordered]@{CoinNamespace='IsCompleteCoinPacket'; Pickups='IsCompletePickupStatePacket'; SellDelivery='IsCompleteSellControlPacket';
        SellPresentation='IsCompleteSellPickupPacket'; Combat='IsFinite'}
    $helperCode = foreach ($name in $helpers.Keys) {
        if (!$Historical -and $name -ne 'Combat' -and !$code.Contains($helpers[$name] + '(')) { continue }
        (Select-Member $roots[$name] EtgMultiplayerPlugin $helpers[$name]).ToString()
    }
    $fields = [Collections.Generic.Dictionary[string,string]]::new([StringComparer]::Ordinal)
    foreach ($name in $fieldSources) {
        $nodes = $roots[$name].DescendantNodes() | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and $_.Parent.Identifier.ValueText -ceq 'EtgMultiplayerPlugin' -and
            $_.Modifiers.ToString() -match '\bconst\b' -and $_.Declaration.Type.ToString() -in @('byte','int','uint','ushort')
        }
        foreach ($node in $nodes) {
            foreach ($variable in $node.Declaration.Variables) {
                $fields.Add($variable.Identifier.ValueText, "private const $($node.Declaration.Type) $variable;")
            }
        }
    }
    $seen = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
    function Referenced-Constants([string]$Code) {
        foreach ($match in [regex]::Matches($Code, '(?<![\w.])[A-Za-z_][A-Za-z0-9_]*')) {
            if ($fields.ContainsKey($match.Value) -and $seen.Add($match.Value)) {
                $declaration = $fields[$match.Value]
                $declaration
                Referenced-Constants $declaration
            }
        }
    }

    $constants = Referenced-Constants (($code, ($helperCode -join [Environment]::NewLine)) -join [Environment]::NewLine)
    $admission = $roots.CompanionAdmission
    $removal = (Select-Member $admission CompanionAdmission IsRemovalPacket).ToString()
    $flags = $admission.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and $_.Parent.Identifier.ValueText -ceq 'CompanionAdmission' -and
        @($_.Declaration.Variables | Where-Object { $_.Identifier.ValueText -in @('DeathFlagsSilentRetire','DeathFlagsDisplacerImage') }).Count
    } | ForEach-Object { $_.ToString() }
    foreach ($name in $wire) { "namespace B08 { $($roots[$name].ToString()) }" }
    'namespace B08.EtgMultiplayer { using System; using System.Collections.Generic; internal static class CompanionAdmission {'
    $flags
    $removal
    '} public partial class EtgMultiplayerPlugin {'
    $constants
    $helperCode
    $code
    '} }'
}

$index = New-PacketDomainIndex
if ($SnapshotRoot) {
    $source = Join-Path (Resolve-Path -LiteralPath $SnapshotRoot).Path 'src'
    $baseline = New-TestInputIndex -SourceDirectory $source
} else {
    $source = '68f9f7f9'
    $baseline = New-PacketDomainIndex -Baseline $source
}
$group = Get-B08SimpleGroup $baseline
$legacy = Select-B08Cases $baseline $group.Whole $group.Codes
$legacy += ' public static bool Legacy(byte[] packet) { return IsCompletePacket(packet); }'
$oracle = Get-SimpleUnit $baseline $legacy -Historical
$fixture = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText(
    [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'SimplePacketRangeTests.cs'))).GetRoot()
$candidate = @(
    New-B08Projection -Index $index -Codes $group.Codes -Simple
    "private static readonly byte[] Covered = { $($group.Codes -join ', ') };"
    'private static bool Legacy(byte[] packet) { return Historical.B08.EtgMultiplayer.EtgMultiplayerPlugin.Legacy(packet); }'
    'private static bool IsCompleteWorldEnvelopeRange(byte[] d, int o, int n) { throw new InvalidOperationException("Unexpected envelope"); }'
    'private static class CompletePacketScratch { public static byte[] Copy(byte[] d, int o, int n) { throw new InvalidOperationException("Scratch touched"); } }'
    'private static byte[] CopyPacket(byte[] d, int o, int n) { throw new InvalidOperationException("CopyPacket touched"); }'
    $fixture.Members.Members.Members | ForEach-Object ToString
) -join [Environment]::NewLine
$units = @('namespace Historical {'; $oracle; '}'; Get-SimpleUnit $index $candidate) -join [Environment]::NewLine
Add-Type -TypeDefinition $units -CompilerOptions '/langversion:5','/optimize+'
[B08.EtgMultiplayer.EtgMultiplayerPlugin]::RunSimplePacketRangeTests()
Write-Output "Legacy source: $source; projection: in-memory"
