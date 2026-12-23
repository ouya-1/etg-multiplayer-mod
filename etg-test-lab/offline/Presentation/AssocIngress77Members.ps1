# Add the actual 77 admission overloads and validation/pool lifecycle, plus real clocks.
foreach ($name in @('HandlePlayerShots','ValidatePlayerShotFrames')) {
    $nodes = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($pshots).GetRoot().DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $_.Identifier.ValueText -ceq $name }
    if (@($nodes).Count -ne 2) { throw "Expected both product $name overloads" }
    $members += @($nodes | ForEach-Object { $_.ToString() })
}
$members += Get-Members 'EtgMultiplayerPlayerShots.cs' @('PlayerShotRecordSize','AcquireTeammateShot','HideTeammateShot','ReclaimTeammateShot','playerShotSourceOffset')
$clockFile = Join-Path $out 'EtgMultiplayerProjectileMotion.cs'
[IO.File]::WriteAllText($clockFile,(Get-SourceText 'EtgMultiplayerProjectileMotion.cs'))
$wholeFiles += $clockFile
function Add-AssocIngress77Types([string]$types) {
    $types.Replace('private struct ProjectileMotionHistory { public void Add(float x,float y,float z,float t,uint seq,float vx,float vy){} }','').Replace('private struct SourceSampleClock {public void Reset(){}}','')
}
