#requires -Version 7.0
param([string]$SourceFile)
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
if (!$SourceFile) { $SourceFile = Join-Path $root 'src/Gameplay/ItemsAndOther/UI/EtgMultiplayerConsumablesHud.cs' }
if (![IO.File]::Exists($SourceFile)) { throw "Missing source: $SourceFile" }

. (Join-Path $root 'tools/test_input_index.ps1')
$index = New-TestInputIndex -SourceFiles $SourceFile
$method = @($index.Compilation.SyntaxTrees[0].GetRoot().DescendantNodes() | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and
    $_.Identifier.ValueText -ceq 'ConsumablesHudShouldShow'
} | ForEach-Object ToString)
if ($method.Count -ne 1) { throw 'Expected one ConsumablesHudShouldShow method' }

$fixture = @"
using System;

public sealed class HealthHaver { }
public sealed class PlayerController {
    public HealthHaver healthHaver;
}
public sealed class Dungeon { }
public sealed class GameManager {
    public enum LevelOverrideState { NONE, FOYER, OTHER }
    public static bool HasInstance;
    public static GameManager Instance;
    public Dungeon Dungeon;
    public bool IsLoadingLevel;
    public bool IsFoyer;
    public LevelOverrideState CurrentLevelOverrideState;
    public PlayerController PrimaryPlayer;
}

namespace EtgMultiplayer {
    public partial class EtgMultiplayerPlugin {
        public bool sessionStarted;
        $method

        private static void Expect(string label, bool expected, bool actual) {
            if (expected != actual) throw new Exception(label + " expected=" + expected + " actual=" + actual);
        }

        public static int Main(string[] args) {
            try {
                GameManager manager = new GameManager {
                    Dungeon = new Dungeon(),
                    PrimaryPlayer = new PlayerController { healthHaver = new HealthHaver() },
                    CurrentLevelOverrideState = GameManager.LevelOverrideState.OTHER
                };
                GameManager.Instance = manager;
                GameManager.HasInstance = true;
                EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
                Expect("session gate", false, plugin.ConsumablesHudShouldShow());
                plugin.sessionStarted = true;
                Expect("active run", true, plugin.ConsumablesHudShouldShow());
                manager.IsLoadingLevel = true;
                Expect("loading", false, plugin.ConsumablesHudShouldShow());
                manager.IsLoadingLevel = false;
                manager.IsFoyer = true;
                Expect("foyer flag", false, plugin.ConsumablesHudShouldShow());
                manager.IsFoyer = false;
                manager.CurrentLevelOverrideState = GameManager.LevelOverrideState.FOYER;
                Expect("foyer override", false, plugin.ConsumablesHudShouldShow());
                manager.CurrentLevelOverrideState = GameManager.LevelOverrideState.OTHER;
                manager.PrimaryPlayer.healthHaver = null;
                Expect("missing health", false, plugin.ConsumablesHudShouldShow());
                Console.WriteLine("PASS consumables HUD session scope");
                return 0;
            } catch (Exception error) {
                Console.Error.WriteLine(error.Message);
                return 1;
            }
        }
    }
}
"@

$framework = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319'
$scratch = [IO.Directory]::CreateTempSubdirectory('consumables-hud-scope-').FullName
$source = Join-Path $scratch 'Fixture.cs'
$exe = Join-Path $scratch 'Fixture.exe'
try {
    [IO.File]::WriteAllText($source, $fixture)
    & (Join-Path $framework 'csc.exe') /nologo /langversion:5 "/out:$exe" $source
    if ($LASTEXITCODE) { throw 'Fixture compilation failed' }
    & $exe
    if ($LASTEXITCODE) { throw 'Consumables HUD session-scope regression failed' }
} finally {
    if (Test-Path -LiteralPath $source) { [IO.File]::Delete($source) }
    if (Test-Path -LiteralPath $exe) { [IO.File]::Delete($exe) }
    if (Test-Path -LiteralPath $scratch) { [IO.Directory]::Delete($scratch, $false) }
}
