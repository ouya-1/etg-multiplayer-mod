param([string]$PreFixRevision)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$project = Split-Path -Parent $PSScriptRoot
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll')
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')

function Source([string]$path) { [IO.File]::ReadAllText((Join-Path $project $path)) }
function Parse([string]$text) { [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($text).GetRoot() }
function Member($root, [string]$name) {
    $matches = @($root.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MemberDeclarationSyntax] -and
        ($_.Identifier.ValueText -ceq $name -or
        ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and $_.Declaration.Variables.Identifier.ValueText -ccontains $name))
    })
    if ($matches.Count -ne 1) { throw "Expected one member: $name" }
    $matches[0].ToString()
}

$path = 'src/EtgMultiplayerSellPresentation.cs'
$product = if ($PreFixRevision) {
    $text = & git -C $project show "${PreFixRevision}:$path"
    if ($LASTEXITCODE -ne 0) { throw "Could not read pre-fix sell presentation at $PreFixRevision" }
    $text -join "`n"
} else { Source $path }
$productTree = Parse $product
$deliveryTree = Parse (Source 'src/EtgMultiplayerSellDelivery.cs')
$environmentTree = Parse (Source 'src/EtgMultiplayerEnvironment.cs')
$drop = Parse (Source 'tests/SellCreepDropTests.cs')
$presentation = Parse (Source 'tests/SellPresentationTests.cs')
$stubs = foreach ($stub in (@($drop.Members) + @($presentation.Members))) {
    if ([string]$stub.Name -eq 'EtgMultiplayer') { continue }
    $code = $stub.ToFullString()
    if ($stub.Identifier.ValueText -eq 'SellCellController') {
        foreach ($wrapper in $stub.Members) {
            if ($wrapper.Identifier.ValueText -in 'FlightTick', 'Disable', 'Open') { $code = $code.Replace($wrapper.ToFullString(), '') }
        }
    }
    $code
}
$members = @(
    foreach ($name in 'EnvironmentSellPit', 'sellPitApplied', 'HandleSellPitState', 'ApplySellPitState') { Member $productTree $name }
    foreach ($name in 'MsgSellControl', 'SellPitStage') { Member $deliveryTree $name }
    foreach ($name in 'MsgEnvironmentState', 'EnvironmentPacketSize', 'EnvironmentTriggered') { Member $environmentTree $name }
    foreach ($name in 'EnvironmentState', 'environmentStates', 'EnvironmentId', 'IsFinite') { Member $presentation $name }
)
$definition = (Source 'tests/SellPitReplayTests.cs') + "`n" + ($stubs -join "`n") +
    "`nnamespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {`n" + ($members -join "`n") + "`n} }"
$fixture = Add-Type -TypeDefinition $definition -CompilerOptions @('/langversion:5', '/define:SELL_PRESENTATION', '/nowarn:0169,0649') -PassThru |
    Where-Object FullName -CEQ 'EtgMultiplayer.EtgMultiplayerPlugin'
$failures = @($fixture::RunSellPitReplayTests())
if ($PreFixRevision) {
    if ($failures.Count -ne 1 -or $failures[0] -cne 'delayed-live-terminal-plays-missed-blast') {
        throw "Pre-fix negative control did not isolate the missed blast: $($failures -join ', ')"
    }
    Write-Output "Pre-fix negative control detected at $PreFixRevision"
} elseif ($failures.Count) {
    throw "Sell pit replay failed: $($failures -join ', ')"
}
