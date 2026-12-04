function Get-ReflectionWorldMembers([string]$Source) {
    $text = [IO.File]::ReadAllText((Join-Path $Source 'EtgMultiplayerProjectiles.cs'))
    $root = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($text).GetRoot()
    $type = @($root.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'EtgMultiplayerPlugin' })[0]
    $names = @('RemoteProjectileCollision','RemoteProjectileExplosion','scratchSingleHostProjectile',
        'projectileChunks','packedProjectileChunks','projectileRemovePacket','projectileImpactPacket','projectileExplosionPacket',
        'ProjectileChunkScratch','BroadcastProjectilePacket','RentHostNetworkProjectile','ReturnHostNetworkProjectile','RecycleHostProjectileStates',
        'MaxPooledNetworkProjectiles','hostProjectileStatePool','retiredHostProjectileStates','hostProjectileRetirementFrame',
        'HostProjectileDensityMidThreshold','HostProjectileDensityHighThreshold','HostProjectileBaseMinInterval',
        'HostProjectileMidDensityInterval','HostProjectileHighDensityInterval','HostProjectileMinCorrectionInterval',
        'HostProjectileNeedsSend','MarkHostProjectileSent','HostProjectileKeepaliveSeconds','HostProjectileDriftUnits',
        'PendingProjectileExpirySeconds','RemoteProjectileExpirySeconds','RemoteProjectileExtrapolationLimit',
        'RentClientNetworkProjectile','ReturnClientNetworkProjectile','clientProjectileStatePool','ResetFloorProjectileList')
    foreach ($name in $names) {
        $nodes = @($type.Members | Where-Object {
            $_.Identifier.ValueText -ceq $name -or
            ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and $_.Declaration.Variables.Identifier.ValueText -ccontains $name)
        })
        if ($nodes.Count -ne 1) { throw "Missing reflection world dependency $name" }
        $nodes[0].ToFullString()
    }
    $shadowText = [IO.File]::ReadAllText((Join-Path $Source 'EtgMultiplayerShadowPlayer.cs'))
    $shadowRoot = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($shadowText).GetRoot()
    foreach ($name in @('SyncShadowBodyPosition', 'IsShadowPlayer', 'ShadowProjectileOwnerSet')) {
        $nodes = @($shadowRoot.DescendantNodes() | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $_.Identifier.ValueText -ceq $name
        })
        if ($nodes.Count -ne 1) { throw "Missing reflection shadow dependency $name" }
        $nodes[0].ToFullString()
    }
}
