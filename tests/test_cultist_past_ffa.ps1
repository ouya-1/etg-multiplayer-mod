$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path -Parent $PSScriptRoot
$csc = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$tempDir = Join-Path $env:TEMP ('etg_cultist_past_ffa_' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Force -Path $tempDir | Out-Null
try {
    $exe = Join-Path $tempDir 'CultistPastFfaTests.exe'
    $stub = Join-Path $tempDir 'WireProtocolStub.cs'
    Set-Content -Path $stub -Encoding UTF8 -Value @'
using System;
namespace EtgMultiplayer
{
    public static class WireProtocol
    {
        public const uint Magic = 0x4D475445;
        public const byte Revision = 255;
    }
    public struct PacketSlice
    {
        private readonly byte[] data;
        public PacketSlice(byte[] data) { this.data = data; }
        public int Length { get { return data == null ? 0 : data.Length; } }
        public byte this[int index] { get { return data[index]; } }
        public ushort ReadUInt16(int offset) { return BitConverter.ToUInt16(data, offset); }
        public uint ReadUInt32(int offset) { return BitConverter.ToUInt32(data, offset); }
        public int ReadInt32(int offset) { return BitConverter.ToInt32(data, offset); }
        public float ReadSingle(int offset) { return BitConverter.ToSingle(data, offset); }
    }
}
'@
    & $csc /nologo /target:exe /out:$exe `
        $stub `
        (Join-Path $repoRoot 'src\EtgMultiplayerCoopPastDuelRules.cs') `
        (Join-Path $repoRoot 'src\EtgMultiplayerCoopPastDuelWire.cs') `
        (Join-Path $repoRoot 'tests\CultistPastFfaTests.cs')
    if ($LASTEXITCODE -ne 0) { throw "Compilation failed (exit $LASTEXITCODE)" }
    & $exe $repoRoot
    if ($LASTEXITCODE -ne 0) { throw "Tests failed (exit $LASTEXITCODE)" }
} finally {
    if (Test-Path $tempDir) { Remove-Item -Recurse -Force $tempDir -ErrorAction SilentlyContinue }
}
