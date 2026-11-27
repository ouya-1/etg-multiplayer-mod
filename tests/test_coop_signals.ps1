param([string]$ProductRoot = (Split-Path -Parent $PSScriptRoot), [string]$ProductRevision, [switch]$NetPoseControl)
# Run in a fresh pwsh -NoProfile process. All generated C# and the fixture assembly stay in memory.
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required.' }
$src = (Resolve-Path -LiteralPath (Join-Path $ProductRoot 'src')).Path
Add-Type -AssemblyName Microsoft.CodeAnalysis.CSharp
$trees = @{}
function Get-ProductText($file) {
    if (!$ProductRevision) { return [IO.File]::ReadAllText((Join-Path $src "$file.cs")) }
    $lines = git -C $ProductRoot show "${ProductRevision}:src/$file.cs"
    if ($LASTEXITCODE) { throw "Cannot read $file.cs from revision $ProductRevision" }; $lines -join "`n"
}
function Get-Member($file, $name) {
    if (!$trees.ContainsKey($file)) {
        $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText((Get-ProductText $file))
        $trees[$file] = $tree.GetRoot().DescendantNodes([Func[Microsoft.CodeAnalysis.SyntaxNode,bool]]{ param($node) $node -is [Microsoft.CodeAnalysis.CSharp.Syntax.CompilationUnitSyntax] -or $node -is [Microsoft.CodeAnalysis.CSharp.Syntax.BaseNamespaceDeclarationSyntax] -or $node -is [Microsoft.CodeAnalysis.CSharp.Syntax.TypeDeclarationSyntax] }).Where({ $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MemberDeclarationSyntax] -and $_.Identifier.ValueText })
    }
    $found = @($trees[$file].Where({ $_.Identifier.ValueText -ceq $name -and $_ -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.ConstructorDeclarationSyntax] }))
    if ($found.Count -ne 1) { throw "Expected one declaration: $file/$name, found $($found.Count)" }
    $found[0]
}
function Get-Hook($file, $method, $pattern) {
    $body = Get-Member $file $method
    $found = @($body.DescendantNodes().Where({ $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.StatementSyntax] -and $_.ToString() -match $pattern }))
    if ($found.Count -ne 1) { throw "Expected one live statement matching $pattern in $file/$method, found $($found.Count)" }
    $found[0].ToString()
}
$world = 'EtgMultiplayerWorld'; $lifecycle = 'EtgMultiplayerLifecycle'; $hud = 'EtgMultiplayerHud'
$pieces = @(
    foreach ($file in 'CoopSignalState','EtgMultiplayerCoopSignals') { Get-ProductText $file }
    $ui = Get-ProductText 'EtgMultiplayerCoopCommsHud'
    if ($NetPoseControl) {
        $site = 'Bounds bounds = body.renderer.bounds;'
        if ([regex]::Matches($ui,[regex]::Escape($site)).Count -ne 1) { throw 'NetPose control site not unique' }
        $ui = $ui.Replace($site, "$site bounds.center = peer.netPos;")
    }; $ui
    'namespace EtgMultiplayer {'
    foreach ($name in 'WireProtocol','WireSessionKey','WireEnvelope','EnvelopeCodec','ShotRecordLayout') { (Get-Member 'EtgMultiplayerProtocol' $name).ToString() }
    'public partial class EtgMultiplayerPlugin {'
    foreach ($name in 'WrapWithScope','WrapWorldPacket','WrapPoseForOrigin','SendWorldPacket','HandleWorldEnvelope') { (Get-Member $world $name).ToString() }
    foreach ($name in 'CoopSlotConnected','TryCoopPosition') { (Get-Member $lifecycle $name).ToString() }
    foreach ($field in @(@('EtgMultiplayerNames','slotLabels'),@('EtgMultiplayerMinimap','MinimapWorldScale'))) {
        $decl = @(([Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText((Get-ProductText $field[0]))).GetRoot().DescendantNodes().Where({ $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and $_.Declaration.Variables.Identifier.ValueText -ceq $field[1] }))
        if ($decl.Count -ne 1) { throw "Missing product field $($field[1])" }; $decl[0].ToString()
    }
    (Get-Member $hud 'SlotColor').ToString()
    $identity = 'EtgMultiplayerIdentityAnnouncements'
    foreach ($name in 'IdentityAnnouncementCursor','IdentityAnnouncementContextCurrent','IdentityAnnouncementCurrent','RemoteIdentityAdmitted') { (Get-Member $identity $name).ToString() }
    # Keep the actual statement from each lifecycle/input hook, not the game's unrelated subsystems.
    $session = 'EtgMultiplayerSession'; $mod = 'EtgMultiplayerMod'
    "void TickSignals() { $(Get-Hook $mod Update '^coopCommsHud\.Tick\(this\);$') }"
    "void DrawSignals() { $(Get-Hook $mod OnGUI '^coopCommsHud\.Draw\(this\);$') }"
    "void RemoveRemotePlayer(int slot) { $(Get-Hook $session RemoveRemotePlayer '^coopSignals\.Remove\(slot\);$') }"
    "void PrepareCoopFloorLoad(int floor) { $(Get-Hook $lifecycle PrepareCoopFloorLoad '^coopSignals\.Clear\(\);$') }"
    "void ResetCoopSession() { $(Get-Hook $lifecycle ResetCoopSession '^coopSignals\.Clear\(\);$') }"
    # An else-if chain in HandleWorldPacket includes all subsequent branches in its AST node.
    foreach ($route in @(@($world,'HandleClientWorldPacket'), @($mod,'HandleWorldPacket'))) {
        $branch = @((Get-Member $route[0] $route[1]).DescendantNodes().Where({ $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and $_.Condition.ToString() -match '== CoopSignalWire\.Message$' }))
        if ($branch.Count -ne 1) { throw "Missing signal dispatch: $($route[1])" }
        if ($route[1] -eq 'HandleClientWorldPacket') { 'void HandleClientWorldPacket(byte[] packet,PeerHandle from) { Peer connection=peers[from];' }
        else { 'void HandleWorldPacket(byte[] data,PeerHandle from) { byte type=data[4];' }
        "if ($($branch[0].Condition)) $($branch[0].Statement) }"
    }
    '} }'
    foreach ($file in 'CoopSignalBoundaries','CoopSignalTests') { [IO.File]::ReadAllText((Join-Path $PSScriptRoot "$file.cs")) }
)
$imports = 'using System; using System.Collections.Generic; using System.Linq; using System.Text; using UnityEngine; using Dungeonator;'
$code = $imports + "`n" + (($pieces -replace '(?m)^using [^;\r\n]+;', '') -join "`n")
Write-Output "COOP-SIGNALS product=$src revision=$ProductRevision netPoseMutation=$NetPoseControl output=in-memory; managed transport, camera and UiTheme calls; no Unity, pixels, Steam or WINDOW pairing"
Add-Type -TypeDefinition $code -CompilerOptions '/warn:0'
[EtgMultiplayer.EtgMultiplayerPlugin]::RunCoopSignals()
