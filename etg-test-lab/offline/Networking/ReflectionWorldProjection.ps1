. (Join-Path $PSScriptRoot '../../contracts/PacketDomainProjection.ps1')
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

function Get-ReflectionPacketSourceFiles([string]$Source) {
    $names=@(Get-PacketDomainMap | Select-Object -ExpandProperty TypeName -Unique)
    foreach ($type in ($names + 'EtgMultiplayerPlugin+PacketInput')) {
        $path=Join-Path $Source ('EtgMultiplayer'+($type -split '\+')[-1]+'.cs')
        if(Test-Path -LiteralPath $path -PathType Leaf){$path}
    }
}
function Get-ReflectionIntegratedPacketProjection([hashtable]$Roots) {
    $virtual=@(foreach($name in $Roots.Keys){@{Path=$name;Text=$Roots[$name].ToFullString()}})
    $i=New-TestInputIndex -VirtualSource $virtual
    $p='EtgMultiplayer.EtgMultiplayerPlugin'
    $shape=Get-TestMember -Index $i -Id "M:$p.TryValidatePacketShape(System.Byte[],System.Int32,System.Int32,System.Byte,System.Boolean@)"
    $range=Get-TestMember -Index $i -Id "M:$p.TryValidatePacketRange(System.Byte[],System.Int32,System.Int32,System.Boolean@)"
    $queue=[Collections.Generic.Queue[object]]::new();$queue.Enqueue($shape.Node);$queue.Enqueue($range.Node)
    $seen=@{};$calls=@{};$methods=[Collections.Generic.List[string]]::new()
    $getModel=[Microsoft.CodeAnalysis.Compilation].GetMethod('GetSemanticModel',[type[]]@([Microsoft.CodeAnalysis.SyntaxTree],[bool]))
    $ct=[Threading.CancellationToken]::None
    while($queue.Count){
        $n=$queue.Dequeue();$key=$n.SyntaxTree.FilePath+':'+$n.SpanStart
        if($seen[$key]){continue};$seen[$key]=$true
        if($n.Identifier.ValueText -cne 'TryValidatePacketRange'){$methods.Add($n.ToString())}
        $model=$getModel.Invoke($i.Compilation,[object[]]@($n.SyntaxTree,$false))
        foreach($call in $n.DescendantNodes() | Where-Object {$_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.InvocationExpressionSyntax]}){
            $name=$call.Expression.ToString()
            if($name -notmatch '^(Packet(?:Session|Player|Combat|Actors|World|Economy)\.TryValidate|(?:EtgMultiplayerPlugin\.)?(?:TryValidate\w+|ValidatePacket\w*))$'){continue}
            $bound=[Microsoft.CodeAnalysis.CSharp.CSharpExtensions]::GetSymbolInfo($model,$call.Expression,$ct).Symbol
            if(!$bound){throw "Unbound reflection packet call: $name"}
            if($name -match '^(Packet\w+)\.TryValidate$'){
                if($bound.ContainingType.Name -cne $Matches[1]){throw "Unexpected domain binding: $name"}
                $calls[$Matches[1]]=$true
            } elseif($bound.ContainingType.Name -ceq 'EtgMultiplayerPlugin'){
                $decl=@($bound.DeclaringSyntaxReferences)
                if($decl.Count -ne 1){throw "Ambiguous reflection packet call: $name"}
                $queue.Enqueue($decl[0].GetSyntax($ct))
            }
        }
    }
    if($calls.Count -ne 6){throw 'Unified projection requires six real domain calls.'}
    # Preserve the actual C1 case and each domain's actual not-owned default.
    $domainCode=foreach($id in 'B01','B02','B03','B04','B05','B06'){
        $m=Get-PacketDomainValidator $i $id
        $sw=@($m.Node.Body.Statements | Where-Object {$_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.SwitchStatementSyntax] -and $_.Expression.ToString() -ceq 'opcode'})
        if($sw.Count -ne 1){throw "Missing domain switch: $id"}
        $case=@($sw[0].Sections | Where-Object {$_.Labels.ToString() -match '^case\s+(ProjectileReflectionTransportWire\.Message|0x[Cc]1|193)\s*:'})
        $other=@($sw[0].Sections | Where-Object {$_.Labels.ToString() -match '^default\s*:'})
        if($other.Count -ne 1 -or ($id -eq 'B03' -and ($case.Count -ne 1 -or $case[0].ToString() -notmatch 'ProjectileReflectionTransportWire\.Validate\(data, offset, length\)')) -or ($id -ne 'B03' -and $case.Count)){throw "C1 ownership drift: $id"}
        $switch='switch (opcode) {'+(($case+$other | ForEach-Object ToString) -join [char]10)+'}'
        "private static class $($m.Node.Parent.Identifier.ValueText) { $($m.Source.Replace($sw[0].ToString(),$switch)) }"
    }
    $s=New-TestProjection -Index $i -MemberIds @("T:$p.PacketEntry","T:$p.PacketInput","T:$p.CompletePacketScratch")
    (@($s.Code)+$methods.ToArray()+$domainCode) -join [char]10
}
function Get-ReflectionPacketShapeProjection([hashtable]$Roots) {
    $Root=$Roots['EtgMultiplayerPacketValidation.cs']
    $WorldRoot=$Roots['EtgMultiplayerWorld.cs']
    $section = @($Root.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.SwitchSectionSyntax] -and
        @($_.Labels | Where-Object { $_.ToString() -ceq 'case ProjectileReflectionTransportWire.Message:' }).Count -eq 1 -and
        $_.Parent.Parent.Parent.Identifier.ValueText -ceq 'TryValidatePacketShape'
    })
    if ($section.Count -gt 1 -or ($section.Count -eq 1 -and $section[0].ToString() -notmatch 'ProjectileReflectionTransportWire\.Validate\(data, offset, length\)')) {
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
    if ($section.Count -eq 0) {
        return ("private static bool IsWorldPayload(byte type) { return $($registration[0].ToString()); }" +
            [char]10 + (Get-ReflectionIntegratedPacketProjection $Roots))
    }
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
