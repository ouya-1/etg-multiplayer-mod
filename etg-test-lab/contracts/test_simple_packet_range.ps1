#requires -Version 7.0
param([string]$SnapshotRoot = '', [switch]$ProjectionOnly)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'PacketDomainProjection.ps1')

# Shared by the five Stage 3 and two Stage 6 probes. Cut only unexercised
# labels: keep guards, grouped statements, fallthrough and real defaults.
function Select-B08Cases($Index, $Member, [int[]]$Codes, [switch]$AllowSubset, [string]$Fallback) {
    $switches = @($Member.Node.Body.Statements | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.SwitchStatementSyntax] })
    # Non-switch domains keep every actual decision. Never inject expected ownership.
    if ($switches.Count -ne 1) { return $Member.Node.ToString() }
    $switch = $switches[0]
    $cases = @(Get-PacketOuterCases $Index $Member $switch.Expression.ToString())
    if (0 -in $cases.Opcode -or @($cases | Group-Object Opcode | Where-Object Count -GT 1).Count) {
        throw "Unexpected ownership in $($Member.Id)"
    }
    $keep = @($cases | Where-Object Opcode -in $Codes)
    if (!$AllowSubset -and ($keep.Count -ne $Codes.Count -or ($Codes -and (Compare-Object $Codes $keep.Opcode)))) {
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
    # The pinned historical oracle supplies the cohort; current method size is not an invariant.
    $old = Get-PacketLegacyCases $Index
    $rows = @($old.Shape.Values | Where-Object { $_.Member.Node.Identifier.ValueText -ceq 'TryValidateSimplePacketRange' } | Sort-Object Line)
    if (!$rows.Count) { throw 'No historical simple packet cases to compare' }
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
    $hits = @(Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot '../../src') -Recurse -File -Force -Filter $fileName)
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
        $code = Select-B08Cases $Index $validator $Codes -AllowSubset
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


# Project current namespace owners separately from the frozen oracle. Keep the
# original entry wrappers, lexical aliases, domain defaults and selected branch
# bodies; only erase out-of-cohort opcode branches and isolate Unity-free inputs.
function New-B08CurrentUnit($Index, [int[]]$Codes, [string]$Fixture, [string[]]$StagePredicates) {
    $plugin = 'EtgMultiplayer.EtgMultiplayerPlugin'
    $portTypes = @{B01='SessionPacketAccess';B02='PlayerPacketAccess';B03='CombatPacketAccess';B05='WorldPacketAccess'}
    $hostMembers = [Collections.Generic.List[string]]::new()
    $scopes = [Collections.Generic.List[string]]::new()
    function Get-B08Nodes($Owner, [string[]]$Names) {
        foreach ($name in $Names) {
            $hit = @($Owner.Node.Members | Where-Object {
                $_.Identifier.ValueText -ceq $name -or $name -cin $_.Declaration.Variables.Identifier.ValueText
            })
            if ($hit.Count -ne 1) { throw "Expected one $($Owner.Id).$name, found $($hit.Count)" }
            $hit[0].ToString()
        }
    }
    function New-B08Type($Owner, [string[]]$Names) {
        $node = $Owner.Node
        $prefix = $Owner.Source.Substring(0, $node.OpenBraceToken.Span.End - $Owner.Start)
        $prefix
        Get-B08Nodes $Owner $Names
        '}'
    }
    function Join-B08Scope([string]$Aliases, [string[]]$Body) {
        "namespace EtgMultiplayer { using System; using System.Collections.Generic; using System.Text; $Aliases $($Body -join [Environment]::NewLine) }"
    }

    $entries = Get-PacketEntryMembers $Index
    $entryCode = @($entries.Whole.Source,$entries.Slice.Source,$entries.Shape.Source)
    $entryCode += (Get-TestMember -Index $Index -TypeName $plugin -Kind Method -Name IsCompletePacketCore).Source
    $entryCode += 'private static class CompletePacketScratch { public static byte[] Copy(byte[] d, int o, int n) { throw new InvalidOperationException("Scratch touched"); } }'
    $hostMembers.AddRange([string[]]$entryCode)
    $scopes.Add((Join-B08Scope '' @((Get-TestMember -Index $Index -Id 'T:EtgMultiplayer.PacketEntry').Source)))
    # Project the actual current C5 shape once; the frozen oracle has its own reader.
    $scopes.Add((Join-B08Scope '' @((Get-TestMember -Index $Index -Id 'T:EtgMultiplayer.FoyerShortcutShapeWire').Source)))
    $hostMembers.Add((Get-TestMember -Index $Index -TypeName $plugin -Kind Method -Name IsFinite).Source)
    if ($StagePredicates) { $hostMembers.Add((Get-TestMember -Index $Index -Id "T:$plugin.PacketValidationValues").Source) }

    $dispatcher = Get-TestMember -Index $Index -Id 'T:EtgMultiplayer.PacketValidationDispatcher'
    $dispatchMethods = @('IsCompletePacket','IsCompletePacketCore','TryReadPacketOpcode','TryValidatePacketRange','TryValidatePacketShape','TryValidatePacketCore')
    $playerRules = Get-TestMember -Index $Index -Id 'T:EtgMultiplayer.PlayerPacketRules'
    $playerPredicates = @($StagePredicates | Where-Object { $_ -and $_ -cin $playerRules.Node.Members.Identifier.ValueText })
    if ($playerPredicates) { $scopes.Add((Join-B08Scope '' @(New-B08Type $playerRules $playerPredicates))) }
    $dispatcherBody = @(New-B08Type $dispatcher $dispatchMethods)
    $map = @(Get-PacketDomainMap)
    $expected = @($map.TypeName | Sort-Object -Unique | ForEach-Object { ($_.Split('+')[-1] -replace '^PacketCombat$','CombatPacketRules' -replace '^PacketWorld$','WorldPacketShapePolicy') + '.TryValidate' })
    Assert-B08Calls ($dispatcherBody -join [Environment]::NewLine) $expected
    $scopes.Add((Join-B08Scope $dispatcher.Node.Parent.Usings.ToString() $dispatcherBody))
    if (0x0F -in $Codes) {
        $envelopeTypes = 'WorldEnvelopeStatus','WorldEnvelopeReceiver','EnemyHitBatchAckWire','StateFrameCoalesceWire',
            'ChannelId','DeliveryKind','TransportLane','TransportPolicySource','TransportOpcodePolicy','EtgMultiplayerTransportPolicy'
        $scopes.Add((Join-B08Scope '' @($envelopeTypes | ForEach-Object { (Get-TestMember -Index $Index -Id "T:EtgMultiplayer.$_").Source })))
    } elseif (0x21 -in $Codes) {
        $scopes.Add((Join-B08Scope '' @((Get-TestMember -Index $Index -Id 'T:EtgMultiplayer.EnemyHitBatchAckWire').Source)))
    }

    $stageSeen = @{}
    $calls = foreach ($domain in ($map | Group-Object Domain)) {
        $short = $domain.Name
        $validator = switch ($short) {
            B03 { Get-TestMember -Index $Index -TypeName EtgMultiplayer.CombatPacketRules -Kind Method -Name TryValidate }
            default { Get-PacketDomainValidator $Index $short }
        }
        $code = Select-B08Cases $Index $validator $Codes -AllowSubset
        $owner = $validator.Node.Parent
        $class = $owner.Identifier.ValueText
        # Include only member helpers called by retained branches (and their own local dependencies).
        $added = @{TryValidate=$true}
        do {
            $next = @($owner.Members | Where-Object {
                $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and
                !$added.ContainsKey($_.Identifier.ValueText) -and
                $code -match ('(?<![\w.])' + [regex]::Escape($_.Identifier.ValueText) + '\s*\(')
            })
            foreach ($helper in $next) {
                $added[$helper.Identifier.ValueText] = $true
                $code += [Environment]::NewLine + $helper.ToString()
            }
        } while ($next.Count)
        if ($short -eq 'B01') {
            $const = @($owner.Members | Where-Object { 'ProtocolRevision' -cin $_.Declaration.Variables.Identifier.ValueText })
            if ($const.Count -ne 1) { throw 'Missing PacketSession revision source' }
            $code += [Environment]::NewLine + $const[0].ToString()
        }
        foreach ($predicate in $StagePredicates) { if ($code -match ('\b' + [regex]::Escape($predicate) + '\s*\(')) { $stageSeen[$predicate]=$true } }
        $portNames = @([regex]::Matches($code,'\bPort\.(\w+)') | ForEach-Object { $_.Groups[1].Value } | Sort-Object -Unique)
        if ($portTypes.ContainsKey($short)) {
            $port = Get-TestMember -Index $Index -Id ("T:$plugin." + $portTypes[$short])
            $hostMembers.AddRange([string[]]@(New-B08Type $port $portNames))
        }
        $scopes.Add((Join-B08Scope $owner.Parent.Usings.ToString() @("internal static class $class { $code }")))
        switch ($short) {
            B03 { 'CombatPacketRules.TryValidate(data, offset, length, opcode, entry == PacketEntry.Whole, entry == PacketEntry.Shape, out valid)' }
            default { "$class.TryValidate(data, offset, length, opcode, entry, out valid)" }
        }
    }
    foreach ($predicate in $StagePredicates) { if (!$stageSeen[$predicate]) { throw "Projected domain bypasses $predicate" } }
    $port = Get-TestMember -Index $Index -Id 'T:EtgMultiplayer.PacketInput'
    $packetInput = @('internal static class PacketInput {'
        Get-B08Nodes $port @('Slice')
        'internal static byte[] CopyOwned(byte[] data, int offset, int length) { throw new InvalidOperationException("Owned copy touched"); }'
        '}')
    $scopes.Add((Join-B08Scope '' $packetInput))
    $confined = [ordered]@{
        ProjectileDescriptorCatalog=@('MsgTemplateCatalogRequest','RequestSize')
        GunSoulResetWire=@('AckMessage','BonfireMessage')
        ParticipantIdentityFlow=@('ProtocolRevision')
        ProjectileWire=@('FloatBits','WriteUInt16','WriteUInt32','WriteSingle')
        DeathStreamWire=@('MsgEnemyDeath','DeathHeaderSize','DeathRecordSize','StreamSeqSize','MsgDeathAck','AckSize')
        EnemySnapWire=@('Message')
    }
    if (0x10 -in $Codes) {
        $confined.EnemySnapWire += 'IsCompleteRange','OptionalTailSize','HeaderSize','BaseRecordSize','OptDefinedMask',
            'OptShadowSprite','OptHeight','OptGunPose','OptBeamHold','OptClipFps','OptTimeScale'
    }
    foreach ($key in $confined.Keys) {
        $owner = Get-TestMember -Index $Index -Id "T:EtgMultiplayer.$key"
        $scopes.Add((Join-B08Scope 'using System.Runtime.InteropServices;' @(New-B08Type $owner $confined[$key])))
    }
    foreach ($name in 'WireProtocol','CoinWire','PickupWire','ActiveItemWire','CloverWire','SellWire','EnvironmentWire','MagnificenceWire','SpiceWire','ActorPacketWire','EnemyHealthWire','PacketSlice','ReliableTransactionReceiver','RocketPacketWire') {
        $owner = Get-TestMember -Index $Index -Id "T:EtgMultiplayer.$name"
        $scopes.Add((Join-B08Scope '' @($owner.Node.Parent.Members | ForEach-Object ToString)))
    }
    $hostMembers.Add((New-B08ProjectedDomains $calls))
    $hostMembers.Add("private static readonly byte[] Covered = { $($Codes -join ', ') };")
    if (!$StagePredicates) { $hostMembers.Add('private static bool Legacy(byte[] packet) { return Historical.B08.EtgMultiplayer.EtgMultiplayerPlugin.Legacy(packet); }') }
    $hostMembers.Add($Fixture)

    # Follow only referenced host constants. Preserve original declarations and
    # visibility, including cross-partial and qualified bridge references.
    $consts = [Collections.Generic.Dictionary[string,object]]::new([StringComparer]::Ordinal)
    foreach ($reference in $Index.Compilation.GetTypeByMetadataName($plugin).DeclaringSyntaxReferences) {
        $declaration = $reference.GetSyntax([Threading.CancellationToken]::None)
        foreach ($field in $declaration.Members) {
            if ($field -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and
                'const' -cin @($field.Modifiers | ForEach-Object ValueText)) {
                foreach ($variable in $field.Declaration.Variables) { $consts.Add($variable.Identifier.ValueText,$field) }
            }
        }
    }
    $seen = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
    function Get-B08Constants([string]$Source) {
        foreach ($m in [regex]::Matches($Source,'(?<![\w.])(?:EtgMultiplayerPlugin\.)?([A-Za-z_]\w*)')) {
            $name = $m.Groups[1].Value
            if ($consts.ContainsKey($name) -and $seen.Add($name)) {
                $field = $consts[$name]
                $same = @($field.Declaration.Variables | ForEach-Object { $_.Identifier.ValueText } | Where-Object { $_ -cne $name })
                foreach ($other in $same) { [void]$seen.Add($other) }
                $field.ToString()
                Get-B08Constants $field.ToString()
            }
        }
    }
    $fields = @(Get-B08Constants ((@($hostMembers) + @([regex]::Matches(($scopes -join [Environment]::NewLine), '\bEtgMultiplayerPlugin\.\w+') | ForEach-Object Value)) -join [Environment]::NewLine))
    '#pragma warning disable 0162, 0219'
    $scopes
    Join-B08Scope '' (@('public partial class EtgMultiplayerPlugin {') + $fields + $hostMembers + @('}'))
    '#pragma warning restore 0162, 0219'
}

# Compile stage-specific fixtures against the same executable dispatcher as Core.
function Complete-B08StageUnit([string]$Source,[string]$HostType,[int[]]$Codes,[string[]]$Predicates) {
    $index = New-PacketDomainIndex
    $ns = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($Source).GetRoot().Members[0]
    $driver = @($ns.Members | Where-Object { $_.Identifier.ValueText -ceq $HostType })
    if ($driver.Count -ne 1) { throw "Cannot isolate fixture type $HostType" }
    $fixture = @($driver[0].Members | Where-Object {
        $_.Identifier.ValueText -cnotin @('IsFinite','PlayerPacketAccess','CompletePacketScratch','CopyPacket') -and
        !($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and $_.Modifiers.ToString() -match '\bconst\b')
    } | ForEach-Object { $_.ToString() -creplace ('\b'+$HostType+'\b'),'EtgMultiplayerPlugin' })
    $fixture += @'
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
    $other = @($ns.Members | Where-Object { $_.Identifier.ValueText -cnotin @($HostType,'WireProtocol','WireEnvelope','ShotRecordLayout','EnvelopeCodec') } | ForEach-Object ToString)
    $units = @(if ($other) { "namespace EtgMultiplayer { using System; using System.Text; $($other -join [Environment]::NewLine) }" }
        New-B08CurrentUnit $index $Codes ($fixture -join [Environment]::NewLine) $Predicates)
    $units -join [Environment]::NewLine
}
function New-B08ProjectedDomains([string[]]$Calls) {
    # Guard the selected cohort once, then let the real domains compete in order.
    "private static bool ProjectedDomains(byte[] data, int offset, int length, byte opcode, PacketEntry entry, out bool valid) {
        if (Array.IndexOf(Covered, opcode) < 0) { valid = false; return false; }
        return $($Calls -join ' || ');
    }"
}

function Test-B08DomainInterception {
    $fixture = @'
static class First {
    internal static int Seventeen, Eighteen = 0;
    internal static bool TryValidate(byte opcode, out bool valid) {
        if (opcode == 17) { Seventeen++; return valid = true; }
        /* OVERLAP */
        valid = false; return false;
    }
}
static class Second {
    internal static int Eighteen;
    internal static bool TryValidate(byte opcode, out bool valid) {
        if (opcode == 18) { Eighteen++; return valid = true; }
        valid = false; return false;
    }
}
'@
    $chain = New-B08ProjectedDomains @('First.TryValidate(opcode, out valid)','Second.TryValidate(opcode, out valid)')
    $parts = foreach ($mutant in $false,$true) {
        $name = if ($mutant) { 'Intercepted' } else { 'Original' }
        $text = $fixture
        if ($mutant) { $text = $text.Replace('/* OVERLAP */','if (opcode == 18) { Eighteen++; return valid = true; }') }
        $source = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($text).GetRoot()
        $types = foreach ($type in $source.Members) {
            $method = [pscustomobject]@{Id=$type.Identifier.ValueText; Node=@($type.Members)[-1]}
            "static class $($type.Identifier.ValueText) { " + $type.Members[0].ToString() +
            (Select-B08Cases $null $method @(17,18) -AllowSubset) + '}'
        }
        "namespace CoreBDomainProof.$name { using System; " + ($types -join ' ') + " enum PacketEntry { Whole }
        public static class Probe { static readonly byte[] Covered={17,18}; $chain" + @'
        public static void Run() {
            bool valid;
            if (!ProjectedDomains(null,0,0,17,PacketEntry.Whole,out valid) || !valid || First.Seventeen != 1)
                throw new Exception("domain 1 did not handle 17");
            if (!ProjectedDomains(null,0,0,18,PacketEntry.Whole,out valid) || !valid ||
                First.Eighteen != 0 || Second.Eighteen != 1)
                throw new Exception("domain 1 intercepted 18 before domain 2");
            if (ProjectedDomains(null,0,0,19,PacketEntry.Whole,out valid) || valid)
                throw new Exception("out-of-cohort input entered a domain");
        } } }
'@
    }
    Add-Type -TypeDefinition ($parts -join [Environment]::NewLine) -CompilerOptions '/langversion:5'
    [CoreBDomainProof.Original.Probe]::Run()
    try { [CoreBDomainProof.Intercepted.Probe]::Run(); throw 'B08 cross-domain control escaped' }
    catch {
        if ($_.Exception.GetBaseException().Message -cne 'domain 1 intercepted 18 before domain 2') { throw }
        'B08 domain control PASS cohort=17,18 rejected first-domain interception of 18'
    }
}
if ($ProjectionOnly) { return }
Test-B08DomainInterception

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
$fixtureBody = ($fixture.Members.Members.Members | ForEach-Object ToString) -join [Environment]::NewLine
$units = @('namespace Historical {'; $oracle; '}'; New-B08CurrentUnit $index $group.Codes $fixtureBody) -join [Environment]::NewLine
try { Add-Type -TypeDefinition $units -CompilerOptions '/langversion:5','/optimize+' -ErrorAction SilentlyContinue -ErrorVariable buildErrors }
catch {
    foreach ($e in $buildErrors) { Write-Host ($e.ToString()) }
    throw
}
[EtgMultiplayer.EtgMultiplayerPlugin]::RunSimplePacketRangeTests()
Write-Output "Legacy source: $source; projection: in-memory"
