#requires -Version 7.0
[CmdletBinding()] param([ValidateNotNullOrEmpty()][string]$CoreDir)
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
$core = [IO.File]::ReadAllText((Join-Path $root 'src/Gameplay/Combat/EtgMultiplayerEnemyFormPendingCore.cs'))
$core = $core -replace '^using System.Collections.Generic;\r?\n', ''
$replicaLifecycle = [IO.File]::ReadAllText((Join-Path $root 'src/Gameplay/Combat/EtgMultiplayerEnemyReplicaLifecycle.cs'))
$enemyLifecycle = [IO.File]::ReadAllText((Join-Path $root 'src/Gameplay/Combat/EtgMultiplayerModEnemyLifecycle.cs'))
foreach ($needle in @(
    'public readonly EnemyFormPendingCore Pending = new EnemyFormPendingCore();',
    'if (!enemyFormState.Pending.Put(record, Time.unscaledTime)) enemyFormState.Unknown++;',
    'private void ApplyPendingEnemyForm(int id)',
    'enemyFormState.Pending.Expire(Time.unscaledTime);',
    'enemyFormState.Pending.Clear();')) {
    if (-not $replicaLifecycle.Contains($needle)) { throw "Missing form pending wiring: $needle" }
}
if (-not $enemyLifecycle.Contains('ApplyPendingEnemyForm(id);')) { throw 'Missing enemy spawn form replay' }
$fixture = @'
using System;
using System.Collections.Generic;

namespace EtgMultiplayer
{
    public static class EnemyFormWire
    {
        public struct Record
        {
            public ushort id;
            public byte adapter;
            public byte state;
            public byte flags;
            public byte seq;
            public byte shadowAlpha;
        }
    }

    public static class Entry
    {
        private static void Require(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException(message);
        }

        public static int Main()
        {
            EnemyFormPendingCore pending = new EnemyFormPendingCore();
            EnemyFormWire.Record first = new EnemyFormWire.Record { id = 17, adapter = 1, state = 2, flags = 4, seq = 1 };
            Require(pending.Put(first, 10f), "first record was not queued");
            Require(pending.Count == 1, "queued record was not counted");

            EnemyFormWire.Record stale = first;
            stale.state = 0;
            Require(!pending.Put(stale, 10.1f), "stale record replaced pending state");

            EnemyFormWire.Record newer = first;
            newer.state = 1;
            newer.seq = 2;
            Require(pending.Put(newer, 10.2f), "newer record was not retained");
            EnemyFormWire.Record replay;
            Require(pending.TryTake(17, out replay), "pending record was not replayable");
            Require(replay.state == 1 && replay.seq == 2, "latest pending record was not replayed");
            Require(pending.Count == 0, "replayed record remained pending");
            Require(!pending.TryTake(17, out replay), "replayed record was delivered twice");

            EnemyFormWire.Record expiring = first;
            Require(pending.Put(expiring, 20f), "expiry record was not queued");
            Require(pending.Expire(21.9f) == 0, "live pending record expired early");
            Require(pending.Expire(22f) == 1, "expired pending record was not removed");

            Require(pending.Put(first, 30f), "clear record was not queued");
            pending.Clear();
            Require(pending.Count == 0 && !pending.TryTake(17, out replay), "clear retained pending form state");
            Console.WriteLine("PASS enemy form pending replay, sequencing, expiry and clear");
            return 0;
        }
    }
}
'@
$dir = [IO.Directory]::CreateDirectory((Join-Path ([IO.Path]::GetTempPath()) ('etgm-enemy-form-pending-' + [guid]::NewGuid().ToString('N')))).FullName
$cs = Join-Path $dir 'EnemyFormPending.cs'
$exe = Join-Path $dir 'EnemyFormPending.exe'
try {
    [IO.File]::WriteAllText($cs, $fixture + [Environment]::NewLine + $core)
    & "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /optimize+ /target:exe /langversion:5 "/out:$exe" $cs
    if ($LASTEXITCODE -ne 0) { throw "Compile exit $LASTEXITCODE" }
    & $exe
    if ($LASTEXITCODE -ne 0) { throw "Fixture exit $LASTEXITCODE" }
}
finally {
    if ([IO.File]::Exists($exe)) { [IO.File]::Delete($exe) }
    if ([IO.File]::Exists($cs)) { [IO.File]::Delete($cs) }
    if ([IO.Directory]::Exists($dir)) { [IO.Directory]::Delete($dir, $false) }
}
