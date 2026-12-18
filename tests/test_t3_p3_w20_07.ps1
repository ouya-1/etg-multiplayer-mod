param([switch] $IsolateConcurrentNetworking)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$flowPath = Join-Path $root 'src/Presentation/EtgMultiplayerModReplicaPlayback.cs'
$hostPath = Join-Path $root 'src/Presentation/EtgMultiplayerMeduziBodyAnimation.cs'
$source = Get-Content -LiteralPath $flowPath -Raw
$bridge = Get-Content -LiteralPath $hostPath -Raw
function Require([bool] $condition, [string] $message) {
    if (-not $condition) { throw $message }
}
Require ($source -match '(?m)^#if !ETGM_DIFFICULTY_OFFLINE_TEST$' -and
    $source -match '(?m)^    internal sealed class ReplicaPlaybackFlow$' -and
    $source -notmatch 'partial class EtgMultiplayerPlugin') 'Playback must be a guarded, standalone service.'
Require ($bridge -match 'private readonly global::EtgMultiplayer.ReplicaPlaybackFlow' -and
    $bridge -match 'ApplyMeduziRootFrame\(id,') 'Keep a per-plugin service and the existing Meduzi adapter.'
foreach ($case in @(
    @('else replicaShadowReflectionMissing\+\+;[\s\S]{0,240}BuildReplicaBlobShadow\(actor\)', 'A missing native shadow builder must fall back.'),
    @('clip\.loopStart >= 0 && clip\.loopStart < clip\.frames\.Length', 'An invalid LoopSection start must be rejected.'),
    @('if \(actor == null\) \{ DeferEnemyChildAnim\(host, record\); continue; \}', 'A child update before its parent must be deferred.'),
    @('!EtgMultiplayerPlugin\.ReplicaSequenceIsNewer\(record\.seq, existing\.seq\)\) return;', 'Duplicate or stale pending records must not replace the newest.'),
    @('!EtgMultiplayerPlugin\.ReplicaSequenceIsNewer\(record\.seq, state\.childAnimSeq\)\)', 'Duplicate or stale applied records must be rejected.'),
    @('(?s)ResetEnemyChildAnimState\(EtgMultiplayerPlugin host\).*?enemyChildAnimQueued = 0;.*?ReplicaClearCandidates\(\);.*?ReplicaEnemyChildAnimPending\.Clear\(\);.*?ReplicaEnemyChildAnimScratch\.Clear\(\);.*?ReplicaEnemyChildAnimLogAt\.Clear\(\);.*?enemyChildAnimPendingTimer = 0f;', 'Session reset must clear pending, batch counters, candidates, and scratch state.')
)) {
    Require ($source -match $case[0]) $case[1]
}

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
$compilation = [Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create('ReplicaPlaybackCompileCheck', $trees, $references, $opts)
$errors = @($compilation.GetDiagnostics() | Where-Object Severity -eq 'Error')

if ($errors.Count -gt 0 -and $IsolateConcurrentNetworking) {
    $receivePath = Join-Path $root 'src/Networking/EtgMultiplayerModReceivePump.cs'
    $transportPath = Join-Path $root 'src/Networking/EtgMultiplayerChallengeRoomTransport.cs'
    $isolated = @($receivePath, $transportPath)
    # This opt-in mode only isolates diagnostics belonging to the concurrent
    # receive-pump refactor. It never suppresses diagnostics from this ticket.
    $unexpected = @($errors | Where-Object {
        $_.Location.SourceTree.FilePath -notin $isolated -or
        $_.Id -notin @('CS0246','CS0539','CS0535','CS0103')
    })
    if ($unexpected.Count -eq 0) {
        Write-Host 'Full worktree compile blocked by concurrent networking edits; repeating with those two files at HEAD in memory only.'
        foreach ($other in $isolated) {
            $relative = $other.Substring($root.Length + 1).Replace('\','/')
            $original = @(& git -C $root show "HEAD:$relative") -join [Environment]::NewLine
            if ($LASTEXITCODE -ne 0 -or -not $original) { throw "Could not read baseline $relative." }
            $oldTree = $compilation.SyntaxTrees | Where-Object FilePath -eq $other | Select-Object -First 1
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
Write-Host 'PASS: playback extraction, shadow fallback, loop section, pending order, stale rejection, session reset, and in-memory C# 5 product compile.'

