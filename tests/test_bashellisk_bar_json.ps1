#Requires -Version 7.0
# 编译真实血条 DTO 和 JSON 写出方法，验证嵌套对象、数组与字符串转义。
param([string]$Root = (Split-Path -Parent $PSScriptRoot), [Parameter(Mandatory)][string]$Out)
$ErrorActionPreference = 'Stop'
$null = New-Item -ItemType Directory -Path $Out
$driver = Join-Path $Root 'tests\fixtures\boss-presentation-ammoconda-room\RealPlayBossPresentationBashellisk.cs'
$text = [IO.File]::ReadAllText($driver)
$types = [regex]::Match($text, '(?ms)^    \[Serializable\]\s+public sealed class BashelliskBarSegmentRow.*?(?=^    // Member reader)').Value
$writer = [regex]::Match($text, '(?ms)^    private static string BashelliskBarJson\(object value\).*?(?=^    private void SampleBashelliskBossBar)').Value
$main = @'
    public static void Main()
    {
        Console.OutputEncoding = new System.Text.UTF8Encoding(false);
        BashelliskBarSnapshot sample = new BashelliskBarSnapshot();
        sample.role = "A";
        Console.WriteLine(BashelliskBarJson(sample));
        sample.sample = 7;
        sample.tc = -1;
        sample.wireId = "0";
        sample.actorStatus = "bound";
        sample.actorReason = "中文\"\\\n\r\t\u0001";
        sample.selectedBar.spriteName = "boss_bar";
        sample.selectedBar.colorRgba = "1,0.5,0,1";
        sample.controllers = new BashelliskBarControllerRow[] {
            new BashelliskBarControllerRow { slot = "bossController", instance = "-1" },
            new BashelliskBarControllerRow { slot = "bossController2", instance = "7" }
        };
        sample.wireFrame.status = "observed";
        sample.wireFrame.frameKey = "0";
        sample.wireFrame.frameId = "0";
        Console.WriteLine(BashelliskBarJson(sample));
    }
}
'@
$source = Join-Path $Out 'ActualBarJson.cs'
$exe = Join-Path $Out 'ActualBarJson.exe'
$header = "using System;`nusing System.Collections;`nusing System.Globalization;`nusing System.Reflection;`nusing System.Text;`npublic sealed partial class RealPlayProbe {`n"
[IO.File]::WriteAllText($source, $header + $types + $writer + $main, [Text.UTF8Encoding]::new($false))
$csc = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
& $csc -nologo -noconfig -codepage:65001 -langversion:5 "-out:$exe" $source
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
$rows = @(& $exe)
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
$default = $rows[0] | ConvertFrom-Json
$observed = $rows[1] | ConvertFrom-Json
$checks = @(
    ($null -ne $default.selectedBar)
    ($default.PSObject.Properties.Name -contains 'controllers')
    ($null -ne $default.wireFrame)
    ($default.selectedBar.status -eq 'missing')
    (@($default.controllers).Count -eq 0)
    ($observed.sample -eq 7)
    ($observed.tc -eq -1)
    ($observed.wireId -ceq '0')
    ($observed.actorReason -ceq ("中文`"\`n`r`t" + [char]1))
    ($observed.selectedBar.spriteName -ceq 'boss_bar')
    ($observed.selectedBar.colorRgba -ceq '1,0.5,0,1')
    (@($observed.controllers).Count -eq 2)
    ($observed.controllers[0].instance -ceq '-1')
    ($observed.wireFrame.frameKey -ceq '0')
    ($observed.wireFrame.frameId -ceq '0')
)
[IO.File]::WriteAllLines((Join-Path $Out 'actual-json-lines.txt'), $rows, [Text.UTF8Encoding]::new($false))
$failed = @($checks | Where-Object { -not $_ }).Count
Write-Output "BAR_JSON checks=$($checks.Count) failures=$failed"
if ($failed) { exit 1 }
exit 0
