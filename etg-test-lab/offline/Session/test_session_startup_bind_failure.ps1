#requires -Version 7.3
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
$libs = @('Microsoft.CodeAnalysis','Microsoft.CodeAnalysis.CSharp') | ForEach-Object { Join-Path $PSHOME "$_.dll" }
foreach ($lib in $libs) { Add-Type -Path $lib }

$options = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::new(
    [Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
function Read-Method([string]$path, [string]$name) {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText(
        [IO.File]::ReadAllText($path), $options)
    @($tree.GetRoot().DescendantNodes() |
        Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and
            $_.Identifier.ValueText -ceq $name }) | Select-Object -First 1
}

$heartbeatPath = Join-Path $root 'src/Session/EtgMultiplayerModNetworkHeartbeat.cs'
$corePath = Join-Path $root 'src/Session/EtgMultiplayerSessionAuthorityCore.cs'
$teamPath = Join-Path $root 'src/Gameplay/ItemsAndOther/Coop/EtgMultiplayerTeamEntry.cs'
$start = Read-Method $heartbeatPath 'StartListen'
$open = Read-Method $teamPath 'Open'
if (!$start -or !$open) { throw 'startup bind production methods were not found' }

$leave = @($start.DescendantNodes() | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.InvocationExpressionSyntax] -and
    $_.Expression.ToString() -ceq 'sessionAuthority.LeaveSessionFlags'
})
if ($leave.Count -ne 1) {
    throw 'UDP bind failure must clear the startup host role through SessionAuthorityCore'
}

$setIdle = @($start.DescendantNodes() | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.InvocationExpressionSyntax] -and
    $_.Expression.ToString() -ceq 'connectionState.SetLinkWithError'
})
if ($setIdle.Count -ne 1 -or $leave[0].SpanStart -gt $setIdle[0].SpanStart) {
    throw 'startup host role must clear before the failed listener reports Idle'
}

$core = [IO.File]::ReadAllText($corePath)
$openBody = $open.Body.ToString()
$fixture = @"
using System;
$core
namespace EtgMultiplayer
{
    public sealed class StartupRoom
    {
        internal bool InMainMenu = false, Started = false, HasSteamLobby = false, Hosting = false, IsClient = false, Joined = false;
        internal int Slot = 0;
    }

    public static class StartupBindFailureProbe
    {
        public static bool Open(StartupRoom room) $openBody

        public static string Run()
        {
            var authority = new SessionAuthorityCore();
            authority.EnableAutoHost();
            var before = new StartupRoom { InMainMenu = true, Hosting = authority.Hosting };
            bool menuWasOpen = Open(before);

            authority.LeaveSessionFlags();
            var after = new StartupRoom { InMainMenu = true, Hosting = authority.Hosting };
            bool menuIsOpen = Open(after);
            if (!menuWasOpen || menuIsOpen || authority.Hosting) throw new Exception("bind failure state");
            return "beforeOpen=" + menuWasOpen + " afterOpen=" + menuIsOpen + " hosting=" + authority.Hosting;
        }
    }
}
"@
Add-Type -ReferencedAssemblies @('System.Runtime') -CompilerOptions '/langversion:5','/nowarn:0649' -TypeDefinition $fixture
$result = [EtgMultiplayer.StartupBindFailureProbe]::Run()
"PASS startup bind failure: $result"
