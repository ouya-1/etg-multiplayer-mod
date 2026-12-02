function Get-FixtureInnerTypeOverloads($Root) {
    if ($Root -is [string]) {
        foreach ($assembly in 'Microsoft.CodeAnalysis', 'Microsoft.CodeAnalysis.CSharp') {
            Add-Type -Path (Join-Path $PSHOME "$assembly.dll")
        }
        $Root = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($Root).GetRoot()
    }
    $nodes = @($Root.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and
        $_.Parent -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and
        $_.Parent.Identifier.ValueText -ceq 'EtgMultiplayerPlugin' -and $_.Identifier.ValueText -ceq 'InnerTypeOf'
    })
    $signatures = @($nodes | ForEach-Object { ($_.ParameterList.Parameters | ForEach-Object { $_.Type.ToString() }) -join ',' })
    if (@($signatures | Where-Object { $_ -ceq 'byte[]' }).Count -ne 1 -or $nodes.Count -gt 2 -or
        @($signatures | Where-Object { $_ -cnotin 'byte[]', 'byte[],int,int' }).Count) {
        throw "Unexpected InnerTypeOf overloads ($($nodes.Count))"
    }
    $nodes
}

function Get-ReflectionWorldProjection([hashtable]$Roots) {
    $members = [ordered]@{
        'EtgMultiplayerWorld.cs' = @('WrapWithScope', 'WrapWorldPacket', 'TrySendWorldPacketToPeer', 'HandleWorldEnvelope')
        'EtgMultiplayerMod.cs' = @('TrySendTo', 'InnerTypeOf', 'ChannelIdOf')
    }
    $rangeFile = 'EtgMultiplayerPacketValidation.cs'
    if ($Roots.ContainsKey($rangeFile)) {
        $members['EtgMultiplayerWorld.cs'] += @('TryReadWorldPayload', 'TryPrepareWorldEnvelope', 'DispatchWorldEnvelope')
        $members[$rangeFile] = @('CopyPacket', 'TryValidatePacketRange')
    }
    foreach ($file in $members.Keys) {
        $methods = @($Roots[$file].DescendantNodes() | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and
            $_.Parent.Identifier.ValueText -ceq 'EtgMultiplayerPlugin'
        })
        $names = $members[$file]
        if ($file -eq 'EtgMultiplayerMod.cs' -and ($methods | Where-Object { $_.Identifier.ValueText -ceq 'RejectSendTo' })) {
            $names += @('RejectSendTo', 'CompleteSendTo')
        }
        foreach ($name in $names) {
            if ($name -eq 'InnerTypeOf') {
                $nodes = @(Get-FixtureInnerTypeOverloads $Roots[$file])
            } else {
                $nodes = @($methods | Where-Object { $_.Identifier.ValueText -ceq $name })
                if ($nodes.Count -ne 1) { throw "Expected one member: $file $name ($($nodes.Count))" }
            }
            foreach ($node in $nodes) { [pscustomobject]@{File=$file; Node=$node} }
        }
    }
}

function Get-ReflectionPacketShapeProjection($Root, $WorldRoot) {
    $section = @($Root.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.SwitchSectionSyntax] -and
        @($_.Labels | Where-Object { $_.ToString() -ceq 'case ProjectileReflectionTransportWire.Message:' }).Count -eq 1 -and
        $_.Parent.Parent.Parent.Identifier.ValueText -ceq 'TryValidatePacketShape'
    })
    if ($section.Count -ne 1 -or $section[0].ToString() -notmatch 'ProjectileReflectionTransportWire\.Validate\(data, offset, length\)') {
        throw 'Expected the actual ranged reflection packet validation case.'
    }
    $registration = @($WorldRoot.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.BinaryExpressionSyntax] -and
        $_.ToString() -ceq 'type == ProjectileReflectionTransportWire.Message' -and
        ($_.Ancestors() | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'IsWorldPayload'
        })
    })
    if ($registration.Count -ne 1) { throw 'Expected the actual reflection world payload registration.' }
    return @"
        private static bool IsWorldPayload(byte type) { return $($registration[0].ToString()); }

        private static bool TryValidatePacketShape(byte[] data, int offset, int length, byte opcode, out bool valid)
        {
            switch (opcode)
            {
                $($section[0].ToString())
                default: throw new InvalidOperationException("Non-reflection packet shape is outside this fixture.");
            }
        }
"@
}
