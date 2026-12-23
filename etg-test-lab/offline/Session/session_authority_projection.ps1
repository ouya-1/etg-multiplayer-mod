#requires -Version 7.0
# Compile the actual authority core/aliases into each isolated fixture, not six substitute fields.
. (Join-Path $PSScriptRoot '../../../tools/test_input_index.ps1')

function Expand-SessionCleanup([string]$Product, [string]$Session) {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($Session).GetRoot()
    $route = $tree.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'SessionCleanupRoute' }
    foreach ($reason in 'Disconnect','Rebind','FloorTransition','Destroy') {
        $call = "domainRoutes.Cleanup(EtgCleanupReason.$reason);"
        if (!$Product.Contains($call)) { continue }
        $method = @($route.Members | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $_.Identifier.ValueText -ceq "On$reason" })
        if ($method.Count -ne 1) { throw "Missing cleanup action for $reason" }
        $body = $method[0].Body.ToString().Replace('owner.', 'this.')
        $Product = $Product.Replace($call, "((System.Action)delegate $body).Invoke();")
    }
    $Product
}

function Get-SessionAuthorityProjection([string]$SourceDirectory) {
    $files = @(foreach ($unit in 'Core','Access') { Join-Path $SourceDirectory "EtgMultiplayerSessionAuthority$unit.cs" })
    $owner = 'EtgMultiplayer.EtgMultiplayerPlugin'
    $aliases = 'sessionStarted','hosting','hostFloorCounter','mySlot','myFloor','sessionEpoch'
    $normal = New-TestInputIndex -SourceFiles $files
    $offline = New-TestInputIndex -SourceFiles $files -Defines ETGM_DIFFICULTY_OFFLINE_TEST
    $coreId = 'T:EtgMultiplayer.SessionAuthorityCore'
    $null = Get-TestMember -Index $offline -Id $coreId
    $null = Get-TestMember -Index $offline -Id "F:$owner.sessionAuthority"
    $null = Get-TestMember -Index $offline -Id "P:$owner.sessionEpoch"
    $offType = $offline.Compilation.GetTypeByMetadataName($owner)
    $lookup = [Microsoft.CodeAnalysis.INamespaceOrTypeSymbol].GetMethod('GetMembers', [type[]]@([string]))
    foreach ($name in $aliases) {
        if ($name -cne 'sessionEpoch' -and @($lookup.Invoke($offType, [object[]]@($name))).Count -ne 0) {
            throw "Authority alias $name escaped the production offline guard."
        }
    }
    $members = New-TestProjection -Index $normal -MemberIds @(
        "F:$owner.sessionAuthority"
        foreach ($name in $aliases) { "P:$owner.$name" }
    )
    $core = Get-TestMember -Index $normal -Id $coreId
    $seed = @'
    // Fixture-only staging, with no additional runtime storage or migration-setter calls.
    private void SeedSessionAuthority(bool? started = null, bool? host = null,
        int? hostFloor = null, byte? slot = null, int? floor = null, uint? epoch = null)
    {
        if (started.HasValue || host.HasValue)
        {
            bool running = started ?? sessionAuthority.SessionStarted;
            if (host ?? sessionAuthority.Hosting) sessionAuthority.OpenHostLobby();
            else sessionAuthority.PrepareJoin();
            if (running) sessionAuthority.PublishSessionStart();
        }
        if (hostFloor.HasValue) sessionAuthority.PublishHostFloor(hostFloor.Value);
        if (slot.HasValue) sessionAuthority.AssignSlot(slot.Value);
        if (floor.HasValue) sessionAuthority.PublishClientFloor(floor.Value);
        if (epoch.HasValue) sessionAuthority.InstallEpoch(epoch.Value);
    }
'@
    [pscustomobject]@{
        Core = 'namespace EtgMultiplayer {' + [Environment]::NewLine + $core.Node.ToString() + [Environment]::NewLine + '}'
        Members = $members.Code + [Environment]::NewLine + $seed
    }
}
