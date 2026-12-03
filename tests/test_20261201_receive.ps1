param([string]$SourceDirectory = (Join-Path (Split-Path -Parent $PSScriptRoot) 'src'))
$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $SourceDirectory
$out = Join-Path $project ('build/review2074-receive-' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Force -Path $out | Out-Null
$generated = Join-Path $out ('ReceiveMembers-' + [Guid]::NewGuid().ToString('N') + '.cs')
$members = @{
    'EtgMultiplayerMod.cs' = @('InnerTypeOf', 'IsBudgetExemptDatagram', 'HandleStateCoalescedBatch', 'DispatchStateCoalescedBatch',
        'TryCoalesceWorldBroadcast', 'stateCoalescer', 'coalescedUnpackScratch', 'coalescedRealtimeBuffers', 'IsEnemySampleNewer')
    'EtgMultiplayerProfiler.cs' = @('CoalescedChildProfile', 'profileCoalescedChildren', 'ProfileCoalescedChild', 'ReportCoalescedChildren')
    'EtgMultiplayerWorld.cs' = @('MsgWorldEnvelope', 'WorldEnvelopeSize', 'BroadcastWorldPacket', 'WrapWorldPacket', 'WrapWithScope',
        'CanBorrowEnvelopeInner')
    'EtgMultiplayerIdentity.cs' = @('EnsureWireSession')
    'EtgMultiplayerProjectiles.cs' = @('ProjectileRecordSize')
    'EtgMultiplayerCombat.cs' = @('IsFinite')
    'EtgMultiplayerSimplePacketRange.cs' = @('IsCompleteSimpleEnemyHealth')
    'EtgMultiplayerEnemyHealth.cs' = @('HandleEnemyHealth', 'DeferEnemyHealth', 'PendingEnemyHealth', 'enemyHealthPending',
        'EnemyHealthPendingMax', 'EnemyHealthPendingSeconds')
}
$sourceFiles = Get-ChildItem -LiteralPath $SourceDirectory -Filter '*.cs'
$texts = @{}
foreach ($file in $sourceFiles) { $texts[$file.Name] = Get-Content -LiteralPath $file.FullName -Raw }
$modText = Get-Content (Join-Path $SourceDirectory 'EtgMultiplayerMod.cs') -Raw
$start = $modText.IndexOf('private static bool IsBudgetExemptDatagram')
$end = $modText.IndexOf('private ', $start + 20)
$exemption = $modText.Substring($start, $end - $start)
$world = $texts['EtgMultiplayerWorld.cs']
$borrow = [regex]::Match($world, '(?ms)^        private static bool CanBorrowEnvelopeInner\(.*?^        \}')
if (!$borrow.Success) { throw 'Missing envelope ownership classifier' }
$exemption += $borrow.Value
$constantNames = @([regex]::Matches($exemption, '(?<!\.)\b(?:Msg[A-Za-z0-9_]+|WorldEnvelopeSize)\b') |
    ForEach-Object Value | Sort-Object -Unique)
$constantNames += @('MsgVitalsReport', 'MsgVitalsSnapshot', 'MsgBossState', 'MsgRoomState', 'MsgSpectrePhase', 'MsgSuperhotReport',
    'MsgSuperhotState', 'MsgRunStats', 'MsgCorpseState', 'MsgCorpseRemove', 'MsgCorpseKick', 'MsgCorpseBlastFx')
foreach ($assembly in 'Microsoft.CodeAnalysis', 'Microsoft.CodeAnalysis.CSharp') {
    Add-Type -Path (Join-Path $PSHOME "$assembly.dll")
}
foreach ($name in $constantNames) {
    foreach ($file in $sourceFiles) {
        if ($texts[$file.Name] -match ('\bconst\s+(?:byte|int)\s+' + $name + '\s*=')) {
            $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($texts[$file.Name])
            $field = $tree.GetRoot().DescendantNodes() | Where-Object {
                $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and
                $_.Parent.Identifier.ValueText -eq 'EtgMultiplayerPlugin' -and
                $_.Declaration.Variables.Identifier.ValueText -ccontains $name
            } | Select-Object -First 1
            if (-not $field) { continue }
            if (-not $members.ContainsKey($file.Name)) { $members[$file.Name] = @() }
            $members[$file.Name] += $name
            break
        }
    }
}
$qualified = @([regex]::Matches($exemption, '\b([A-Za-z0-9_]+Wire)\.([A-Za-z0-9_]+)') |
    ForEach-Object { $_.Value } | Sort-Object -Unique)
$qualified += 'GunSoulResetWire.Message', 'GunSoulResetWire.AckMessage'
$qualified += 'DeathStreamWire.MsgEnemyDeath', 'ProjectileReflectionDeliveryWire.PacketKind', 'LichCosmicWire.MsgLichCosmic'
$qualified += $constantNames | Where-Object { $_ -like 'MsgGoop*' } | ForEach-Object { "GoopWire.$_" }
& (Join-Path $project 'tools/extract_product_members.ps1') -Source $SourceDirectory -Out $generated -Members $members
$stubs = [Collections.Generic.List[string]]::new()
foreach ($group in ($qualified | Group-Object { $_.Split('.')[0] })) {
    if ($group.Name -eq 'EnemyHealthWire') { continue }
    $declarations = [Collections.Generic.List[string]]::new()
    foreach ($file in $sourceFiles) {
        $text = $texts[$file.Name]
        if ($text -notmatch ('\bclass\s+' + $group.Name + '\b')) { continue }
        $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($text)
        $wireClass = $tree.GetRoot().DescendantNodes() | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -eq $group.Name
        } | Select-Object -First 1
        $text = $wireClass.ToString()
        foreach ($qualifiedName in $group.Group) {
            $name = $qualifiedName.Split('.')[1]
            $match = [regex]::Match($text, '\b(?:public|internal|private)\s+const\s+byte\s+' + $name + '\s*=\s*[^;]+;')
            if (-not $match.Success) { throw "Missing wire constant $qualifiedName" }
            $declarations.Add($match.Value.Replace('private ', 'internal '))
        }
        break
    }
    if ($declarations.Count -ne $group.Count) { throw "Missing wire class $($group.Name)" }
    $stubs.Add('internal static class ' + $group.Name + ' { ' + ($declarations -join "`n") + ' }')
}
$shapeCases = foreach ($selection in @(
        @{ File = 'EtgMultiplayerPacketValidation.cs'; Opcode = 'MsgProjectileSnapshot' },
        @{ File = 'EtgMultiplayerSimplePacketRange.cs'; Opcode = 'EnemyHealthWire.Message' })) {
    $pattern = '(?m)^                case ' + [regex]::Escape($selection.Opcode) + ':\s*valid = [^;]+;\s*return true;'
    $matched = [regex]::Match($texts[$selection.File], $pattern)
    if (-not $matched.Success) { throw "Missing product shape: $($selection.Opcode)" }
    $matched.Value
}
$shape = 'public partial class EtgMultiplayerPlugin { private static bool TryValidatePacketShape(byte[] data, int offset, int length, byte opcode, out bool valid) {' +
    'int count = data[offset + 6]; byte revision = data[offset + 7]; switch(opcode) {' + ($shapeCases -join "`n") +
    'default: valid = false; return false; } } }'
Add-Content -LiteralPath $generated -Value ("namespace EtgMultiplayer {`n" + ($stubs -join "`n") + "`n$shape`n}")
$files = @('Protocol', 'ReliableStream', 'Transport', 'TransportPolicy', 'SteamSocketsNative', 'SteamSocketsTransport',
    'StateCoalesce', 'EnemyHealthWire', 'ProjectileWire', 'BossChildrenWire') |
    ForEach-Object { Join-Path $SourceDirectory "EtgMultiplayer$_.cs" }
$files += Join-Path $PSScriptRoot 'steam-sockets/FakeBridgeExports.cs'
$files += Join-Path $PSScriptRoot 'test_20261201_receive.cs'
$files += $generated
$exe = Join-Path $out 'Receive20261201.exe'
& "$env:WINDIR/Microsoft.NET/Framework64/v4.0.30319/csc.exe" -nologo -noconfig -utf8output -langversion:5 -platform:x64 -optimize+ -codepage:65001 -r:System.dll -r:System.Core.dll "-out:$exe" $files
if ($LASTEXITCODE -ne 0) { throw 'RECEIVE_COMPILE_FAILED' }
& $exe $project
if ($LASTEXITCODE -ne 0) { throw 'RECEIVE_TEST_FAILED' }
