#requires -Version 7.0
param([string]$ProductRoot = (Split-Path -Parent $PSScriptRoot), [string]$Revision)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName Microsoft.CodeAnalysis.CSharp
$ProductRoot = (Resolve-Path -LiteralPath $ProductRoot).Path
if ($Revision) {
    $commit = git -C $ProductRoot rev-parse --verify --end-of-options "$Revision^{commit}"
    if ($LASTEXITCODE) { throw "Unknown product revision: $Revision" }
}
function Get-Source([string]$name) {
    $path = "src/$name.cs"
    if (!$Revision) { return [IO.File]::ReadAllText((Join-Path $ProductRoot $path)) }
    $lines = git -C $ProductRoot show "${commit}:$path"
    if ($LASTEXITCODE) { throw "Cannot read $path at $Revision" }
    $lines -join "`n"
}
$options = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion([Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
function Get-Tree([string]$text) { [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($text, $options) }
function Get-Slice([object]$file, [string[]]$methods, [switch]$MethodsOnly) {
    $class = $file.DescendantNodes() | Where-Object { $_.Identifier.ValueText -ceq 'EtgMultiplayerPlugin' -and $_.Members }
    foreach ($m in $class.Members) {
        if ((!$MethodsOnly -and $m -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) -or $m.Identifier.ValueText -cin $methods) {
            if ($m.Identifier.ValueText -ceq 'IsActualSteamMember' -and !$m.Modifiers.ToString().Contains('static')) { continue }
            $m.ToString()
        }
    }
}
$directory = (Get-Tree (Get-Source EtgMultiplayerSteamDirectory)).GetRoot()
$browser = (Get-Tree (Get-Source EtgMultiplayerBrowserUi)).GetRoot()
$bridge = (Get-Tree (Get-Source EtgMultiplayerSteamBridge)).GetRoot()
$pinned = $bridge.ToString().Contains('SteamGameBridge.InstallFailure')
$reusedQuery = $directory.ToString().Contains('directoryQuery = CallResult<LobbyMatchList_t>.Create()')
$symbols = @(if ($pinned) { 'GAME_BRIDGE_PIN' }; if ($reusedQuery) { 'REUSED_DIRECTORY_QUERY' })
if ($symbols.Count) { $options = $options.WithPreprocessorSymbols([string[]]$symbols) }
$members = @(
    if ($pinned) { Get-Slice $bridge 'SteamAvailabilityDetail' -MethodsOnly }
    Get-Slice $directory @('RequestSteamDirectory','ReadDirectoryRoom','ValidateSteamRoomAuthority','CompleteDirectory','OnDirectoryData','JoinDirectoryRoom','EnsureDirectoryCallback','FailDirectory','IsActualSteamMember','ChangeSteamVisibility','SetSteamRoomJoinable','TrySetSteamRoomJoinable','PublishSteamDiscovery','TickSteamRoomPublication')
    if ($reusedQuery) { Get-Slice $directory 'CancelSteamDirectory' -MethodsOnly }
    Get-Slice ((Get-Tree (Get-Source EtgMultiplayerSteamBridge)).GetRoot()) @('LeaveSteamLobby') -MethodsOnly
    Get-Slice $browser @('BrowserFilterDue','RefreshBrowserFilter','UpdateBrowser','SelectedBrowserRoom','BrowserRefreshNote','BrowserModeText','SelectBrowserRow')
)
$types = $directory.DescendantNodes() | Where-Object { $_.Identifier.ValueText -cin 'SteamRoomText','SteamRoomVisibility','SteamRoomListing' -and $_.Members } | ForEach-Object ToString
$trees = [Collections.Generic.List[Microsoft.CodeAnalysis.SyntaxTree]]::new()
$trees.Add((Get-Tree ("using System; using System.Collections.Generic; using System.Globalization; using System.Text; using Steamworks; namespace EtgMultiplayer {" + ($types -join "`n") + "`npublic partial class EtgMultiplayerPlugin {" + ($members -join "`n") + '}}')))
foreach ($name in 'EtgMultiplayerProtocol','EtgMultiplayerReliableStream','EtgMultiplayerTransport','EtgMultiplayerSteamLobby','EtgMultiplayerSteamRejoinRules') {
    $trees.Add((Get-Tree (Get-Source $name)))
}
# Before 9c SteamRoomListing lived in the plugin source; only 9c needs a location provider.
if (-not ($directory.DescendantNodes() | Where-Object { $_.Identifier.ValueText -ceq 'SteamRoomListing' -and $_.Members })) {
    $trees.Add((Get-Tree (Get-Source SteamRoomListing)))
    $trees.Add((Get-Tree ("using SteamDirectoryPing = EtgMultiplayer.FixtureLocationSdk;`n" + (Get-Source SteamDirectoryLocations))))
}
if ($pinned) { $trees.Add((Get-Tree (Get-Source SteamGameBridge))) }
$trees.Add((Get-Tree ([IO.File]::ReadAllText((Join-Path $PSScriptRoot 'SteamDirectoryPredictionTests.cs')))))
$refs = [Collections.Generic.List[Microsoft.CodeAnalysis.MetadataReference]]::new()
foreach ($path in ([AppContext]::GetData('TRUSTED_PLATFORM_ASSEMBLIES') -split [IO.Path]::PathSeparator)) {
    $refs.Add([Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($path))
}
$build = [Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create('DirectoryPrediction', $trees.ToArray(), $refs.ToArray(),
    [Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new([Microsoft.CodeAnalysis.OutputKind]::DynamicallyLinkedLibrary))
$stream = [IO.MemoryStream]::new()
try {
    $result = $build.Emit($stream)
    if (!$result.Success) { throw (($result.Diagnostics | Where-Object Severity -eq Error) -join "`n") }
    $type = [Reflection.Assembly]::Load($stream.ToArray()).GetType('EtgMultiplayer.EtgMultiplayerPlugin')
    $errors = $type::RunPredictionTests()
    if ($errors) { throw "$errors directory prediction case(s) failed: $Revision" }
} finally { $stream.Dispose() }
