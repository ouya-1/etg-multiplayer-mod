#requires -Version 7.0
# C2: test the live footer and reload admission paths without compiling the game.
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
. (Join-Path $root 'tools/test_input_index.ps1')
$index = New-TestInputIndex -SourceDirectory (Join-Path $root 'src')
$owner = 'EtgMultiplayer.EtgMultiplayerPlugin'
$rules = (Get-TestMember -Index $index -Id 'T:EtgMultiplayer.WeaponRefactorRules').Source
$wire = New-TestProjection -Index $index -MemberIds 'F:EtgMultiplayer.WireProtocol.Revision','F:EtgMultiplayer.WireProtocol.BasePacketSize'
$identityRevision = (Get-TestMember -Index $index -Id 'F:EtgMultiplayer.ParticipantIdentityFlow.ProtocolRevision').Source
$live = New-TestProjection -Index $index -MemberIds @(
    "F:$owner.PacketSize", "F:$owner.ProtocolRevision",
    "F:$owner.WeaponFooterOffset", "F:$owner.WeaponFooterSize",
    "F:$owner.WeaponSecondaryBlockSize", "F:$owner.WeaponSecondaryOffset",
    "M:$owner.WeaponFooterValid(System.Byte[])",
    "M:$owner.ReloadSceneEventFresh(System.Nullable{System.UInt32}@,System.UInt32)"
)

$fixture = @'
using System;
namespace EtgMultiplayer
{
    /* RULES */
    internal static class WireProtocol { /* WIRE FIELDS */ }
    internal static class ParticipantIdentityFlow { /* IDENTITY REVISION */ }

    public sealed class C2WeaponFixture
    {
        /* LIVE */
        // Only the observation counter is a stand-in; admission and state transitions are live.
        private struct WeaponCounters { internal long reloadSceneDedup; }
        private WeaponCounters weaponsState;
        private int checks;

        private void Check(bool condition, string label)
        {
            if (!condition) throw new InvalidOperationException(label);
            ++checks;
        }

        public void Run()
        {
            const int offset = 32, size = 42;
            const byte rev = 255;
            Check(WeaponFooterOffset == offset && WeaponFooterSize == size &&
                WeaponSecondaryOffset == 56 && ProtocolRevision == rev, "weapon footer wire ABI");
            byte[] exact = new byte[offset + size];
            Check(!WeaponFooterValid(exact), "wrong revision");
            exact[offset] = rev;
            Check(WeaponFooterValid(exact), "exact footer");
            byte[] cut = new byte[offset + size - 1];
            cut[offset] = rev;
            Check(!WeaponFooterValid(cut), "truncated footer");
            Check(!WeaponFooterValid(new byte[0]), "empty");
            byte[] tail = new byte[offset + size + 30];
            tail[offset] = rev;
            Check(WeaponFooterValid(tail), "append-only tail");
            Check(!WeaponRefactorRules.FooterMatches(tail, offset + 1, size, rev), "pinned revision offset");

            uint? last = null;
            Check(ReloadSceneEventFresh(ref last, 0u) && last == 0u, "first zero");
            Check(!ReloadSceneEventFresh(ref last, 0u) && last == 0u, "same sample");
            Check(ReloadSceneEventFresh(ref last, uint.MaxValue) && last == uint.MaxValue, "distinct");
            Check(ReloadSceneEventFresh(ref last, 0u) && last == 0u, "wrap");
            last = 9u;
            Check(ReloadSceneEventFresh(ref last, 4u) && last == 4u, "not a freshness window");
            Check(!ReloadSceneEventFresh(ref last, 4u) && last == 4u, "duplicate after reordering");
            Check(weaponsState.reloadSceneDedup == 2, "count only duplicate reloads");
            Console.WriteLine("Track C2 PASS: checks={0} failures=0 C#5 in-memory", checks);
        }
    }
}
'@
$code = $fixture.Replace('/* RULES */', $rules).Replace('/* WIRE FIELDS */', $wire.Code).Replace('/* IDENTITY REVISION */', $identityRevision).Replace('/* LIVE */', $live.Code)
Add-Type -TypeDefinition $code -CompilerOptions $live.CompilerOptions
[EtgMultiplayer.C2WeaponFixture]::new().Run()
