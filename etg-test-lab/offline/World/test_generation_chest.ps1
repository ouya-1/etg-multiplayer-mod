#requires -Version 7.2
$ErrorActionPreference = 'Stop'
$repo = Join-Path $PSScriptRoot '../../..'
. (Join-Path $repo 'tools/test_input_index.ps1')
$index = New-TestInputIndex -SourceDirectory (Join-Path $repo 'src')
$types = @'
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Dungeonator;
public struct IntVector2 {
    public int x, y;
    public static IntVector2 operator +(IntVector2 a, IntVector2 b) {
        return new IntVector2 { x = a.x + b.x, y = a.y + b.y };
    }
}
namespace Dungeonator {
    public class RoomHandler { public RoomHandler area { get { return this; } } public IntVector2 basePosition; }
}
class PickupObject { public enum ItemQuality { D = 1, C, B, A, S } }
'@
$syntax = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($types, $index.Compilation.SyntaxTrees[0].Options)
$index.Compilation = $index.Compilation.AddSyntaxTrees([Microsoft.CodeAnalysis.SyntaxTree[]]@($syntax))
$methods = foreach ($name in 'GenerationChestChoice','ApplyGenerationChestQuality',
    'EncodeGenAuthoritySnapshot','DecodeGenAuthoritySnapshot') {
    (Get-TestMember -Index $index -TypeName 'EtgMultiplayer.EtgMultiplayerPlugin' -Kind Method -Name $name).Source
}
Add-Type -CompilerOptions '/langversion:5' -TypeDefinition @"
$types
public class EtgMultiplayerPlugin {
    static EtgMultiplayerPlugin Instance = new EtgMultiplayerPlugin();
    static bool genDiagOpen = true;
    bool IsClient, generationAssemblyOpen = true;
    static Dictionary<string,string> genDiagSeen = new Dictionary<string,string>();
    Dictionary<string,string> received = new Dictionary<string,string>();
    bool GenAuthorityTryOverride(string key, out string value) { return received.TryGetValue(key, out value); }
    $($methods -join [Environment]::NewLine)

    static void Place(RoomHandler room, int x, PickupObject.ItemQuality rolled, int synergy,
        PickupObject.ItemQuality expected, int expectedSynergy) {
        IntVector2 at = new IntVector2 { x = x, y = 8 };
        PickupObject.ItemQuality? quality = rolled;
        ApplyGenerationChestQuality(ref quality, at, room);
        int result = GenerationChestChoice(synergy, at, room, true);
        if (quality != expected || result != expectedSynergy) throw new Exception("Wrong chest at " + x);
    }
    public static void Run() {
        var room = new RoomHandler { basePosition = new IntVector2 { x = 90, y = 30 } };
        const PickupObject.ItemQuality green = PickupObject.ItemQuality.B, red = PickupObject.ItemQuality.A;
        Place(room, 4, green, 0, green, 0);
        Place(room, 5, red, 1, red, 1);
        string snapshot = EncodeGenAuthoritySnapshot(genDiagSeen);
        genDiagSeen.Clear();
        Instance = new EtgMultiplayerPlugin { IsClient = true };
        DecodeGenAuthoritySnapshot(snapshot, Instance.received);
        Place(room, 5, green, 0, red, 1);
        Place(room, 4, red, 1, green, 0);
        Place(room, 4, green, 1, green, 0);
        Place(new RoomHandler(), 4, red, 1, red, 1);
        Instance.generationAssemblyOpen = false;
        Place(room, 4, red, 1, red, 1);
    }
}
"@
[EtgMultiplayerPlugin]::Run()
'PASS generated chest choices across snapshot, reversed order, replay, missing cell and closed assembly'
