import argparse
import os
from pathlib import Path
import re
import subprocess
import tempfile


CSC = Path(r"C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe")
FRAMEWORK = Path(r"C:\Windows\Microsoft.NET\Framework64\v4.0.30319")
EXPECTED_CHECKS = 10


def member(source, signature):
    start = source.index(signature)
    line_start = source.rfind("\n", 0, start) + 1
    brace = source.index("{", start + len(signature))
    depth = 0
    quote = None
    escaped = False
    index = brace
    while index < len(source):
        char = source[index]
        if quote:
            if escaped:
                escaped = False
            elif char == "\\":
                escaped = True
            elif char == quote:
                quote = None
        elif char in ('"', "'"):
            quote = char
        elif char == "{":
            depth += 1
        elif char == "}":
            depth -= 1
            if depth == 0:
                return source[line_start:index + 1]
        index += 1
    raise ValueError("Unclosed C# member: " + signature)


def reparse_point(path):
    if os.path.islink(path):
        return True
    attributes = getattr(os.lstat(path), "st_file_attributes", 0)
    return bool(attributes & 0x400)


def output_root(value):
    raw = Path(value).expanduser()
    if not raw.is_absolute():
        raise ValueError("Output must be absolute")
    temp_root = Path(tempfile.gettempdir()).resolve(strict=True)
    parent = raw.parent.resolve(strict=True)
    if parent != temp_root and temp_root not in parent.parents:
        raise ValueError("Output must be under TEMP")
    result = parent / raw.name
    result.mkdir(exist_ok=False)
    if reparse_point(result):
        raise ValueError("Output root is a reparse point")
    return result.resolve(strict=True)


def harness(scope, collector, cell, room_prefix):
    return r'''using System;
using System.Collections.Generic;
using Dungeonator;
using UnityEngine;

namespace UnityEngine
{
    public struct Vector2
    {
        public float x, y;
        public Vector2(float positionX, float positionY)
        { x = positionX; y = positionY; }
        public static Vector2 operator +(Vector2 a, Vector2 b)
        { return new Vector2(a.x + b.x, a.y + b.y); }
    }

    public struct Rect { }
}

namespace Dungeonator
{
    public struct IntVector2
    {
        public int x, y;
        public IntVector2(int positionX, int positionY)
        { x = positionX; y = positionY; }
    }

    public enum CellTypes { FLOOR = 1 }
    public delegate bool CellValidator(IntVector2 cell);

    public sealed class RoomHandler
    {
        public IntVector2[] Candidates = new IntVector2[0];
        public IntVector2? GetRandomAvailableCell(IntVector2? footprint, CellTypes? types,
            bool canPassOccupied, CellValidator validator)
        {
            IntVector2? result = null;
            bool runNative = EtgMultiplayer.EtgMultiplayerPlugin.EnemyTeleportRoomPrefix(
                this, footprint, types, canPassOccupied, ref validator, ref result);
            if (!runNative) return result;
            foreach (IntVector2 cell in Candidates)
                if (validator == null || validator(cell)) return cell;
            return null;
        }
    }
}

public sealed class PixelCollider
{
    public float UnitWidth;
    public Vector2 UnitDimensions, UnitBottomLeft, UnitTopRight;
}

public sealed class SpeculativeRigidbody
{
    public PixelCollider HitboxPixelCollider;
}

public sealed class HealthHaver
{
    public bool IsAlive = true;
}

public sealed class PlayerController
{
    public SpeculativeRigidbody specRigidbody;
    public HealthHaver healthHaver;
    public RoomHandler CurrentRoom;
    public bool IsGhost;
}

public sealed class AIActor
{
    public IntVector2 Clearance;
    public SpeculativeRigidbody specRigidbody;
    public PlayerController PlayerTarget;
}

public sealed class TeleportBehavior
{
    public float MinDistanceFromPlayer = 4f;
    public float MaxDistanceFromPlayer = -1f;
}

public sealed class GameManager
{
    public enum GameType { SINGLE_PLAYER, COOP_2_PLAYER }
    public static GameManager Instance = new GameManager();
    public GameType CurrentGameType;
    public PlayerController[] AllPlayers = new PlayerController[0];
    public PlayerController OtherPlayer;
    public PlayerController GetOtherPlayer(PlayerController player)
    {
        if (AllPlayers.Length == 0) return null;
        return player == AllPlayers[0] ? OtherPlayer : AllPlayers[0];
    }
}

public static class BraveMathCollege
{
    public static float AABBDistanceSquared(Vector2 minA, Vector2 maxA, Vector2 minB, Vector2 maxB)
    {
        float distanceX = Math.Max(0f, Math.Max(minA.x - maxB.x, minB.x - maxA.x));
        float distanceY = Math.Max(0f, Math.Max(minA.y - maxB.y, minB.y - maxA.y));
        return distanceX * distanceX + distanceY * distanceY;
    }
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed class Peer { public RoomHandler room; }
        private readonly Dictionary<int, Peer> remotePlayers = new Dictionary<int, Peer>();
        private readonly Dictionary<int, SpeculativeRigidbody> remoteTargetBodies =
            new Dictionary<int, SpeculativeRigidbody>();
        private static EnemyViewportScope enemyViewportScope;

        private RoomHandler ResolveRemoteRoom(Peer peer) { return peer.room; }
''' + scope + "\n" + collector + "\n" + cell + "\n" + room_prefix + r'''
        private static int checks, failures;

        private static void Check(bool condition, string name)
        {
            checks++;
            if (!condition) failures++;
            Console.WriteLine((condition ? "PASS " : "FAIL ") + name);
        }

        private static SpeculativeRigidbody Body(float positionX, float positionY, float width, float height)
        {
            return new SpeculativeRigidbody { HitboxPixelCollider = new PixelCollider {
                UnitWidth = width, UnitDimensions = new Vector2(width, height),
                UnitBottomLeft = new Vector2(positionX, positionY),
                UnitTopRight = new Vector2(positionX + width, positionY + height)
            }};
        }

        public static int Main()
        {
            var actor = new AIActor { Clearance = new IntVector2(1, 1),
                specRigidbody = Body(0f, 0f, 1f, 1f) };
            RoomHandler targetRoom = new RoomHandler(), otherRoom = new RoomHandler();
            PlayerController host = new PlayerController { specRigidbody = Body(1.5f, 0f, 1f, 1f),
                healthHaver = new HealthHaver(), CurrentRoom = targetRoom };
            SpeculativeRigidbody selectedRemote = Body(20f, 0f, 1f, 1f);
            SpeculativeRigidbody additionalRemote = Body(5f, 0f, 1f, 1f);
            SpeculativeRigidbody otherRoomRemote = Body(1f, 0f, 1f, 1f);
            var plugin = new EtgMultiplayerPlugin();
            plugin.remotePlayers.Add(1, new Peer { room = targetRoom });
            plugin.remotePlayers.Add(2, new Peer { room = targetRoom });
            plugin.remotePlayers.Add(3, new Peer { room = otherRoom });
            plugin.remoteTargetBodies.Add(1, selectedRemote);
            plugin.remoteTargetBodies.Add(2, additionalRemote);
            plugin.remoteTargetBodies.Add(3, otherRoomRemote);
            GameManager.Instance.AllPlayers = new[] { host };
            actor.PlayerTarget = host;
            List<SpeculativeRigidbody> targets = plugin.RemoteTeleportAdditionalPlayers(
                actor, selectedRemote, targetRoom);
            Check(targets != null && targets.Count == 2 && targets.Contains(host.specRigidbody)
                    && targets.Contains(additionalRemote) && !targets.Contains(selectedRemote)
                    && !targets.Contains(otherRoomRemote),
                "collector-keeps-unselected-same-room-local-and-remote-only");

            var scope = new EnemyViewportScope { teleportActor = actor,
                additionalTargets = targets,
                minimumDistanceSquared = 16f };
            Check(!RemoteTeleportCellPasses(scope, new IntVector2(0, 0)),
                "unselected-player-inside-minimum-is-rejected");

            scope.additionalTargets = new List<SpeculativeRigidbody> { Body(5f, 0f, 1f, 1f) };
            Check(RemoteTeleportCellPasses(scope, new IntVector2(0, 0)),
                "exact-minimum-distance-remains-legal");

            scope.additionalTargets.Add(Body(1f, 0f, 1f, 1f));
            Check(!RemoteTeleportCellPasses(scope, new IntVector2(0, 0)),
                "every-additional-player-is-checked");

            scope.additionalTargets = new List<SpeculativeRigidbody> { Body(5f, 0f, 1f, 1f) };
            scope.minimumDistanceSquared = 0f;
            scope.maximumDistanceSquared = 9f;
            Check(!RemoteTeleportCellPasses(scope, new IntVector2(0, 0)),
                "positive-maximum-distance-is-enforced");

            scope.maximumDistanceSquared = 0f;
            Check(RemoteTeleportCellPasses(scope, new IntVector2(0, 0)),
                "disabled-maximum-distance-keeps-native-unbounded-range");

            scope.additionalTargets = null;
            Check(RemoteTeleportCellPasses(scope, new IntVector2(0, 0)),
                "single-player-with-no-additional-target-is-unchanged");

            PlayerController coopOther = new PlayerController { specRigidbody = Body(8f, 0f, 1f, 1f),
                healthHaver = new HealthHaver(), CurrentRoom = targetRoom };
            GameManager.Instance.CurrentGameType = GameManager.GameType.COOP_2_PLAYER;
            GameManager.Instance.AllPlayers = new[] { host, coopOther };
            GameManager.Instance.OtherPlayer = coopOther;
            targets = plugin.RemoteTeleportAdditionalPlayers(actor, selectedRemote, targetRoom);
            Check(targets != null && targets.Count == 2 && targets.Contains(host.specRigidbody)
                    && targets.Contains(additionalRemote) && !targets.Contains(coopOther.specRigidbody),
                "collector-leaves-native-coop-secondary-to-original-validator");

            scope.additionalTargets = new List<SpeculativeRigidbody> { Body(1f, 0f, 1f, 1f) };
            scope.minimumDistanceSquared = 16f;
            scope.maximumDistanceSquared = 0f;
            enemyViewportScope = scope;
            var room = new RoomHandler { Candidates = new[] {
                new IntVector2(0, 0), new IntVector2(6, 0), new IntVector2(8, 0) } };
            CellValidator nativeValidator = delegate(IntVector2 cell) { return cell.x != 6; };
            IntVector2? selectedCell = room.GetRandomAvailableCell(null, null, false, nativeValidator);
            Check(selectedCell.HasValue && selectedCell.Value.x == 8,
                "native-cell-validator-and-remote-player-distance-are-both-applied");

            RoomHandler sourceRoom = new RoomHandler { Candidates = new[] { new IntVector2(80, 0) } };
            RoomHandler destinationRoom = new RoomHandler { Candidates = new[] {
                new IntVector2(0, 0), new IntVector2(6, 0), new IntVector2(8, 0) } };
            scope.destination = destinationRoom;
            enemyViewportScope = scope;
            CellValidator crossRoomValidator = delegate(IntVector2 cell) { return cell.x != 6; };
            selectedCell = sourceRoom.GetRandomAvailableCell(null, null, false, crossRoomValidator);
            Check(selectedCell.HasValue && selectedCell.Value.x == 8,
                "cross-room-redirect-applies-combined-validator-once");

            Console.WriteLine("SUMMARY checks=" + checks + " failures=" + failures
                + " nativeExecuted=false usedWindow=false scope=CLR_ENEMY_TELEPORT_CELL_MODEL");
            return failures == 0 ? 0 : 1;
        }
    }
}
'''


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--output-directory", required=True)
    args = parser.parse_args()

    repo = Path(__file__).resolve().parents[1]
    source = (repo / "src" / "EtgMultiplayerEnemyViews.cs").read_text(encoding="utf-8-sig")
    scope = member(source, "private sealed class EnemyViewportScope")
    collector = member(source, "private List<SpeculativeRigidbody> RemoteTeleportAdditionalPlayers(")
    cell = member(source, "private static bool RemoteTeleportCellPasses(")
    prefix = member(source, "public static void EnemyViewportPrefix(")
    room_prefix = member(source, "public static bool EnemyTeleportRoomPrefix(")
    if "RemoteTeleportAdditionalPlayers(actor, target, candidateRoom)" not in prefix:
        raise ValueError("Teleport scope does not collect additional players")
    if ("RoomHandler candidateRoom = actor.ParentRoom;" not in prefix
            or "GameManager.Instance.BestActivePlayer.CurrentRoom" not in prefix):
        raise ValueError("Candidate room does not match native teleport selection")
    if "GameManager.Instance.AllPlayers" not in collector or "player.CurrentRoom != room" not in collector:
        raise ValueError("Local targets are not restricted to the candidate room")
    if ("remoteTargetBodies" not in collector or "ResolveRemoteRoom(peer) != room" not in collector
            or "player == nativeOther" not in collector):
        raise ValueError("Remote targets are not restricted to the candidate room")
    if "nativeValidator(cell)" not in room_prefix or "RemoteTeleportCellPasses(scope, cell)" not in room_prefix:
        raise ValueError("Native and remote teleport cell validators are not composed")
    if "ref CellValidator __3" not in room_prefix:
        raise ValueError("Harmony does not receive the validator argument by reference")

    output = output_root(args.output_directory)
    source_path = output / "TeleportRadiusTests.cs"
    executable = output / "TeleportRadiusTests.exe"
    log = output / "compile.log"
    source_path.write_text(harness(scope, collector, cell, room_prefix), encoding="utf-8", newline="\n")
    command = [str(CSC), "/nologo", "/noconfig", "/nostdlib+", "/langversion:5",
        "/platform:x64", "/target:exe", "/out:" + str(executable),
        "/reference:" + str(FRAMEWORK / "mscorlib.dll"),
        "/reference:" + str(FRAMEWORK / "System.dll"),
        "/reference:" + str(FRAMEWORK / "System.Core.dll"),
        str(source_path)]
    compiled = subprocess.run(command, cwd=str(output), stdout=subprocess.PIPE,
        stderr=subprocess.PIPE, timeout=120, check=False)
    log.write_bytes(compiled.stdout + compiled.stderr)
    if compiled.returncode != 0:
        raise RuntimeError("compile failed: " + str(log))
    executed = subprocess.run([str(executable)], cwd=str(output), stdout=subprocess.PIPE,
        stderr=subprocess.PIPE, timeout=60, check=False)
    text = (executed.stdout + executed.stderr).decode("utf-8-sig", errors="replace")
    text = text.replace("\r\n", "\n").replace("\r", "\n")
    cases = re.findall(r"^(PASS|FAIL) ([A-Za-z0-9_.-]+)$", text, re.MULTILINE)
    summary = re.search(r"^SUMMARY checks=(\d+) failures=(\d+) nativeExecuted=false usedWindow=false "
        r"scope=CLR_ENEMY_TELEPORT_CELL_MODEL$", text, re.MULTILINE)
    print(text, end="")
    if (executed.returncode != 0 or len(cases) != EXPECTED_CHECKS or summary is None
            or int(summary.group(1)) != EXPECTED_CHECKS or int(summary.group(2)) != 0):
        raise RuntimeError("unexpected teleport radius test result: " + str(output))


if __name__ == "__main__":
    main()
