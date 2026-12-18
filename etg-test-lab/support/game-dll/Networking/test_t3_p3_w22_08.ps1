param([switch] $IsolateConcurrentNetworking)
$ErrorActionPreference = 'Stop'
$root = ([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../../..')))
$source = Get-Content -LiteralPath (Join-Path $root 'src/Networking/EtgMultiplayerAuthoredAudioTransport.cs') -Raw
$adapter = Get-Content -LiteralPath (Join-Path $root 'src/Presentation/EtgMultiplayerAuthoredAudioPlayerImpactCapture.cs') -Raw
function Require([bool] $condition, [string] $message) {
    if (-not $condition) { throw $message }
}
Require ($source -match 'internal sealed class AuthoredAudioTransport' -and $source -notmatch 'partial class EtgMultiplayerPlugin') 'Transport extraction is missing.'
Require ($adapter -match 'PlayerImpactAudioRuntime\.IPlayback\.NowMillis' -and $adapter -match 'PlayerImpactAudioRuntime\.IPlayback\.Play\(') 'Native impact playback must still be implemented by the plugin.'
Require ($source -match 'if \(!sent && object\.ReferenceEquals\(scope, port\.authoredAudioDeliveryLease\)\)\s+inbox\.UnmarkAck' -and
    $source -match 'if \(!sent && object\.ReferenceEquals\(scope, port\.authoredAudioDeliveryLease\)\) inbox\.RetryAck') 'An ACK may not be retried into a superseding scope.'
Require ($source -match 'peer\.binding != connection\.originBinding\) return;\s*peer\.sender\.ReceiveAck\(packet\)') 'An ACK may not advance a reused peer binding.'
Require ($source -match 'SendAuthoredAudioRelayEnd\(port, key\);\s+port\.authoredAudioRelayLeases\.Remove\(key\)' -and
    $source -match 'if \(!port\.authoredAudioRelayLeases\.TryGetValue\(key, out identity\)\) return;') 'Duplicate relay retirement must not send duplicate end packets.'
Require ($adapter -match 'class AuthoredAudioPeerDelivery\s*\{[^}]+readonly Dictionary<ulong, AuthoredAudioTrackedEmitter> emitters\s*=\s*new Dictionary<ulong, AuthoredAudioTrackedEmitter>' -and
    $source -match 'peer\.emitters\.Remove\(identity\.emitterLease\);') 'Emitters must be independently tracked and retired per peer.'
Write-Host 'PASS: transport structure, stale ACK guards, relay retirement, per-peer emitters, and plugin playback adapter.'

# Compile the product using the project's checked build reference list from the
# current worktree. Roslyn checks the full C# 5 compilation in memory; do not
# deploy, launch the game, or write a product assembly.
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll')
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')
$rsp = Join-Path $root 'build/product-compile.rsp'
Require (Test-Path -LiteralPath $rsp) 'The local product compiler response file is missing.'
$references = [System.Collections.Generic.List[Microsoft.CodeAnalysis.MetadataReference]]::new()
$trees = [System.Collections.Generic.List[Microsoft.CodeAnalysis.SyntaxTree]]::new()
$parse = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::new([Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
foreach ($line in Get-Content -LiteralPath $rsp) {
    $arg = $line.Trim('"')
    if ($arg -match '^-r:(.*)$') {
        $references.Add([Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($Matches[1]))
    } elseif ($arg -match '\.cs$') {
        Require ($arg.StartsWith($root, [StringComparison]::OrdinalIgnoreCase)) 'Compiler source lies outside the assigned worktree.'
        $trees.Add([Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText(
            [IO.File]::ReadAllText($arg), $parse, $arg))
    }
}
Require ($trees.Count -gt 2 -and $references.Count -gt 2) 'Product compile inputs not found.'
$opts = [Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new([Microsoft.CodeAnalysis.OutputKind]::DynamicallyLinkedLibrary)
$opts = $opts.WithAllowUnsafe($true)
$compilation = [Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create('AuthoredAudioTransportCompileCheck', $trees, $references, $opts)
$errors = @($compilation.GetDiagnostics() | Where-Object Severity -eq 'Error')
if ($errors.Count -gt 0 -and $IsolateConcurrentNetworking) {
    $isolated = @(
        (Join-Path $root 'src/Networking/EtgMultiplayerModReceivePump.cs'),
        (Join-Path $root 'src/Networking/EtgMultiplayerChallengeRoomTransport.cs')
    )
    $unexpected = @($errors | Where-Object {
        $_.Location.SourceTree.FilePath -notin $isolated -or
        $_.Id -notin @('CS0246','CS0539','CS0535','CS0103')
    })
    if ($unexpected.Count -eq 0) {
        Write-Host 'Full worktree build blocked by concurrent networking edits; rerunning with those two files at HEAD in memory only.'
        foreach ($path in $isolated) {
            $relative = $path.Substring($root.Length + 1).Replace('\','/')
            $original = @(& git -C $root show "HEAD:$relative") -join [Environment]::NewLine
            Require ($LASTEXITCODE -eq 0 -and [bool]$original) "Could not read baseline $relative."
            $oldTree = $compilation.SyntaxTrees | Where-Object FilePath -eq $path | Select-Object -First 1
            $newTree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($original, $parse, $oldTree.FilePath)
            $compilation = $compilation.ReplaceSyntaxTree($oldTree, $newTree)
        }
        $errors = @($compilation.GetDiagnostics() | Where-Object Severity -eq 'Error')
    }
}

if ($errors.Count -gt 0) {
    $errors | Select-Object -First 35 | ForEach-Object { Write-Host $_.ToString() }
    throw "C# 5 product compile failed with $($errors.Count) errors."
}
Write-Host 'PASS: in-memory C# 5 product compile.'

