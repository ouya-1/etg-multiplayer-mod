$ErrorActionPreference = 'Stop'
Set-Location -LiteralPath ([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../../..')))
foreach ($name in 'Microsoft.CodeAnalysis', 'Microsoft.CodeAnalysis.CSharp') {
    Add-Type -Path (Join-Path $PSHOME "$name.dll")
}
$rsp = Get-Content -LiteralPath 'build/product-compile.rsp'
$references = [System.Collections.Generic.List[Microsoft.CodeAnalysis.MetadataReference]]::new()
$trees = [System.Collections.Generic.List[Microsoft.CodeAnalysis.SyntaxTree]]::new()
$parse = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::new([Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
$owned = @('src/Gameplay/ItemsAndOther/UI/EtgMultiplayerScoreboard.cs', 'src/Gameplay/Combat/EtgMultiplayerDeathSummaryRegistry.cs')
$parallel = @(& git -c core.quotePath=false diff --name-only HEAD -- src | Where-Object { $_ -notin $owned })
foreach ($line in $rsp) {
    $entry = $line.Trim('"')
    if ($entry.StartsWith('-r:')) {
        $references.Add([Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($entry.Substring(3)))
    } elseif ($entry.EndsWith('.cs') -and ($entry -notlike '-*')) {
        $relative = [IO.Path]::GetRelativePath((Get-Location).Path, $entry).Replace('\','/')
        if ($relative -in $parallel) {
            $source = (& git show "HEAD:$relative") -join [Environment]::NewLine
            if ($LASTEXITCODE -ne 0) { throw "Cannot isolate parallel edits in $relative." }
        } else {
            $source = [IO.File]::ReadAllText($entry)
        }
        $trees.Add([Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($source, $parse, $entry, [Text.Encoding]::UTF8))
    }
}
if ($trees.Count -lt 2) { throw 'Missing production source list.' }
$options = [Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new([Microsoft.CodeAnalysis.OutputKind]::DynamicallyLinkedLibrary).WithAllowUnsafe($true)
$compilation = [Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create('SettlementGate', $trees, $references, $options)
$errors = @($compilation.GetDiagnostics() | Where-Object Severity -eq 'Error')
if ($errors.Count) { throw ($errors -join [Environment]::NewLine) }

$score=Get-Content -Raw -LiteralPath 'src/Gameplay/ItemsAndOther/UI/EtgMultiplayerScoreboard.cs'
if ($score -match 'partial class EtgMultiplayerPlugin' -or $score -notmatch 'internal sealed class SettlementScoreboard') { throw 'Missing standalone scoreboard.' }
$stubs=@'
namespace EtgMultiplayer {
    internal struct RunDifficultyRules { internal byte ChallengeMode { get; set; } internal bool HasFlag(byte b) { return false; }
        internal const byte FlagRainbow=1, FlagTurbo=2, FlagBlessedHint=4; }
    internal enum DifficultyPresetId {Normal,Hard,Hell,Custom}
    internal sealed class EtgMultiplayerPlugin { internal const int ScoreboardPeerLimit=3, ScoreboardRowSize=52; internal const uint ScoreboardMagic=12345; internal const byte ScoreboardProtocol=7; }
    internal sealed class TeamSettlementRenderer { internal interface IPage {} internal void DrawTeamSettlement<T>(T page) where T:IPage {} }
}
'@
$stubs=$stubs.Replace('internal struct RunDifficultyRules','public struct RunDifficultyRules')
$checks=@'
namespace EtgMultiplayer {
    public static class SettlementFixture {
        private static void Need(bool ok, string message) { if (!ok) throw new System.Exception(message); }
        public static void Run() {
            var s=new SettlementScoreboard();
            var ack=new System.Collections.Generic.HashSet<System.Guid>(); var id=System.Guid.NewGuid();
            Need(s.RememberAck(ack,id) && !s.RememberAck(ack,id) && ack.Count==1,"Duplicate ACK changed count.");
            Need(s.IncomingRevisionDelta(4,5)<0 && s.IncomingRevisionDelta(5,5)==0 && s.IncomingRevisionDelta(6,5)>0,"Correction ordering drifted.");
            Need(!s.CorrectionAdvances(true,5,5) && s.CorrectionAdvances(true,6,5) && !s.CorrectionReady(1) && s.CorrectionReady(0),"Host correction gate drifted.");
            Need(!SettlementScoreboard.HasCompleteRoster(0) && SettlementScoreboard.HasCompleteRoster(4),"Invalid roster admitted.");
            byte[] packet=new byte[] {1,2}; s.CacheFinalPacket(packet); packet[0]=9;
            var copy=s.CopyFinalPacket(); copy[0]=8; Need(s.CopyFinalPacket()[0]==1,"Final packet leaked its buffer.");
            s.BeginDisplay(); s.CommitFinalRows(); s.SelectResultPage(false);
            Need(s.NativePage && !s.CanDrawResult,"Custom page overlapped native page.");
            s.ReleaseNativePage(); s.ReleaseNativePage(); Need(!s.NativePage && !s.CanDrawResult,"Native release reopened custom page.");
            s.SelectResultPage(true); Need(s.CanDrawResult,"Selected custom page not visible.");
            s.BeginNextPast(); Need(!s.Pending && !s.Finalized && s.HasPacket && !s.CanDrawResult,"Next-Past reset destroyed prior bytes or left result active.");
            s.ResetClientTerminal(); s.ResetClientTerminal(); Need(!s.HasPacket && !s.CanDrawResult,"Terminal release not idempotent.");
        }
    }
}
'@
$types=@(Add-Type -TypeDefinition ($score.Replace('using UnityEngine;','')+[Environment]::NewLine+$stubs+[Environment]::NewLine+$checks) -CompilerOptions '/langversion:5' -PassThru)
($types | Where-Object FullName -eq 'EtgMultiplayer.SettlementFixture').GetMethod('Run').Invoke($null,@())
'Settlement C# 5 compilation and ACK, correction, roster, packet and result lifecycle tests passed.'
