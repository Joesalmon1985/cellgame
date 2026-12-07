# Viewer: build the kernel for Unity (DotNet/Cell.Sim.Unity, netstandard2.1, Release) and copy Cell.Sim.dll and .pdb into
# Viewer/Assets/Plugins/CellSim/ (created if missing). Run after any kernel change. The copied DLL is ignored by git.
# Usage: powershell -NoProfile -ExecutionPolicy Bypass -File AgentScripts/viewer-sync.ps1
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$proj = Join-Path $root 'DotNet/Cell.Sim.Unity/Cell.Sim.Unity.csproj'
$bin = Join-Path $root 'DotNet/Cell.Sim.Unity/bin/Release/netstandard2.1'
$dest = Join-Path $root 'Viewer/Assets/Plugins/CellSim'
& dotnet build $proj -c Release --nologo -v q
if ($LASTEXITCODE -ne 0) { Write-Host 'VIEWER SYNC FAILED: build'; exit 1 }
New-Item -ItemType Directory -Force $dest | Out-Null
foreach ($f in 'Cell.Sim.dll', 'Cell.Sim.pdb') {
    $src = Join-Path $bin $f
    if (-not (Test-Path $src)) { Write-Host "VIEWER SYNC FAILED: missing $src"; exit 1 }
    Copy-Item $src $dest -Force
}
$dll = Get-Item (Join-Path $dest 'Cell.Sim.dll')
Write-Host ("VIEWER SYNC OK: {0} ({1} bytes, {2})" -f $dll.FullName, $dll.Length, $dll.LastWriteTime.ToString('s'))
exit 0
