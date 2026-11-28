#requires -Version 7.0
param([string]$Candidate = 'e738b457', [switch]$Controls)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll')
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')
$csc = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$fixture = Join-Path $PSScriptRoot 'CompatShotShellTests.cs'
$prior = '08b95ac0'; $firstShell = '80394c56'
$out = Join-Path ([IO.Path]::GetTempPath()) ('etgm-shot-shell-1956-' + [guid]::NewGuid().ToString('N'))
$null = New-Item -ItemType Directory -Path $out
"OFFLINE C#5; output=$out; physical transport/Unity/Hello are fixture endpoints"
$owner = (Get-Acl -LiteralPath $out).Owner
$generated = [Collections.Generic.HashSet[string]]::new()
function Set-Generated($name, $text) {
    $path = Join-Path $out $name; $null = $generated.Add($path)
    [IO.File]::WriteAllText($path, $text); return $path
}
function Get-Product($file) {
    $lines = git -C $root show "${rev}:src/EtgMultiplayer$file.cs"
    if ($LASTEXITCODE) { throw "Product file missing at ${rev}: $file" }
    return $lines -join "`n"
}
function Get-Tree($text) { [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($text).GetRoot() }
function Get-Class($tree, $class) { $tree.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq $class } }
function Get-Members($class, [string[]]$names) {
    foreach ($name in $names) {
        $member = @($class.Members | Where-Object { $_.Identifier.ValueText -ceq $name -or $_.Declaration.Variables.Identifier.ValueText -ccontains $name })
        if ($member.Count -ne 1) { throw "Missing/ambiguous member: $($class.Identifier).$name" }; $member[0].ToString()
    }
}
function New-Plugin($members) { "using System; using System.Collections.Generic; using UnityEngine; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {`n$($members -join "`n")`n} }" }
function Build-Fixture($revision, $mutation = '') {
    $rev = $revision
    $files = @(foreach ($file in 'PlayerShotProduction','PlayerShotLease','ProjectileMotion','ProjectileWire','AllocA1Pilot','Protocol','ReliableStream','CompatWireMap','CompatCatalogHello','CompatPickups') {
        Set-Generated "$file.cs" (Get-Product $file)
    })
    if ($rev -ne $prior) { $files += Set-Generated 'ShellWire.cs' (Get-Product 'CompatShotShellWire') }
    $shots = Get-Class (Get-Tree (Get-Product 'PlayerShots')) 'EtgMultiplayerPlugin'
    # Keep the whole capture/describe, sampling, encode, validate, apply and relay methods.
    # Exclude native hooks and secondary cosmetics; render allocation and casing are observed endpoints.
    $excluded = @('InstallPlayerShotHooks','PlayerShotCreated','SpawnRemoteFireCasing','RemoteCasingRoutine','RemoteCasingLog','RemoteGunClipFps','RemoteCasingWorldPosition','SpawnRemoteShellCasing','TickTeammateTrailZone','ResolveTeammateTrailZone','SpawnTeammateTrailZone','TeammateTrailZoneSkip','TeammateTrailZoneLog')
    $members = @($shots.Members | Where-Object { $excluded -cnotcontains $_.Identifier.ValueText } | ForEach-Object { $_.ToString() })
    $shadow = Get-Tree (Get-Product 'CompatShadowGuns')
    $members += Get-Members (Get-Class $shadow 'EtgMultiplayerPlugin') @('firedShotSources','RememberFiredShot','PlayerShotSourceId','ShadowDrawsPlayerShot')
    $map = Get-Class $shadow 'CompatPickupWireMap'
    $files += Set-Generated 'ShadowMap.cs' ("using System.Collections.Generic; namespace EtgMultiplayer { $($map.ToString()) }")
    $members += Get-Members (Get-Class (Get-Tree (Get-Product 'Weapons')) 'EtgMultiplayerPlugin') @('NoRemoteGun','ToWireGunId','FromWireGunId','ResolveWireGun')
    $members += Get-Members (Get-Class (Get-Tree (Get-Product 'Projectiles')) 'EtgMultiplayerPlugin') @('ProjectileMatches','replicaPresentationTime')
    $slice = New-Plugin $members
    if ($mutation -eq 'lose-charge') {
        $anchor = 'packet[o + 9] |= CompatShotShell.ChargedArt;'
        if (!$slice.Contains($anchor)) { throw 'Charge mutation not applicable' }
        $slice = $slice.Replace($anchor,'packet[o + 9] |= 0;')
    }
    $files += Set-Generated 'ShotMembers.cs' $slice
    # Reuse the pre-existing managed Unity values, fixture peers, send recorder and slot constructors.
    # Do not import its legacy name-matching stub, Main, or the historical test cases.
    $base = Get-Tree ([IO.File]::ReadAllText((Join-Path $PSScriptRoot 'PlayerShotProductionTests.cs')))
    $types = $base.Members | Where-Object { !$_.Name -or $_.Name.ToString() -ne 'EtgMultiplayer' } | ForEach-Object { $_.ToString() }
    $files += Set-Generated 'FixtureTypes.cs' ("using System; using System.Collections.Generic; using System.Runtime.CompilerServices; using UnityEngine;`n" + ($types -join "`n"))
    $ns = $base.Members | Where-Object { $_.Name -and $_.Name.ToString() -eq 'EtgMultiplayer' }
    $common = $ns.Members | Where-Object { $_.Identifier.ValueText -cne 'EtgMultiplayerPlugin' } | ForEach-Object { $_.ToString() }
    $files += Set-Generated 'FixtureTransport.cs' ("using System; using UnityEngine; namespace EtgMultiplayer { $($common -join "`n") }")
    $support = Get-Members (Get-Class $base 'EtgMultiplayerPlugin') @('NetworkProjectile','Peer','Transmission','MaxPeers','Magic','ProtocolRevision','ProjectileSnapshotInterval','Instance','peers','remotePlayers','hostProjectileIds','remoteProjectileIds','sent','IsClient','gameOverRequested','TransportReady','sessionEpoch','participantId','wireSessionId','myFloor','mySlot','manualPeer','LocalOriginBinding','LocalVitalsReady','CanCreateEnemyDummies','ClearPlayerMeshState','RetirePlayerMeshes','ChallengeFriendlyFireVisualEnded','TickChallengeFriendlyFire','ClearChallengeFriendlyFire','FindPeerBySlot','RemoteIdentityAdmitted','IsFinite','SampleArrivalTime','CreateRocketSprite','Member','Host','Client','Require','replicaJumpCap','projectileSnapshotShapeRejected')
    $files += Set-Generated 'FixturePeers.cs' (New-Plugin $support)
    $exe = Join-Path $out 'Fixture.exe'; $null = $generated.Add($exe)
    & $csc /nologo /langversion:5 /codepage:65001 /nowarn:0649,0414,0169 /target:exe "/out:$exe" @files (Join-Path $PSScriptRoot 'CompatConsumableTypes.cs') $fixture
    if ($LASTEXITCODE) { throw "COMPILE FAIL $revision $mutation (not behavior evidence)" }; "COMPILED $revision $mutation"
}
function Invoke-Cases($suite, $expected, [string]$mode = 'suite') {
    $lines = @(& (Join-Path $out 'Fixture.exe') $mode $out); $code = $LASTEXITCODE; $lines
    if ($lines -match '^ERROR ' -or !($lines -match '^PASS ') -or ($code -ne [int](@($expected).Count -gt 0))) { throw "Unexpected $suite execution (exit $code)" }
    $failed = @($lines | Where-Object { $_ -match '^FAIL ' } | ForEach-Object { $_.Substring(5) })
    if (@(Compare-Object @($expected | Sort-Object) @($failed | Sort-Object)).Count) { throw "Unexpected business failures: $suite" }
}
try {
    Build-Fixture $Candidate
    $churn = @('target-local: old target recreated','target-relay: old target recreated')
    $expected = if ($Candidate -eq $firstShell) { $churn }
    Invoke-Cases 'candidate' @($expected | Where-Object { $_ })
    if ($Controls) {
        # Save the candidate's actual old-peer datagrams, so the real baseline receiver also consumes them.
        foreach ($name in 'old-local.bin','old-relay.bin') { $null = $generated.Add((Join-Path $out $name)) }
        & (Join-Path $out 'Fixture.exe') emit $out; if ($LASTEXITCODE) { throw 'No compatible datagram from candidate' }
        Build-Fixture $prior
        Invoke-Cases 'baseline decoder' @() 'consume'
        Invoke-Cases 'baseline' @('capture-neutral: missing neutral shell','capture-body: missing neutral shell','hint-normal: wire art kind','hint-charged: wire art kind','receive: valid shell batch rejected','mixed-local: missing mixed records','mixed-relay: missing mixed records','target-local: missing neutral shell','target-relay: missing neutral shell','terminal: missing neutral shell')
        if ($Candidate -ne $firstShell) { Build-Fixture $firstShell; Invoke-Cases 'first shell' $churn }
        Build-Fixture $Candidate 'lose-charge'
        Invoke-Cases 'charge mutation' (@('hint-charged: charge art lost','mixed-local: charge art lost','mixed-relay: charge art lost') + @($expected | Where-Object { $_ }))
    }
} finally {
    $dir = Get-Item -LiteralPath $out
    for ($p=$dir; $p; $p=$p.Parent) { if ($p.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Reparse output ancestor; retaining run.' } }
    if ((Get-Acl -LiteralPath $out).Owner -cne $owner -or @(Get-Process | Where-Object { $_.Path -and $_.Path.StartsWith($out+'\',[StringComparison]::OrdinalIgnoreCase) }).Count) { throw 'Output owner or running consumer changed; retaining run.' }
    foreach ($path in $generated) { if (Test-Path -LiteralPath $path) { Remove-Item -LiteralPath $path } }
    [IO.Directory]::Delete($out)
}
