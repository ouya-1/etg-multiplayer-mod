#requires -Version 7.0
param([string]$SourceRoot = (Split-Path -Parent $PSScriptRoot))
$ErrorActionPreference = 'Stop'
Add-Type -Path "$PSHOME/Microsoft.CodeAnalysis.dll"
Add-Type -Path "$PSHOME/Microsoft.CodeAnalysis.CSharp.dll"
$src = [IO.File]::ReadAllText((Join-Path $SourceRoot 'src/EtgMultiplayerMod.cs'))
$root = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($src).GetRoot()
$dispatcher = $root.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'HandleWorldPacket' }
$branch = @($dispatcher.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and $_.Condition.ToString() -ceq 'type == MsgEnemyRemove' })
if ($branch.Count -ne 1) { throw 'Expected one enemy-removal dispatch branch.' }
$test = @'
using System;
using System.Text;
public class RemoveArrivalChecks {
    bool IsClient = true;
    int enemyRemoveArrivals, consumeCalls, records, callsAtLog, logCount;
    string lastLine;
    void LogBoth(string line) { callsAtLog=consumeCalls; lastLine=line; logCount++; }
    void HandleEnemyRemove(byte[] data) { consumeCalls++; records+=data[6]; }
    void Dispatch(byte[] data) /*BRANCH*/
    static byte[] Packet(params int[] ids) {
        var p=new byte[8+ids.Length*3]; p[4]=0x11; p[6]=(byte)ids.Length;
        for(int i=0;i<ids.Length;i++) { p[8+3*i]=(byte)ids[i]; p[9+3*i]=(byte)(ids[i]>>8); }
        return p;
    }
    static void Check(bool ok,string label) { if(!ok) throw new Exception(label); }
    public static void Run() {
        var p=new RemoveArrivalChecks();
        p.Dispatch(Packet()); p.Dispatch(Packet(16,17,19));
        Check(p.enemyRemoveArrivals==2 && p.logCount==0 && p.consumeCalls==2 && p.records==3,"quiet batches consume and count");
        p.Dispatch(Packet(16,20,17,20,500));
        Check(p.lastLine=="enemy removal arrival #3 ids=16,20,17,20,500" && p.callsAtLog==2 && p.records==8,"mixed IDs preserve order, text and dispatch order");
        p.Dispatch(Packet(0,1,2,3,4,5,6,7,8,9,10,19,255));
        Check(p.logCount==1 && p.consumeCalls==4 && p.records==21,"13th ID cannot trigger but is consumed");
        p.Dispatch(Packet(0,1,2,3,4,5,6,7,8,9,10,256,65535));
        Check(p.lastLine=="enemy removal arrival #5 ids=0,1,2,3,4,5,6,7,8,9,10,256" && p.records==34,"12th ID triggers exact prefix");
        p.enemyRemoveArrivals=399; p.Dispatch(Packet(20)); p.Dispatch(Packet(25,26));
        Check(p.enemyRemoveArrivals==400 && p.lastLine=="enemy removal arrival #400 ids=20" && p.logCount==3 && p.consumeCalls==7 && p.records==37,"400th logs; 401st still consumes");
        p=new RemoveArrivalChecks { IsClient=false }; p.Dispatch(Packet(20));
        Check(p.consumeCalls==0 && p.logCount==0 && p.enemyRemoveArrivals==0,"not a client");
        var quiet=Packet(16,17); p=new RemoveArrivalChecks();
        for(int i=0;i<400;i++) p.Dispatch(quiet);
        p=new RemoveArrivalChecks(); long before=GC.GetAllocatedBytesForCurrentThread();
        for(int i=0;i<400;i++) p.Dispatch(quiet);
        long bytes=GC.GetAllocatedBytesForCurrentThread()-before;
        Console.WriteLine("quiet batches=400 records="+p.records+" bytes="+bytes);
        Check(p.enemyRemoveArrivals==400 && p.consumeCalls==400 && p.records==800 && p.logCount==0 && bytes==0,"quiet live diagnostic budget allocates no strings");
    }
}
'@
Add-Type -TypeDefinition ($test.Replace('/*BRANCH*/', $branch[0].Statement.ToString()))
[RemoveArrivalChecks]::Run()
'ENEMY_REMOVE_ARRIVAL_LOG PASS (dispatch branch only; consumer stub)'
