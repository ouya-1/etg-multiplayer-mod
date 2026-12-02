param(
    [string]$Dll = '',
    [switch]$ExpectLegacyRejection
)
$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
$game = Split-Path -Parent $project
if (-not $Dll) { $Dll = Join-Path $project 'build\EtgMultiplayerMod.dll' }
if (-not ('EtgmIngressAssemblyResolver' -as [type])) {
    # Assembly resolution must not reenter PowerShell's own resource loader.
    Add-Type -TypeDefinition @'
using System;
using System.IO;
using System.Reflection;
public static class EtgmIngressAssemblyResolver
{
    public static string[] Directories;
    [ThreadStatic] private static bool resolving;
    public static Assembly Resolve(object sender, ResolveEventArgs args)
    {
        if (resolving) return null;
        string name = new AssemblyName(args.Name).Name;
        if (name.EndsWith(".resources", StringComparison.OrdinalIgnoreCase)) return null;
        resolving = true;
        try
        {
            foreach (string directory in Directories)
            {
                string path = Path.Combine(directory, name + ".dll");
                if (File.Exists(path)) return Assembly.LoadFrom(path);
            }
            return null;
        }
        finally { resolving = false; }
    }
}
'@
}
[EtgmIngressAssemblyResolver]::Directories = @(
    (Join-Path $game 'EtG_Data\Managed'), (Join-Path $game 'BepInEx\core'))
$resolve = [ResolveEventHandler][EtgmIngressAssemblyResolver]::Resolve
[AppDomain]::CurrentDomain.add_AssemblyResolve($resolve)
try {
    $assembly = [Reflection.Assembly]::LoadFrom((Resolve-Path -LiteralPath $Dll).Path)
    $plugin = $assembly.GetType('EtgMultiplayer.EtgMultiplayerPlugin', $true)
    $wire = $assembly.GetType('EtgMultiplayer.WireProtocol', $true)
    $codec = $assembly.GetType('EtgMultiplayer.EnvelopeCodec', $true)
    $flags = [Reflection.BindingFlags]'Static,NonPublic'
    $revision = [byte]$wire.GetField('Revision').GetRawConstantValue()
    $magic = [uint32]$wire.GetField('Magic').GetRawConstantValue()
    $scope = [byte]$wire.GetField('ScopeFloor').GetRawConstantValue()
    $complete = $plugin.GetMethod('IsCompletePacket', $flags, $null, [type[]]@([byte[]]), $null)
    $world = $plugin.GetMethod('IsWorldPayload', $flags)
    $checks = 0
    function Check([bool]$ok, [string]$label) {
        if (-not $ok) { throw "FAIL $label" }
        $script:checks++
        Write-Output "PASS $label"
    }
    function New-Chunk([int]$total, [int]$offset) {
        $count = [Math]::Min(1100, $total - $offset)
        $p = New-Object byte[] (56 + $count)
        [BitConverter]::GetBytes($magic).CopyTo($p, 0)
        $p[4] = 0xAE
        $p[7] = $revision
        [BitConverter]::GetBytes([int]1).CopyTo($p, 8)
        [BitConverter]::GetBytes([uint32]42).CopyTo($p, 12)
        [BitConverter]::GetBytes($total).CopyTo($p, 16)
        [BitConverter]::GetBytes($offset).CopyTo($p, 20)
        return ,$p
    }
    function Accepted([byte[]]$p) { return [bool]$complete.Invoke($null, (, $p)) }
    $packet = New-Chunk 2201 0
    $envelope = $codec.GetMethod('Write').Invoke($null,
        @([byte[]]$packet, $scope, [uint16]1, [uint32]42, [Guid]::NewGuid(), [uint32]1))
    if ($ExpectLegacyRejection) {
        Check (-not [bool]$world.Invoke($null, @([byte]0xAE))) 'legacy missing world whitelist reproduced'
        Check (-not (Accepted $packet)) 'legacy rejects valid inner chunk'
        Check (-not (Accepted $envelope)) 'legacy rejects valid enveloped chunk'
    } else {
        Check ([bool]$world.Invoke($null, @([byte]0xAE))) 'world whitelist admits generation snapshot'
        Check (Accepted $packet) 'full inner chunk accepted'
        Check (Accepted $envelope) 'real world envelope accepted'
        Check (Accepted (New-Chunk 2201 1100)) 'middle chunk accepted'
        Check (Accepted (New-Chunk 2201 2200)) 'short final chunk accepted'
        Check (-not (Accepted ([byte[]]$packet[0..($packet.Length - 2)]))) 'truncated chunk rejected'
        Check (-not (Accepted ([byte[]]($packet + [byte]0)))) 'trailing bytes rejected'
        foreach ($edit in @(@(4, 0), @(5, 1), @(6, 1), @(7, 0))) {
            $bad = [byte[]]$packet.Clone()
            $bad[$edit[0]] = [byte]$edit[1]
            Check (-not (Accepted $bad)) "invalid header offset $($edit[0]) rejected"
        }
        foreach ($edit in @(@(8, 0), @(12, 0), @(16, 0), @(16, 1048577), @(20, -1), @(20, 1), @(20, 2201))) {
            $bad = [byte[]]$packet.Clone()
            [BitConverter]::GetBytes([int]$edit[1]).CopyTo($bad, $edit[0])
            Check (-not (Accepted $bad)) "invalid int offset $($edit[0]) value $($edit[1]) rejected"
        }
    }
    Write-Output "GENAUTH-INGRESS checks=$checks sha256=$((Get-FileHash -LiteralPath $Dll).Hash)"
} finally {
    [AppDomain]::CurrentDomain.remove_AssemblyResolve($resolve)
}
