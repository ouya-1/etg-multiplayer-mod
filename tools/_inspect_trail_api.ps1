$ErrorActionPreference = "Stop"
$managed = "G:/SteamLibrary/steamapps/common/Enter the Gungeon/EtG_Data/Managed"
$dll = Join-Path $managed "UnityEngine.CoreModule.dll"
$asm = [System.Reflection.Assembly]::LoadFrom($dll)
$t = $asm.GetType("UnityEngine.TrailRenderer")
Write-Host "BaseType: $($t.BaseType.FullName)"
Write-Host "--- Properties ---"
foreach ($p in $t.GetProperties([System.Reflection.BindingFlags]::Public -bor [System.Reflection.BindingFlags]::Instance -bor [System.Reflection.BindingFlags]::DeclaredOnly)) {
    Write-Host ("  {0} {1}" -f $p.PropertyType.Name, $p.Name)
}
Write-Host "--- Methods ---"
foreach ($m in $t.GetMethods([System.Reflection.BindingFlags]::Public -bor [System.Reflection.BindingFlags]::Instance -bor [System.Reflection.BindingFlags]::DeclaredOnly)) {
    if (-not $m.IsSpecialName) {
        $ps = ($m.GetParameters() | ForEach-Object { "$($_.ParameterType.Name) $($_.Name)" }) -join ", "
        Write-Host ("  {0} {1}({2})" -f $m.ReturnType.Name, $m.Name, $ps)
    }
}
Write-Host "=== Renderer base members ==="
$b = $asm.GetType("UnityEngine.Renderer")
foreach ($p in $b.GetProperties([System.Reflection.BindingFlags]::Public -bor [System.Reflection.BindingFlags]::Instance -bor [System.Reflection.BindingFlags]::DeclaredOnly)) {
    Write-Host ("  {0} {1}" -f $p.PropertyType.Name, $p.Name)
}
