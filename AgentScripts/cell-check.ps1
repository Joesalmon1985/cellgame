# Cellular Life check: clean Release build of DotNet/Cell.sln, the full cell test suite (full output to out/cell/),
# the file guard against main, and a short health run (1 day, ledgers + determinism). Exit 0 only if all pass.
# Usage: powershell -NoProfile -ExecutionPolicy Bypass -File AgentScripts/cell-check.ps1
$ErrorActionPreference = 'Continue'
$root = Split-Path -Parent $PSScriptRoot
$out = Join-Path $root 'out/cell'
New-Item -ItemType Directory -Force $out | Out-Null
$sw = [Diagnostics.Stopwatch]::StartNew()
$fail = @()

function Step($name) { Write-Host ("[{0,6:N1}s] {1}" -f $sw.Elapsed.TotalSeconds, $name) }

# 1. Clean build
Step 'clean build (Release, --no-incremental)'
$buildLog = Join-Path $out 'check-build.txt'
$sln = Join-Path $root 'DotNet/Cell.sln'
cmd /c "dotnet build `"$sln`" -c Release --no-incremental > `"$buildLog`" 2>&1"
if ($LASTEXITCODE -ne 0) { $fail += 'build'; Write-Host "  BUILD FAILED, see $buildLog" } else { Write-Host '  build ok' }

# 2. Full test suite, full output to a file
if ($fail.Count -eq 0) {
    Step 'cell test suite'
    $testLog = Join-Path $out 'check-tests.txt'
    $proj = Join-Path $root 'DotNet/Cell.Tests/Cell.Tests.csproj'
    cmd /c "dotnet test `"$proj`" -c Release --no-build --logger `"console;verbosity=normal`" > `"$testLog`" 2>&1"
    $code = $LASTEXITCODE
    $summary = Select-String -Path $testLog -Pattern '(Total tests|Passed:|Failed:|Passed!|Failed!)' | ForEach-Object { $_.Line.Trim() }
    Write-Host ("  " + $(if ($summary) { $summary -join '; ' } else { 'no summary line' }))
    if ($code -ne 0) { $fail += 'tests'; Write-Host "  TESTS FAILED, see $testLog" }
}

# 3. Guard: only Cellular Life paths differ from main (committed, staged, unstaged and untracked)
Step 'guard against main'
$allowed = @('DotNet/Cell.Sim/', 'DotNet/Cell.Run/', 'DotNet/Cell.Tests/', 'DotNet/Cell.sln', 'docs/cellular/', 'AgentScripts/cell-check.ps1', 'Viewer/', 'DotNet/Cell.Sim.Unity/', 'AgentScripts/viewer-sync.ps1', 'AgentScripts/viewer-check.ps1', 'CLAUDE.md', 'README.md', '.gitignore')
$changed = @()
$changed += & git -C $root diff --name-only 'main...HEAD'
$changed += & git -C $root diff --name-only HEAD
$changed += & git -C $root ls-files --others --exclude-standard
$bad = $changed | Where-Object { $_ } | Sort-Object -Unique | Where-Object { $p = $_; -not ($allowed | Where-Object { $p -eq $_ -or $p.StartsWith($_) }) }
if ($bad) { $fail += 'guard'; Write-Host '  GUARD FAILED, files outside the allowed paths:'; $bad | ForEach-Object { Write-Host "    $_" } } else { Write-Host '  guard ok' }

# 4. Health run: 1 day of the placeholder fixture, ledgers checked at day end, run twice for determinism
if ($fail -notcontains 'build') {
    Step 'health run (placeholder fixture, 1 day, conservation + determinism)'
    $exe = Join-Path $root 'DotNet/Cell.Run/bin/Release/net10.0/cell-run.exe'
    $healthLog = Join-Path $out 'check-health.txt'
    $healthDir = Join-Path $out 'health'
    cmd /c "`"$exe`" run --fixture placeholder --scenario 1 --days 1 --seed 1 --check --out `"$healthDir`" > `"$healthLog`" 2>&1"
    if ($LASTEXITCODE -ne 0) { $fail += 'health'; Write-Host "  HEALTH RUN FAILED, see $healthLog" }
    else { Get-Content $healthLog | Select-String -Pattern '^(day|determinism|RUN)' | ForEach-Object { Write-Host "  $($_.Line)" } }
}

$sw.Stop()
if ($fail.Count -eq 0) { Write-Host ("CELL CHECK PASSED in {0:N1}s" -f $sw.Elapsed.TotalSeconds); exit 0 }
Write-Host ("CELL CHECK FAILED ({0}) in {1:N1}s" -f ($fail -join ', '), $sw.Elapsed.TotalSeconds)
exit 1
