#requires -Version 7.2
[CmdletBinding()]
param(
    [switch]$ExpectRed,
    [string]$SourceFile = ''
)

$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
. (Join-Path $root 'tools/test_input_index.ps1')

$sourcePath = if ($SourceFile) {
    [IO.Path]::GetFullPath($SourceFile)
} else {
    Join-Path $root 'src/Gameplay/ItemsAndOther/Coop/EtgMultiplayerGhostExploration.cs'
}
$sourceText = [IO.File]::ReadAllText($sourcePath, [Text.Encoding]::UTF8)
$index = New-TestInputIndex -VirtualSource @(@{ Path = 'EtgMultiplayerGhostExploration.cs'; Text = $sourceText })
$rootNode = @($index.Compilation.SyntaxTrees)[0].GetRoot()
$anchor = @($rootNode.DescendantNodes() | Where-Object {
    $_.GetType().Name -eq 'ClassDeclarationSyntax' -and $_.Identifier.ValueText -ceq 'GhostExplorationAnchorCore'
})
$allowed = @($rootNode.DescendantNodes() | Where-Object {
    $_.GetType().Name -eq 'MethodDeclarationSyntax' -and $_.Identifier.ValueText -ceq 'GhostRoomAllowed'
})
$secret = @($rootNode.DescendantNodes() | Where-Object {
    $_.GetType().Name -eq 'MethodDeclarationSyntax' -and $_.Identifier.ValueText -ceq 'IsPermanentSecretRoom'
})
if ($anchor.Count -ne 1 -or $allowed.Count -ne 1 -or $secret.Count -ne 1) {
    throw 'Ghost exploration production members were not found exactly once.'
}

# This fixture supplies only the Unity/game boundaries. The three product members
# are inserted verbatim, so the cases exercise the current production logic.
$compilerSource = @"
using System;
using System.Collections.Generic;
using Dungeonator;

public struct IntVector2 { }
public delegate void MovementRestrictorDelegate(SpeculativeRigidbody body, IntVector2 previousOffset,
    IntVector2 pixelOffset, ref bool validLocation);
public class SpeculativeRigidbody
{
    public MovementRestrictorDelegate MovementRestrictor;
}
public class PlayerController
{
    public SpeculativeRigidbody specRigidbody = new SpeculativeRigidbody();
}
namespace Dungeonator
{
    public class PrototypeDungeonRoom
    {
        public enum RoomCategory { NORMAL, SECRET }
    }
    public class RoomArea
    {
        public PrototypeDungeonRoom.RoomCategory PrototypeRoomCategory;
    }
    public class RoomHandler
    {
        public bool WasEverSecretRoom;
        public RoomArea area = new RoomArea();
    }
}
namespace EtgMultiplayer
{
    public class DownAnchor
    {
        public RoomHandler Room;
        public RoomHandler GetAbsoluteRoom() { return Room; }
    }

    public class EtgMultiplayerPlugin
    {
        private readonly HashSet<RoomHandler> ghostExploredRooms = new HashSet<RoomHandler>();
        private readonly GhostExplorationAnchorCore ghostExplorationAnchor = new GhostExplorationAnchorCore();
        public DownAnchor localDownAnchor = new DownAnchor();

        private static void Check(bool condition, string label)
        {
            if (!condition) throw new Exception(label);
        }

        public void RestrictGhostMovement(SpeculativeRigidbody body, IntVector2 previousOffset,
            IntVector2 pixelOffset, ref bool validLocation) { }

        public void ApplyDowningForTest(RoomHandler room)
        {
            localDownAnchor.Room = room;
            ghostExplorationAnchor.ApplyDowning(this, new PlayerController());
        }

        public bool HasDepartureRoomForTest() { return ghostExplorationAnchor.HasDepartureRoom; }
        public bool GhostRoomAllowedForTest(RoomHandler room) { return GhostRoomAllowed(room); }
        public void ExploreForTest(RoomHandler room) { ghostExploredRooms.Add(room); }

        $($secret[0].ToString())
        $($allowed[0].ToString())
        $($anchor[0].ToString())

        public static int Run()
        {
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
            RoomHandler ordinaryDeathRoom = new RoomHandler();
            plugin.ApplyDowningForTest(ordinaryDeathRoom);
            Check(plugin.HasDepartureRoomForTest(), "ordinary death room was discarded as departure room");
            Check(plugin.GhostRoomAllowedForTest(ordinaryDeathRoom), "ordinary death room is not ghost-movement allowed");

            RoomHandler unexploredOrdinaryRoom = new RoomHandler();
            Check(!plugin.GhostRoomAllowedForTest(unexploredOrdinaryRoom), "unexplored ordinary room became allowed");

            RoomHandler exploredOrdinaryRoom = new RoomHandler();
            plugin.ExploreForTest(exploredOrdinaryRoom);
            Check(plugin.GhostRoomAllowedForTest(exploredOrdinaryRoom), "explored ordinary room is not allowed");

            RoomHandler secretDeathRoom = new RoomHandler();
            secretDeathRoom.WasEverSecretRoom = true;
            plugin.ApplyDowningForTest(secretDeathRoom);
            Check(plugin.GhostRoomAllowedForTest(secretDeathRoom), "secret departure room lost its allowance");

            RoomHandler otherSecretRoom = new RoomHandler();
            otherSecretRoom.area.PrototypeRoomCategory = PrototypeDungeonRoom.RoomCategory.SECRET;
            Check(!plugin.GhostRoomAllowedForTest(otherSecretRoom), "unexplored secret room became allowed");
            return 5;
        }
    }
}
"@

if ($ExpectRed) {
    try {
        Add-Type -TypeDefinition $compilerSource -CompilerOptions '/langversion:5' -ErrorAction Stop
        [void][EtgMultiplayer.EtgMultiplayerPlugin]::Run()
        throw 'The old ghost-room baseline unexpectedly passed.'
    } catch {
        if ($_.Exception.Message -notmatch 'ordinary death room') { throw }
        Write-Output 'PASS old baseline reproduces ordinary death-room ghost movement failure'
        return
    }
}

Add-Type -TypeDefinition $compilerSource -CompilerOptions '/langversion:5' -ErrorAction Stop
$checks = [EtgMultiplayer.EtgMultiplayerPlugin]::Run()
Write-Output ("PASS ghost room movement regression: {0} C#5 checks" -f $checks)
