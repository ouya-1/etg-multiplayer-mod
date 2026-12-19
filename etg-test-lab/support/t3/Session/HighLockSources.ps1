#requires -Version 7.0
# Shared input selectors for the session, loot and world fixtures. Only the caller's
# source tree participates; a historical git key is never an input to this index.
param([string]$T3SourceRoot)
. (Join-Path $PSScriptRoot '../../../../tools/test_input_index.ps1')
$t3Extractor = Join-Path $PSScriptRoot '../../../../tools/extract_product_members.ps1'
$t3Leaves = [Collections.Generic.Dictionary[string,string]]::new([StringComparer]::OrdinalIgnoreCase)
foreach ($file in Get-EtgmSourceFile $T3SourceRoot) { $t3Leaves.Add($file.Name, $file.FullName) }
function Source-File([string]$Name) {
    if (!$t3Leaves.ContainsKey($Name)) { throw "Missing source: $Name" }
    (Get-TestInputPlainItem $t3Leaves[$Name]).FullName
}
function Get-T3Path([string]$Unit) {
    if ($Unit -eq 'PoseBufferSlot') { return Source-File 'PoseBufferSlot.cs' }
    Source-File "EtgMultiplayer$Unit.cs"
}

$t3Options = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion(
    [Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
$t3Trees = @{}
function Source([string]$Unit) {
    if ($Unit -in 'ActiveEffects','Environment','Goop') {
        return & $t3Extractor -Source $T3SourceRoot -Domain $Unit
    }
    [IO.File]::ReadAllText((Get-T3Path $Unit))
}

# An empty owner selects namespace-level declarations. Mod has more than one
# plugin partial in the same file, so resolve across their direct members.
function Get-T3Owner([string]$Unit, [string]$Owner) {
    if (!$t3Trees.ContainsKey($Unit)) {
        $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText((Source $Unit), $t3Options)
        foreach ($d in $tree.GetDiagnostics()) { if ($d.Severity -eq 'Error') { throw "$Unit $d" } }
        $t3Trees[$Unit] = $tree.GetRoot()
    }
    $spaces = $t3Trees[$Unit].Members
    if (!$Owner) { return $spaces }
    foreach ($space in $spaces) {
        if (!$space.PSObject.Properties['Members']) { continue }
        foreach ($type in $space.Members) {
            if ($type.PSObject.Properties['Identifier'] -and $type.Identifier.ValueText -ceq $Owner) { $type }
        }
    }
}

# These shared manifests predate the service extraction, and ask explicitly for
# the old plugin slots. Search only the exact relocated declarations/bridges in
# the supplied source tree; an old plus a new match remains ambiguous.
function Get-T3MigrationRoute([string]$Unit, [string]$Name, [string]$Owner) {
    if ($Owner -cne 'EtgMultiplayerPlugin') { return }
    if (($Unit -ceq 'ClientRecoveryGateCore' -and $Name -ceq 'ClientRecoveryGateCore') -or
        ($Unit -ceq 'ClientRecoveryProgressCore' -and $Name -ceq 'ClientRecoveryProgressCore') -or
        ($Unit -ceq 'WireSessionAdmissionIdentityCore' -and $Name -ceq 'WireSessionAdmissionIdentityCore') -or
        ($Unit -ceq 'CoopRecoveryInteractionCore' -and $Name -ceq 'CoopRecoveryInteractionCore') -or
        ($Unit -ceq 'IdentityAnnouncements' -and $Name -ceq 'IdentityAnnouncementCursor')) {
        return @{ Unit=$Unit; Owner=''; MemberKind='Class' }
    }
    if ($Unit -ceq 'IdentityAnnouncements' -and $Name -ceq 'IdentityAnnouncementSequenceCore') {
        return @{ Unit=$Unit; Owner='IdentityAnnouncementAdmission'; MemberKind='Class' }
    }
    if ($Unit -ceq 'MidRunJoin' -and $Name -ceq 'midRunJoinWarpIntent') {
        return @{ Unit=$Unit; Owner='MidRunJoinFlow' }
    }
    $bridge = if ($Unit -ceq 'ClientRecoveryGateCore' -and
                  $Name -cin 'clientRecoveryGate','clientRecoveryRequired','pendingClientJournal','clientRecoveryHandshake') {
        'RecoveryCompletion'
    } elseif ($Unit -ceq 'ClientRecoveryProgressCore' -and
              $Name -cin 'clientRecoveryProgress','clientRecoveryApplied','clientRecoveryCompletedEpoch') {
        'RecoveryState'
    } elseif ($Unit -ceq 'Identity' -and
              $Name -cin 'IdentityWireBits','MsgHello','HelloRequesterBoundBlankAck','ReadParticipantId',
                      'AcceptWireSession','BindPeerOrigin','BuildSlotAssignment','ReleasePeerOrigin','HandleParticipantHello',
                      'ParticipantForSlot','RecoveryIdentityMatches','wireAdmission','wireSessionId') {
        'SessionAuthorityAccess'
    } elseif ($Unit -ceq 'IdentityAnnouncements' -and
              $Name -cin 'IdentityAnnouncementSize','identityAnnouncements','retiredIdentityBindings',
                      'identityAnnouncementWire','identityAnnouncementSequenceCore','identityRosterCore',
                      'ResetIdentityAnnouncements','EnsureIdentityAnnouncementNamespace','IsCompleteIdentityPacket',
                      'RemoteIdentityAdmitted','RetireRemoteIdentity') {
        'SessionAuthorityAccess'
    } elseif ($Unit -ceq 'LobbyRemoval' -and $Name -ceq 'admissionAttemptId') {
        'FoyerBossRush'
    } elseif ($Unit -ceq 'CoopRecoveryInteractionCore' -and $Name -ceq 'coopRecoveryInteraction') {
        'RecoveryCompletion'
    } elseif ($Unit -ceq 'TeamEntry' -and $Name -ceq 'clientTeamEntryGranted') {
        'CultistSelection'
    } elseif ($Unit -ceq 'GunSoulWorldRecovery' -and $Name -cin 'GunSoulOnlineWorldReceiptCore','gunSoulOnlineReceipt') {
        'GunSoulWorld'
    } elseif ($Unit -ceq 'MidRunJoin' -and $Name -ceq 'midRunCatchUpState') {
        'GhostEquipment'
    } elseif ($Unit -ceq 'CurrencyBaseline' -and $Name -ceq 'OnIncomeRecoveryCancelled') {
        'ShopStealable'
    } elseif ($Unit -ceq 'HostCheckpointState' -and $Name -cin 'ReadRecoveryStatsRecord','WriteRecoveryStatsRecord') {
        'DifficultyScaling'
    }
    if ($bridge) {
        if ($Unit -ceq 'Identity' -and $Name -ceq 'BuildSlotAssignment') {
            return @{ Unit=$bridge; Owner=$Owner; MemberKind='Method'; Arity=1 }
        }
        return @{ Unit=$bridge; Owner=$Owner }
    }
}

# Opt-in routes consider only direct, nongeneric EtgMultiplayer classes, even
# for the legacy side. The unlisted and explicitly owner-qualified lookup stays unchanged.
function Get-T3MigrationOwners([string]$Unit, [string]$Owner) {
    foreach ($node in (Get-T3Owner $Unit $Owner)) {
        $space = $node
        if ($Owner) {
            if ($node -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -or
                $null -ne $node.TypeParameterList) { continue }
            $space = $node.Parent
        }
        if ($space -is [Microsoft.CodeAnalysis.CSharp.Syntax.NamespaceDeclarationSyntax] -and
            $space.Parent -is [Microsoft.CodeAnalysis.CSharp.Syntax.CompilationUnitSyntax] -and
            $space.Name.ToString() -ceq 'EtgMultiplayer') { $node }
    }
}

function Get-T3SelectorOwners([string]$Unit, [string]$Owner, $Route) {
    if (!$Route) { Get-T3Owner $Unit $Owner; return }
    Get-T3MigrationOwners $Unit $Owner
    if ($Route.Unit -ceq $Unit -and $Route.Owner -ceq $Owner) { return }
    if ($Route.Unit -ceq $Unit -or $t3Leaves.ContainsKey("EtgMultiplayer$($Route.Unit).cs")) {
        Get-T3MigrationOwners $Route.Unit $Route.Owner
    }
}

# Select complete syntax nodes, including attributes and grouped fields. An
# optional /arity distinguishes overloads (e.g. SubmitActiveProfile/7).
function ConvertTo-T3Selector([string]$Id) {
    $parts = [regex]::Match($Id, '\A(?<name>[\p{L}\p{Nl}_][\p{L}\p{Nl}\p{Nd}\p{Pc}\p{Mn}\p{Mc}_]*)(?:/(?<arity>[0-9]+))?\z')
    $arity = 0
    if (!$parts.Success -or ($parts.Groups['arity'].Success -and
        ![int]::TryParse($parts.Groups['arity'].Value, [Globalization.NumberStyles]::None,
                         [Globalization.CultureInfo]::InvariantCulture, [ref]$arity))) {
        throw "Invalid member selector '$Id': expected name or name/arity (nonnegative Int32)"
    }
    [pscustomobject]@{ Id=$Id; Name=$parts.Groups['name'].Value; HasArity=$parts.Groups['arity'].Success; Arity=$arity }
}
function Select-T3Node($Owners, $Selector, [string]$Selection, [string]$MemberKind) {
    $name = $Selector.Name
    $nodes = @(foreach ($type in $Owners) {
        foreach ($member in $type.Members) {
            $named = $member.PSObject.Properties['Identifier'] -and $member.Identifier.ValueText -ceq $name
            $grouped = $member -is [Microsoft.CodeAnalysis.CSharp.Syntax.BaseFieldDeclarationSyntax] -and
                @($member.Declaration.Variables | ForEach-Object { $_.Identifier.ValueText }) -ccontains $name
            if (!$named -and !$grouped) { continue }
            if ($MemberKind -ceq 'Class' -and
                ($member -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -or
                 $null -ne $member.TypeParameterList)) { continue }
            if ($MemberKind -ceq 'Method' -and
                ($member -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -or
                 $null -ne $member.TypeParameterList)) { continue }
            if (!$Selector.HasArity -or ($member.PSObject.Properties['ParameterList'] -and
                $null -ne $member.ParameterList -and $member.ParameterList.Parameters.Count -eq $Selector.Arity)) { $member }
        }
    })
    if ($nodes.Count -ne 1) {
        $label = if ($Selection) { "$Selection/$($Selector.Id)" } else { $Selector.Id }
        throw "Missing or ambiguous $label (matches=$($nodes.Count))"
    }
    $nodes[0]
}
function Get-T3Node($Owners, [string]$Id, [string]$Selection) {
    Select-T3Node $Owners (ConvertTo-T3Selector $Id) $Selection
}
function Get-T3Member([string]$Unit, [string]$Id, [string]$Owner='EtgMultiplayerPlugin') {
    $selector = ConvertTo-T3Selector $Id
    $route = Get-T3MigrationRoute $Unit $selector.Name $Owner
    if ($route -and $route.ContainsKey('Arity')) {
        if (!$selector.HasArity) {
            $selector.HasArity = $true
            $selector.Arity = $route.Arity
        } elseif ($selector.Arity -ne $route.Arity) {
            # Other explicit overloads stay in the original unit.
            $route.Unit = $Unit
        }
    }
    $memberKind = if ($route -and $route.ContainsKey('MemberKind')) { $route.MemberKind }
    Select-T3Node (Get-T3SelectorOwners $Unit $Owner $route) $selector "$Unit/$Owner" $memberKind
}
function Get-T3Members([string]$Unit, [string]$Ids, [string]$Owner='EtgMultiplayerPlugin') {
    $members = foreach ($id in $Ids.Trim() -split '\s+') { (Get-T3Member $Unit $id $Owner).ToString() }
    ($members -join [Environment]::NewLine) + [Environment]::NewLine
}
# The few intentional partial-method projections use a named method and unique
# statement nodes, never comments, indentation or the next closing brace.
function Get-T3Statement($Method, [string]$Anchor) {
    if ($Anchor.StartsWith('if:')) {
        $condition = [Microsoft.CodeAnalysis.CSharp.SyntaxFactory]::ParseExpression($Anchor.Remove(0,3))
        $nodes = @($Method.Body.DescendantNodes() | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and
                [Microsoft.CodeAnalysis.CSharp.SyntaxFactory]::AreEquivalent($_.Condition,$condition)
        })
    } elseif ($Anchor.StartsWith('var:')) {
        $id = $Anchor.Remove(0,4)
        $nodes = @($Method.Body.DescendantNodes() | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.LocalDeclarationStatementSyntax] -and
                $_.Declaration.Variables.Identifier.ValueText -ccontains $id
        })
    } else {
        $statement = [Microsoft.CodeAnalysis.CSharp.SyntaxFactory]::ParseStatement($Anchor)
        $nodes = @($Method.Body.DescendantNodes() | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.StatementSyntax] -and
                [Microsoft.CodeAnalysis.CSharp.SyntaxFactory]::AreEquivalent($_,$statement)
        })
    }
    if ($nodes.Count -ne 1) { throw "Missing or ambiguous $($Method.Identifier.ValueText): $Anchor" }
    $nodes[0]
}
function Get-T3Span($First, $Last, [switch]$BeforeLast) {
    $end = if ($BeforeLast) { $Last.Span.Start } else { $Last.Span.End }
    $span = [Microsoft.CodeAnalysis.Text.TextSpan]::FromBounds($First.Span.Start, $end)
    $First.GetLocation().SourceTree.GetText([Threading.CancellationToken]::None).ToString($span)
}
function Get-T3Statements($Method, [string]$From, [string]$Through) {
    $first = Get-T3Statement $Method $From
    if (!$Through) { return $first.ToString() }
    $last = Get-T3Statement $Method $Through
    if ($first.Parent -ne $last.Parent) { throw "Unrelated statements: $From / $Through" }
    Get-T3Span $first $last
}
