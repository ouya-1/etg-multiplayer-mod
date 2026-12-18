$ErrorActionPreference = 'Stop'
Set-Location -LiteralPath ([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../../..')))
foreach ($name in 'Microsoft.CodeAnalysis', 'Microsoft.CodeAnalysis.CSharp') {
    Add-Type -Path (Join-Path $PSHOME "$name.dll")
}
$rsp = Get-Content -LiteralPath 'build/product-compile.rsp'
$references = [System.Collections.Generic.List[Microsoft.CodeAnalysis.MetadataReference]]::new()
$trees = [System.Collections.Generic.List[Microsoft.CodeAnalysis.SyntaxTree]]::new()
$parse = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::new([Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
$owned = @('src/Session/EtgMultiplayerLobbyPanel.cs', 'src/Gameplay/ItemsAndOther/UI/EtgMultiplayerMenu.cs')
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
$compilation = [Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create('SteamBoardGate', $trees, $references, $options)
$errors = @($compilation.GetDiagnostics() | Where-Object Severity -eq 'Error')
if ($errors.Count) { throw ($errors -join [Environment]::NewLine) }

$exit = Get-Content -Raw -LiteralPath 'src/Session/EtgMultiplayerLobbyPanel.cs'
$hostSource = Get-Content -Raw -LiteralPath 'src/Gameplay/ItemsAndOther/UI/EtgMultiplayerMenu.cs'
if ($exit -match 'partial\s+class\s+EtgMultiplayerPlugin' -or $exit -notmatch 'internal sealed class LobbyBoardPresentation') { throw 'The board service is not standalone.' }
if ($exit -notmatch 'steamBoardCache\.TryBeginBuild\(boardPort\.networkMenu\)' -or $hostSource -notmatch 'steamBoardCache\.ClearForRebuild\(\)') { throw 'The board no longer uses the original build and invalidation paths.' }
if ($hostSource -notmatch 'return owner\.TryCommitHostLobbyDifficulty\(nextRules, persistPreference\);') { throw 'Apply no longer routes through the host authority check.' }
$authoritySource = Get-Content -Raw -LiteralPath 'src/Gameplay/ItemsAndOther/Traversal/EtgMultiplayerFoyerLobby.cs'
if ($authoritySource -notmatch 'TryCommitHostLobbyDifficulty\(RunDifficultyRules nextRules, bool persistPreference\)\s*\{\s*if\s*\(!CanLocalHostEditLobbyDifficulty\(\)\)\s*return false;') {
    throw 'Production commit no longer rejects guests before writing.'
}
$root = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($exit, $parse).GetRoot()
$methods = @('OpenRuleDialog', 'CloseRuleDialog', 'RefreshGuestDraft', 'ApplyRuleDraft')
$projected = [System.Collections.Generic.List[string]]::new()
foreach ($name in $methods) {
    $declarations = @($root.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $_.Identifier.ValueText -ceq $name
    })
    if ($declarations.Count -ne 1) { throw "Missing board method: $name" }
    $projected.Add($declarations[0].ToFullString())
}
$testOpen = @'
using System;
namespace EtgMultiplayer {
    internal sealed class SteamLobbySession { internal const int Capacity = 4; }
    internal class dfPanel { internal bool IsVisible; internal void BringToFront() {} }
    internal sealed class dfLabel { internal bool IsVisible; }
    internal sealed class dfTextureSprite { internal bool IsVisible; }
    internal sealed class dfButton {
        internal int FocusCount;
        internal void Focus() { FocusCount++; }
    }
    internal static class dfGUIManager {
        internal static int Pushes, Pops;
        internal static dfPanel Modal;
        internal static void PushModal(dfPanel panel) {
            if (Modal != null) throw new InvalidOperationException("Duplicate modal.");
            Pushes++; Modal = panel;
        }
        internal static dfPanel GetModalControl() { return Modal; }
        internal static void PopModal() { Pops++; Modal = null; }
    }
    internal enum DifficultyPresetId { Normal, Hard, Custom }
    internal struct RunDifficultyRules {
        internal int Marker;
        internal DifficultyPresetId ClassifyPreset() { return Marker == 0 ? DifficultyPresetId.Normal : DifficultyPresetId.Custom; }
        internal RunDifficultyRules NormalizedForLobby() { return this; }
    }
    internal sealed class PanelState {
        internal RunDifficultyRules ruleDraft, Authoritative;
        internal DifficultyPresetId ruleTemplate;
        internal int rulePage, Writes, Layouts;
        internal bool CanEdit;
        internal readonly dfPanel ruleDialog = new dfPanel();
        internal readonly dfButton ruleCustom = new dfButton();
        internal readonly dfButton[] ruleTabs = new dfButton[] { new dfButton() };
    }
    internal struct LobbyBoardPort {
        internal readonly PanelState lobbyPanelState;
        internal LobbyBoardPort(PanelState state) { lobbyPanelState = state; }
        internal RunDifficultyRules GetAuthoritativeLobbyDifficultyRules() { return lobbyPanelState.Authoritative; }
        internal void LayoutMenuPresentation() { lobbyPanelState.Layouts++; }
        internal bool TryCommitHostLobbyDifficulty(RunDifficultyRules rules, bool persistPreference) {
            if (!lobbyPanelState.CanEdit) return false;
            if (!persistPreference) throw new Exception("Apply lost preference persistence.");
            lobbyPanelState.Writes++;
            lobbyPanelState.Authoritative = rules;
            return true;
        }
    }
    internal sealed class LobbyBoardPresentation {
'@
$testClose = @'
    }
    public static class LobbyBoardGate {
        private static void Check(bool ok, string reason) { if (!ok) throw new Exception(reason); }
        public static void Run() {
            var cache = new SteamBoardControlCacheCore();
            Check(!cache.TryBeginBuild(null), "Null menu started a build.");
            var menu = new dfPanel();
            Check(cache.TryBeginBuild(menu) && !cache.TryBeginBuild(menu), "Reentrant build discarded the cache guard.");
            cache.AllocateSlots();
            var stale = new dfLabel(); stale.IsVisible = true;
            cache.InstallName(0, stale);
            cache.HideSlotLabelsAndIcons();
            Check(!stale.IsVisible, "Stale slot stayed visible.");
            cache.ClearForRebuild();
            Check(!cache.HasSlots && cache.Notice == null && cache.TryBeginBuild(new dfPanel()), "Replacement menu reused stale controls.");
            cache.AllocateSlots();
            Check(cache.NameAt(0) == null && cache.SlotCount == 4, "Replacement menu inherited old slots.");

            var service = new LobbyBoardPresentation();
            var state = new PanelState();
            var port = new LobbyBoardPort(state);
            state.CanEdit = true;
            state.Authoritative = new RunDifficultyRules { Marker = 9 };
            for (int i = 0; i < 2; ++i) {
                state.rulePage = 2;
                service.OpenRuleDialog(port);
                Check(state.ruleDialog.IsVisible && state.rulePage == 0 && state.ruleDraft.Marker == 9, "Dialog did not restart from authoritative state.");
                state.ruleDraft = new RunDifficultyRules { Marker = 10 };
                service.CloseRuleDialog(port, true);
                Check(!state.ruleDialog.IsVisible && state.ruleDraft.Marker == 0 && state.Authoritative.Marker == 9, "Cancel persisted the draft.");
            }
            Check(dfGUIManager.Modal == null && dfGUIManager.Pushes == 2 && dfGUIManager.Pops == 2 &&
                state.ruleCustom.FocusCount == 2 && state.ruleTabs[0].FocusCount == 2, "Dialog focus or stack leaked.");
            service.OpenRuleDialog(port);
            state.ruleDraft = new RunDifficultyRules { Marker = 14 };
            service.RefreshGuestDraft(port, true);
            Check(state.ruleDraft.Marker == 14, "Authoritative refresh overwrote the host draft.");
            service.ApplyRuleDraft(port);
            Check(state.Writes == 1 && state.Authoritative.Marker == 14 && !state.ruleDialog.IsVisible, "Host apply did not commit and close.");

            var guest = new PanelState();
            var guestPort = new LobbyBoardPort(guest);
            service.OpenRuleDialog(guestPort);
            guest.Authoritative = new RunDifficultyRules { Marker = 21 };
            service.RefreshGuestDraft(guestPort, false);
            Check(guest.ruleDraft.Marker == 21 && guest.Writes == 0, "Guest did not read the updated rule.");
            guest.ruleDraft = new RunDifficultyRules { Marker = 31 };
            service.ApplyRuleDraft(guestPort);
            Check(guest.Writes == 0 && guest.Authoritative.Marker == 21 && guest.ruleDialog.IsVisible, "Guest committed a rule or closed despite rejection.");
            service.CloseRuleDialog(guestPort, false);
        }
    }
}
'@
$cacheSource = Get-Content -Raw -LiteralPath 'src/Session/EtgMultiplayerSteamBoardControlCacheCore.cs'
$harness = $testOpen + [Environment]::NewLine + ($projected -join [Environment]::NewLine) + [Environment]::NewLine + $testClose + [Environment]::NewLine + $cacheSource
$types = @(Add-Type -TypeDefinition $harness -CompilerOptions '/langversion:5' -PassThru)
($types | Where-Object FullName -eq 'EtgMultiplayer.LobbyBoardGate').GetMethod('Run').Invoke($null, @())
Write-Output 'Lobby board C# 5 compilation and stale cache, two dialog cycles, host apply, and guest read-only tests passed.'
