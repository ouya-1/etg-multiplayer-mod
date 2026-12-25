#requires -Version 7.0
[CmdletBinding()]
param(
    [string]$SourceDirectory = (Join-Path ((Join-Path $PSScriptRoot '../../..')) 'src'),
    [string]$Revision = '',
    [string]$NativeSource = $env:ETGM_DECOMPILED_ROOT
)

function Resolve-EtgmSrc([string]$root, [string]$fileName) {
    $dir = $root
    $files = @(Get-ChildItem -LiteralPath $dir -Recurse -File -Filter $fileName -ErrorAction Stop |
        Where-Object { $_.Name -eq $fileName })
    if ($files.Count -ne 1) { throw "Expected one $fileName under $dir, found $($files.Count)" }
    return $files[0].FullName
}
function Resolve-EtgmRevisionPath([string]$repo, [string]$rev, [string]$fileName, [switch]$Optional) {
    $files = @(& git -C $repo ls-tree -r --name-only --end-of-options $rev -- src |
        Where-Object { [IO.Path]::GetFileName($_) -ceq $fileName })
    if ($LASTEXITCODE -ne 0) { throw "Cannot list revision: $rev" }
    if ($Optional -and !$files.Count) { return }
    if ($files.Count -ne 1) { throw "Expected one $fileName at $rev, found $($files.Count)" }
    return $files[0]
}

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
if (!$NativeSource) { $NativeSource = Join-Path $PSScriptRoot '../../../../decompiled' }
$originals = @{}
foreach ($file in 'PlayerController', 'MineCartController', 'GungeonActions', 'InControl/OneAxisInputControl', 'InControl/InputControlState') {
    $path = Join-Path $NativeSource "$file.cs"
    if (![IO.File]::Exists($path)) { Write-Output "BLOCKED: missing $file.cs; set ETGM_DECOMPILED_ROOT"; exit 2 }
    $originals[$file] = [IO.File]::ReadAllText($path)
}
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll')
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')
$project = (Join-Path $PSScriptRoot '../../..')
if ($Revision) {
    $sourcePath = Resolve-EtgmRevisionPath $project $Revision 'EtgMultiplayerMineCart.cs'
    $lines = & git -C $project show ($Revision + ':' + $sourcePath)
    if ($LASTEXITCODE -ne 0) { throw "Cannot read revision: $Revision" }
    $source = $lines -join "`n"
} else {
    $sourcePath = Resolve-EtgmSrc $SourceDirectory 'EtgMultiplayerMineCart.cs'
    $source = [IO.File]::ReadAllText($sourcePath)
}
$tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($source)
if (@($tree.GetDiagnostics() | Where-Object Severity -eq Error).Count) { throw 'Product source has parse errors.' }
$owners = @($tree.GetRoot().DescendantNodes() | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and
    $_.Identifier.ValueText -ceq 'EtgMultiplayerPlugin'
})
if ($owners.Count -ne 1) { throw 'Product class is not unique.' }
$names = @(
    'MineCartLateUpdatePrefix', 'RestateMirroredCartAppearance', 'CartRestateBailReason', 'HasCartRiders',
    'cartRiders', 'cartRestateCalls', 'cartRestateLastFrame', 'cartRestateBails', 'cartPoseStep',
    'cartRestateFrame', 'cartRestateCount', 'cartAppearanceTicks',
    'MineCartState', 'mineCartState', 'EmptyCartAuthState', 'cartDrivers', 'MineCartHandle', 'mineCartHandles',
    'LocalCartSlot', 'LocalCartKey', 'EnsureCartKeyCapacity', 'ForgetCart', 'AddCartRider', 'RemoveCartRider',
    'MineCartWord', 'BuildMineCartRequest', 'SendCartRequest', 'CartRequestAnswered', 'TickMineCartRequestRetry',
    'SendOrApplyCartBoard', 'SendOrApplyCartLeave', 'ReportCartPose', 'HandleMineCartRequest', 'ApplyCartBoard',
    'ApplyCartLeave', 'PublishCartChange', 'NextHostCartStateSeq', 'FindCartKeyForSlot',
    'RecordAndBroadcastHostEmptyCartState', 'TickHostEmptyCartBursts', 'ReplayMineCartBaselineTo',
    'SendCartState', 'BuildCartStatePacket', 'BuildCartEmptyStatePacket', 'SendCartEmptyState',
    'ValidateCartRiders', 'TryRiderPosition', 'TickHostMineCartAuthority', 'HandleMineCartState', 'ApplyCartTable',
    'PruneStaleCartTables', 'SetCartAuthoritativePose', 'TickMineCartMirrors', 'MirrorCartPose', 'TickMineCart',
    'TickLocalMineCartRole', 'TickLocalCartDriver', 'MineCartPassengerOffset', 'EnterLocalCartPin',
    'PinLocalPlayerToCart', 'ReleaseLocalCartRole'
)
$parts = [Collections.Generic.List[string]]::new()
$riderGate = ''
if ($source.Contains('"HandlePlayerRiderInput"')) {
    $names += 'MineCartRiderInputPrefix'
    $riderGate = 'if (!MineCartRiderInputPrefix(cart, rider, 1f, cart.mover)) return;'
} elseif (!$Revision) { throw 'Missing native rider input hook' }
foreach ($member in $owners[0].Members) {
    if ($member -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and
        $member.Modifiers.Text -contains 'const' -and
        $member.Declaration.Variables[0].Initializer.Value -is [Microsoft.CodeAnalysis.CSharp.Syntax.LiteralExpressionSyntax]) {
        $parts.Add($member.ToString())
    }
}
foreach ($name in $names) {
    $members = @($owners[0].Members | Where-Object {
        if ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) {
            $_.Declaration.Variables.Identifier.ValueText -ccontains $name
        } else {
            $_.PSObject.Properties['Identifier'] -and $_.Identifier.ValueText -ceq $name
        }
    })
    if ($members.Count -ne 1) { throw "Product member is missing or ambiguous: $name" }
    $parts.Add($members[0].ToString())
}
$generated = 'using System; using System.Collections.Generic; using System.Runtime.InteropServices; using UnityEngine; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {' +
    ($parts -join "`n") + '}}'
$fixture = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'MineCartSessionPrefixTests.cs'))
$playerTree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($originals.PlayerController)
$inputMethod = $playerTree.GetRoot().Members.Members | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $_.Identifier.ValueText -eq 'HandlePlayerInput'
}
$interact = $inputMethod.DescendantNodes() | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and $_.Condition.ToString() -match '^playerInteractable != null && .*InteractAction.WasPressed$'
}
$outer = $interact.Ancestors() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] } | Select-Object -First 1
$bindings = [regex]::Matches($originals.GungeonActions, '(?m)^\s*InteractAction\.AddDefaultBinding\(.+?\);').Value
$native = $originals.MineCartController
$start = $native.IndexOf('GungeonActions activeActions =', $native.IndexOf('void HandlePlayerRiderInput('))
$end = $native.IndexOf('if (!activeActions.DodgeRollAction.', $start)
$driver = $native.Substring($start, $end - $start)
$inputSource = @"
using InControl;
using UnityEngine;
public partial class GungeonActions {
    public GungeonActions() { $($bindings -join "`n") }
}
public partial class MineCartController : CartBody {
    public void Drive(PlayerController targetRider) {
        PlayerController playerController = targetRider;
        var m_pathMover = mover;
        $driver
    }
}
namespace EtgMultiplayer {
    public partial class EtgMultiplayerPlugin {
        void Drive(MineCartController cart, PlayerController rider) {
            if (game.IsPaused) return;
            $riderGate
            cart.Drive(rider);
        }
    }
}
public partial class PlayerController {
    public bool CanInteract(object playerInteractable) {
        var m_activeActions = BraveInput.GetInstanceForPlayer(PlayerIDX).ActiveActions;
        return ($($outer.Condition)) && ($($interact.Condition));
    }
}
"@
$syntaxTrees = [Microsoft.CodeAnalysis.SyntaxTree[]]@(
    [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($generated),
    [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($fixture),
    [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($inputSource),
    [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($originals['InControl/OneAxisInputControl']),
    [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($originals['InControl/InputControlState'])
)
$references = [Collections.Generic.List[Microsoft.CodeAnalysis.MetadataReference]]::new()
foreach ($assemblyPath in ([AppContext]::GetData('TRUSTED_PLATFORM_ASSEMBLIES') -split [IO.Path]::PathSeparator)) {
    $references.Add([Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($assemblyPath))
}
$options = [Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new(
    [Microsoft.CodeAnalysis.OutputKind]::DynamicallyLinkedLibrary)
$compilation = [Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create(
    ('MineCartSessionPrefix_' + [guid]::NewGuid().ToString('N')), $syntaxTrees, $references.ToArray(), $options)
$stream = [IO.MemoryStream]::new()
try {
    $emitted = $compilation.Emit($stream)
    if (-not $emitted.Success) {
        $emitted.Diagnostics | ForEach-Object { Write-Output $_.ToString() }
        throw 'Mine cart prefix regression did not compile.'
    }
    $assembly = [Reflection.Assembly]::Load($stream.ToArray())
} finally {
    $stream.Dispose()
}
$entry = $assembly.GetType('EtgMultiplayer.EtgMultiplayerPlugin').GetMethod('Run')
$writer = [IO.StringWriter]::new()
$original = [Console]::Out
try {
    [Console]::SetOut($writer)
    $exitCode = $entry.Invoke($null, $null)
} finally {
    [Console]::SetOut($original)
    $output = $writer.ToString()
    $writer.Dispose()
}
Write-Output "SOURCE revision=$(if ($Revision) { $Revision } else { 'working-tree' }) path=$sourcePath"
Write-Output 'LIMITS: Product prefix, TickMineCart, authority, packet codecs, mirror and role transitions. Doubles for Unity, transport, peer status, lookup, seat spawning and animation. Offline in-memory only.'
Write-Output 'INPUT: Original interaction gates, bindings and OneAxisInputControl; simulated devices.'
Write-Output $output
if ($exitCode -ne 0) { throw 'Mine cart session prefix regression failed.' }
