#requires -Version 7.0
param([string]$SnapshotRoot = '')
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
if (-not $SnapshotRoot) { $SnapshotRoot = $root }
$source = Join-Path (Resolve-Path -LiteralPath $SnapshotRoot).Path 'src'
$candidate = Join-Path $root 'src/EtgMultiplayerSimplePacketRange.cs'
$output = Join-Path $root ('build/simple-packet-range-' + (Get-Date -Format yyyyMMdd-HHmmss-fff))
$null = New-Item -ItemType Directory -Path $output -Force
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll')
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')

function Parse-Source([string]$Path) {
    [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($Path)).GetRoot()
}
function Select-Member($RootNode, [string]$Class, [string]$Name) {
    $matchesFound = @($RootNode.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and
        $_.Parent.Identifier.ValueText -ceq $Class -and $_.Identifier.ValueText -ceq $Name
    })
    if ($matchesFound.Count -ne 1) { throw "Expected one $Class.$Name (found $($matchesFound.Count))" }
    $matchesFound[0]
}

$product = Select-Member (Parse-Source $candidate) EtgMultiplayerPlugin TryValidateSimplePacketRange
$labels = @($product.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.CaseSwitchLabelSyntax] } |
    ForEach-Object { $_.Value.ToString() })
$rangeSnapshot = Join-Path $source 'EtgMultiplayerPacketValidation.cs'
if (Test-Path -LiteralPath $rangeSnapshot) {
    $rangeCases = (Select-Member (Parse-Source $rangeSnapshot) EtgMultiplayerPlugin TryValidatePacketShape).DescendantNodes() |
        Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.CaseSwitchLabelSyntax] } | ForEach-Object { $_.Value.ToString() }
    $overlap = @($rangeCases | Where-Object { $_ -cin $labels })
    if ($overlap.Count) { throw "Already in the snapshot range switch: $overlap" }
}

$mod = Parse-Source (Join-Path $source 'EtgMultiplayerMod.cs')
$legacy = @($mod.DescendantNodes() | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'IsCompletePacket' -and
    $_.Parent.Identifier.ValueText -ceq 'EtgMultiplayerPlugin' -and $_.ParameterList.Parameters.Count -eq 1
})
if ($legacy.Count -ne 1) { throw 'Expected one legacy whole-array validator' }
$legacyArms = foreach ($section in $legacy[0].Body.Statements[1].Sections) {
    $selected = @($section.Labels | Where-Object { $_.Value -and $_.Value.ToString() -cin $labels })
    if (-not $selected.Count) { continue }
    $selected | ForEach-Object { $_.ToString() }
    $section.Statements | ForEach-Object { $_.ToString() }
}
if (@($legacyArms | Where-Object { $_ -match '^case ' }).Count -ne $labels.Count) { throw 'A covered opcode has no old case' }
$legacyBody = "private static bool Legacy(byte[] data) { $($legacy[0].Body.Statements[0]) switch (data[4]) {`n" +
    ($legacyArms -join "`n") + "`ndefault: return false; } }"
$helpers = [ordered]@{CoinNamespace='IsCompleteCoinPacket'; Pickups='IsCompletePickupStatePacket'; SellDelivery='IsCompleteSellControlPacket';
    SellPresentation='IsCompleteSellPickupPacket'; Combat='IsFinite'}
$helperCode = foreach ($name in $helpers.Keys) {
    (Select-Member (Parse-Source (Join-Path $source "EtgMultiplayer$name.cs")) EtgMultiplayerPlugin $helpers[$name]).ToString()
}
$fieldSources = @('Mod','World','Floors','Combat','Vitals','Identity','Corpses','Currency','Pickups','PickupState','SellDelivery',
    'SellPresentation','ActiveEffects','Clover','Spice','Blanks','RocketSync','BossAssembly','Sharing','Lifecycle','Scoreboard',
    'PlayerMeshes','Environment','MineCart','Magnificence','Weapons')
$fields = [Collections.Generic.Dictionary[string,string]]::new([StringComparer]::Ordinal)
foreach ($name in $fieldSources) {
    $nodes = (Parse-Source (Join-Path $source "EtgMultiplayer$name.cs")).DescendantNodes() | Where-Object {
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

$fixture = Join-Path $PSScriptRoot 'SimplePacketRangeTests.cs'
$constants = Referenced-Constants (([IO.File]::ReadAllText($candidate), $legacyBody, ($helperCode -join "`n"),
    [IO.File]::ReadAllText($fixture)) -join "`n")
$admission = Parse-Source (Join-Path $source 'EtgMultiplayerCompanionAdmission.cs')
$removal = (Select-Member $admission CompanionAdmission IsRemovalPacket).ToString()
$flags = $admission.DescendantNodes() | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and $_.Parent.Identifier.ValueText -ceq 'CompanionAdmission' -and
    @($_.Declaration.Variables | Where-Object { $_.Identifier.ValueText -in @('DeathFlagsSilentRetire','DeathFlagsDisplacerImage') }).Count
} | ForEach-Object { $_.ToString() }
$projection = Join-Path $output 'LegacyProjection.cs'
[IO.File]::WriteAllText($projection, (@('using System; namespace EtgMultiplayer {', 'internal static class CompanionAdmission {',
    ($flags -join "`n"), $removal, '}', 'public partial class EtgMultiplayerPlugin {', ($constants -join "`n"),
    $legacyBody, ($helperCode -join "`n"), ('private static readonly byte[] Covered = { ' + ($labels -join ', ') + ' };'), '} }') -join "`n"))
$wire = @('Protocol','ReliableStream','ProjectileWire','DeathStreamWire','EnemyHealthWire','ProjectileDescriptor','GunSoulResetWire') |
    ForEach-Object { Join-Path $source "EtgMultiplayer$_.cs" }
$slice = Join-Path $root 'src/EtgMultiplayerPacketSlice.cs'
$types = Add-Type -Path (@($candidate, $projection, $fixture, $slice) + $wire) -CompilerOptions '/langversion:5' -PassThru
$productType = $types | Where-Object FullName -ceq 'EtgMultiplayer.EtgMultiplayerPlugin'
$result = $productType::RunSimplePacketRangeTests()
$result | Set-Content -LiteralPath (Join-Path $output 'result.txt') -Encoding utf8
Write-Output $result
Write-Output "Evidence: $output; legacy source: $source"
