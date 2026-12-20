#requires -Version 7.0
# Dot-source this file. New-PacketDomainIndex -Baseline 68f9f7f9 reads Git;
# omit -Baseline for the worktree. Never substitute one index for the other.
. (Join-Path $PSScriptRoot '../../tools/test_input_index.ps1')

function New-PacketDomainIndex {
    param([ValidatePattern('^[0-9a-f]{8,40}$')][string]$Baseline)
    $root = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
    if (!$Baseline) { return New-TestInputIndex -SourceDirectory (Join-Path $root 'src') }

    # git show <commit>:<path> ... concatenates raw blobs without separators.
    # Use Git's byte lengths, not line counts, to batch reads without a checkout.
    $git = (Get-Command git.exe -CommandType Application | Select-Object -First 1).Source
    $flags = '--no-pager','--no-optional-locks','--no-replace-objects','--no-lazy-fetch','-C',$root
    $entries = & $git @flags ls-tree -rl $Baseline -- src/
    if ($LASTEXITCODE) { throw "Cannot read src at $Baseline (git exit $LASTEXITCODE)" }
    $files = @(foreach ($item in $entries) {
        if ($item -cnotmatch '\.cs$') { continue }
        if ($item -cnotmatch '^100644 blob [a-f0-9]+ +(\d+)\t(src/[\w./-]+\.cs)$') { throw "Unexpected input: $item" }
        @{ Size = [int]$Matches[1]; Path = $Matches[2] }
    })
    $utf8 = [Text.UTF8Encoding]::new($false, $true)
    $sources = @(for ($i = 0; $i -lt $files.Count; $i += 64) {
        $batch = $files[$i..([Math]::Min($i + 64, $files.Count) - 1)]
        $start = [Diagnostics.ProcessStartInfo]::new($git)
        $start.UseShellExecute = $false
        $start.RedirectStandardOutput = $true
        foreach ($arg in $flags + @('show','--no-textconv','--no-ext-diff')) { $start.ArgumentList.Add($arg) }
        foreach ($file in $batch) { $start.ArgumentList.Add($Baseline + ':' + $file.Path) }
        $process = [Diagnostics.Process]::Start($start)
        try {
            $reader = [IO.BinaryReader]::new($process.StandardOutput.BaseStream)
            foreach ($file in $batch) {
                $bytes = $reader.ReadBytes($file.Size)
                if ($bytes.Length -ne $file.Size) { throw "Truncated Git blob: $($file.Path)" }
                @{ Path = $Baseline + ':' + $file.Path; Text = $utf8.GetString($bytes).TrimStart([char]0xFEFF) }
            }
            if ($reader.BaseStream.ReadByte() -ne -1) { throw 'Extra bytes from git show' }
            $process.WaitForExit()
            if ($process.ExitCode) { throw "git show exit $($process.ExitCode)" }
        } finally { $process.Dispose() }
    })
    New-TestInputIndex -VirtualSource $sources
}

function Expand-PacketOpcodes([string]$Ranges) {
    foreach ($block in $Ranges.Split(' ')) {
        $ends = $block.Split('-')
        [Convert]::ToInt32($ends[0],16)..[Convert]::ToInt32($ends[-1],16)
    }
}

# Track B, section 1.2. One row per byte, including the 23 non-Shape paths.
# E.g. @(Get-PacketDomainMap -Domain B05).Opcode. Keys are Int32, not tokens.
function Get-PacketDomainMap {
    param([ValidateSet('B01','B02','B03','B04','B05','B06')][string]$Domain)
    $groups = [ordered]@{
        B01 = @('PacketSession', '02-09 0D-0E 2C 37 54 62-63 7E 83 A5-AB C5')
        B02 = @('PacketPlayer', '01 0A 18-19 22 24-2B 2D 34-35 60-61 65-66 68-69 7B 81-82 94-95 9E-9F C8-C9 D7-D9 DB-DC E1 E5-EA F0-F2 FE')
        B03 = @('PacketCombat', '15-17 20-21 23 2E-33 36 39-3F 67 6E 71-73 77-7A 80 84 B0-B1 BA BF-C1 E2-E4 EF FF')
        B04 = @('PacketActors', '10-11 13-14 1A-1B 1D 1F 6F-70 75-76 8B 90-93 A4 AC-AD AF B2 B5-B7 B9 BB-BE C2-C4 C6-C7 CA-D6 DE E0 F3-F4 F6-F7 FC-FD')
        B05 = @('PacketWorld', '0B-0C 0F 12 48-49 4C-4F 6C 74 7C-7D 7F 85-8A 8C-8D A0-A3 AE B8 DA DD EC-EE F5 F8-FB')
        B06 = @('PacketEconomy', '1C 1E 38 40-47 4A-4B 50-53 55-5F 64 6A-6B 6D 8E-8F 96-9D B3-B4 DF EB')
    }
    $special = @{ 4='Reject'; 5='Reject'; 0x0F='Envelope'; 0x39='HitBatch'; 0x3A='HitBatchAck' }
    foreach ($op in Expand-PacketOpcodes '02-03 06-09 0B 0D-0E 7E 83 A5-AB') { $special[$op] = 'Control' }
    foreach ($id in $groups.Keys) {
        if ($Domain -and $Domain -ne $id) { continue }
        foreach ($op in Expand-PacketOpcodes ($groups[$id][1])) {
            [pscustomobject]@{
                Opcode = $op; Domain = $id; Special = $special[$op]
                TypeName = 'EtgMultiplayer.EtgMultiplayerPlugin+' + $groups[$id][0]
            }
        }
    }
}

# Exact metadata owner and documentation-ID parameter types distinguish overloads.
# Each result exposes .Source, .Node and .Id for New-TestProjection.
function Get-PacketDomainValidator($Index, [string]$Domain) {
    $type = @(Get-PacketDomainMap -Domain $Domain)[0].TypeName
    # The historical map is intentionally unchanged. Resolve a migrated domain at its actual owner.
    $standalone = @{ B01='EtgMultiplayer.PacketSession'; B02='EtgMultiplayer.PacketPlayer'; B04='EtgMultiplayer.PacketActors'; B05='EtgMultiplayer.WorldPacketShapePolicy'; B06='EtgMultiplayer.PacketEconomy' }[$Domain]
    if ($standalone -and $Index.Compilation.GetTypeByMetadataName($standalone)) {
        $type = $standalone
    }
    $entry = if ($Index.Compilation.GetTypeByMetadataName('EtgMultiplayer.PacketEntry')) { 'EtgMultiplayer.PacketEntry' } else { 'EtgMultiplayer.EtgMultiplayerPlugin.PacketEntry' }
    $argsForMethod = @{
        Index = $Index; TypeName = $type; Kind = 'Method'; Name = 'TryValidate'
        ParameterTypes = 'System.Byte[]','System.Int32','System.Int32','System.Byte',$entry,'System.Boolean'
        RefKinds = 'None','None','None','None','None','Out'
    }
    $member = Get-TestMember @argsForMethod
    $modifiers = @($member.Node.Modifiers | ForEach-Object ValueText)
    if ($member.Node.ReturnType.ToString() -cne 'bool' -or 'internal' -notin $modifiers -or 'static' -notin $modifiers) {
        throw "Expected internal static bool $type.TryValidate"
    }
    $member
}

# Keep the standalone owner and its lexical namespace imports together.
function Get-PacketInputProjection($Index) {
    $inputType = Get-TestMember -Index $Index -Id 'T:EtgMultiplayer.PacketInput'
    [pscustomobject]@{
        Usings = $inputType.Node.Parent.Usings.ToString()
        Source = $inputType.Source
    }
}

function Get-HitBatchProjection($Index) {
    $plugin = 'EtgMultiplayer.EtgMultiplayerPlugin'
    $rules = 'EtgMultiplayer.CombatPacketRules'
    $constants = 'MsgEnemyHit','MaxPeers','EnemyHitInstantSingle','EnemyHitBlackHoleNova','EnemyHitNativeBlueGuon',
        'EnemyHitWolf','EnemyHitNativePlayerExplosion','EnemyHitFreeze','EnemyHitDevolver','EnemyHitNativePlayerSword'
    $parts = @(
        'private static class CombatPacketRules {'
        foreach ($name in 'ValidateEnemyHitBatchPacket','IsCompleteEnemyHit','IsFinite') {
            (Get-TestMember -Index $Index -TypeName $rules -Kind Method -Name $name).Source
        }
        (Get-TestMember -Index $Index -Id 'T:EtgMultiplayer.PacketSlice').Source
        'private static class PacketInput {'
        (Get-TestMember -Index $Index -TypeName EtgMultiplayer.PacketInput -Kind Method -Name Slice).Source
        '} private static class WireProtocol {'
        foreach ($name in 'Magic','Revision','MaxPeers','EnvelopeSize','DatagramBudget','MaxInnerPayload','MsgEnemyHitBatch') {
            (Get-TestMember -Index $Index -Id "F:EtgMultiplayer.WireProtocol.$name").Source
        }
        '} private static class Port {'
        foreach ($name in $constants) {
            (Get-TestMember -Index $Index -Id "F:$plugin.$name").Source.Replace('private const','internal const')
        }
        (Get-TestMember -Index $Index -Id "F:$plugin.CombatPacketAccess.MaxDamageCategory").Source
        (Get-TestMember -Index $Index -Id "F:$plugin.DirectGunStatus").Source
        (Get-TestMember -Index $Index -TypeName "$plugin+CombatPacketAccess" -Kind Method -Name FreezeHit).Source
        (Get-TestMember -Index $Index -TypeName $plugin -Kind Method -Name FreezeHitPacketValid).Source
        '} }'
    )
    $parts -join [Environment]::NewLine
}

function Get-PacketRevisionOwner($Index) {
    $revision = Get-TestMember -Index $Index -Id 'F:EtgMultiplayer.ParticipantIdentityFlow.ProtocolRevision'
    "internal static class ParticipantIdentityFlow { $($revision.Source) }"
}

function Get-PacketEntryMembers($Index) {
    $method = @{ Index=$Index; TypeName='EtgMultiplayer.EtgMultiplayerPlugin'; Kind='Method' }
    $range = 'System.Byte[]','System.Int32','System.Int32'
    $prepare = $range + @('EtgMultiplayer.StateFrameCoalesceWire.CoalescedSubPacket[]','EtgMultiplayer.WireEnvelope','System.Byte[]','System.Int32')
    [ordered]@{
        Whole = Get-TestMember @method -Name IsCompletePacket -ParameterTypes 'System.Byte[]'
        Slice = Get-TestMember @method -Name IsCompletePacket -ParameterTypes $range
        Range = Get-TestMember @method -Name TryValidatePacketRange -ParameterTypes ($range + 'System.Boolean') -RefKinds None,None,None,Out
        Shape = Get-TestMember @method -Name TryValidatePacketShape -ParameterTypes ($range + 'System.Byte' + 'System.Boolean') -RefKinds None,None,None,None,Out
        Envelope = Get-TestMember @method -Name IsCompleteWorldEnvelopeRange -ParameterTypes $range
        Prepare = Get-TestMember @method -Name TryPrepareWorldEnvelope -ParameterTypes $prepare -RefKinds None,None,None,None,Out,Out,Out
    }
}

# Bind each outer label, never a nested subtype switch. Preserve grouped sections
# and their real member locations for per-domain projection.
function Get-PacketOuterCases($Index, $Member, [string]$Expression = 'opcode') {
    $outer = @($Member.Node.Body.Statements | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.SwitchStatementSyntax] -and $_.Expression.ToString() -ceq $Expression
    })
    if ($outer.Count -ne 1) { throw "Expected one switch ($Expression) in $($Member.Id)" }
    $getModel = [Microsoft.CodeAnalysis.Compilation].GetMethod('GetSemanticModel', [type[]]@([Microsoft.CodeAnalysis.SyntaxTree],[bool]))
    $model = $getModel.Invoke($Index.Compilation, [object[]]@($Member.Node.GetLocation().SourceTree,$false))
    foreach ($section in $outer[0].Sections) {
        foreach ($label in $section.Labels) {
            if ($label -is [Microsoft.CodeAnalysis.CSharp.Syntax.DefaultSwitchLabelSyntax]) { continue }
            $constant = [Microsoft.CodeAnalysis.CSharp.CSharpExtensions]::GetConstantValue($model, $label.Value, [Threading.CancellationToken]::None)
            if (!$constant.HasValue -or ($constant.Value -isnot [byte] -and $constant.Value -isnot [int]) -or
                $constant.Value -lt 0 -or $constant.Value -gt 255) { throw "Unbound byte $label in $($Member.Id)" }
            [pscustomobject]@{
                Opcode = [int]$constant.Value; Name = $label.Value.ToString(); Member = $Member
                Section = $section; Line = $label.GetLocation().GetLineSpan().StartLinePosition.Line + 1
            }
        }
    }
}

function Get-PacketLegacyCases($Index) {
    $entries = Get-PacketEntryMembers $Index
    $tables = [ordered]@{ Whole=$entries.Whole; Shape=$entries.Shape }
    foreach ($part in 'SimplePacket','LowWorld','MidWorld','BWorld','HighWorld','TopWorld') {
        $selector = @{
            Index=$Index; TypeName='EtgMultiplayer.EtgMultiplayerPlugin'; Kind='Method'; Name="TryValidate$($part)Range"
            ParameterTypes='System.Byte[]','System.Int32','System.Int32','System.Byte','System.Boolean'
            RefKinds='None','None','None','None','Out'
        }
        $tables[$part] = Get-TestMember @selector
    }
    $whole = @{}; $shape = @{}; $counts = [ordered]@{}
    foreach ($key in $tables.Keys) {
        $isWhole = $key -eq 'Whole'
        $target = if ($isWhole) { $whole } else { $shape }
        $expression = if ($isWhole) { 'data[4]' } else { 'opcode' }
        $cases = @(Get-PacketOuterCases $Index $tables[$key] $expression)
        $counts[$key] = $cases.Count
        foreach ($case in $cases) {
            if ($target.ContainsKey($case.Opcode)) { throw ('Duplicate 0x{0:X2} in {1}' -f $case.Opcode,$key) }
            $target.Add($case.Opcode, $case)
        }
    }
    [pscustomobject]@{ Members=$entries; Whole=$whole; Shape=$shape; Counts=$counts }
}
