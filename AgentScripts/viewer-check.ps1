# Viewer check (docs/cellular/VIEWER.md, B7): kernel sync, expected day-1 hash from cell-run, Unity EditMode tests (batchmode,
# no graphics), a batchmode capture run with graphics that renders screenshots and figures to out/viewer/, and a play-mode smoke run.
# Prints a PASS/FAIL summary; exit 0 only if every step passes. No Unity editor may have Viewer/ open.
# Then the Darwinian capture (Agent D) to out/viewer/darwin/. With -Build (slow): also a Windows player build into
# Viewer/Builds/Windows/ (CellularLife.exe), a windowless player smoke run (-batchmode -cellview-shot) that renders one frame
# and quits, and the game shell capture (GAME_UI.md): the player runs windowed with -cellgame-capture into out/viewer/game/.
# Usage: powershell -NoProfile -ExecutionPolicy Bypass -File AgentScripts/viewer-check.ps1 [-Build] [-Unity <path to Unity.exe>]
param([switch]$Build, [string]$Unity ='C:\Users\joesa\UnityEditors\6000.3.28f1\Editor\Unity.exe')
$ErrorActionPreference = 'Continue'
$root = Split-Path -Parent $PSScriptRoot
$proj = Join-Path $root 'Viewer'
$out = Join-Path $root 'out/viewer'
$sw = [Diagnostics.Stopwatch]::StartNew()
$fail = @()
$lines = @()
function Step($name) { Write-Host ("[{0,6:N1}s] {1}" -f $sw.Elapsed.TotalSeconds, $name) }

if (Test-Path $out) { Remove-Item -Recurse -Force $out }
New-Item -ItemType Directory -Force $out | Out-Null

# 0. Unity must not already have the project open
$busy = Get-CimInstance Win32_Process -Filter "Name='Unity.exe'" | Where-Object { $_.CommandLine -and $_.CommandLine -match [regex]::Escape($proj) }
if ($busy) { Write-Host "VIEWER CHECK FAILED: a Unity process already has $proj open (pid $($busy.ProcessId -join ', '))"; exit 1 }

# 1. Kernel DLL into the project
Step 'viewer-sync'
& powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $PSScriptRoot 'viewer-sync.ps1') | Out-File (Join-Path $out 'sync.txt')
if ($LASTEXITCODE -ne 0) { $fail += 'sync'; $lines += 'sync: FAIL' } else { $lines += 'sync: ok' }

# 2. Expected day-1 hash: cell-run on the same world as preset M0-reference (fixture adult, scenario 1, no evolution), seed 1
Step 'cell-run day 1 (M0-reference world, seed 1)'
$runProj = Join-Path $root 'DotNet/Cell.Run/Cell.Run.csproj'
cmd /c "dotnet build `"$runProj`" -c Release --nologo -v q > `"$out\cellrun-build.txt`" 2>&1"
$exe = Join-Path $root 'DotNet/Cell.Run/bin/Release/net10.0/cell-run.exe'
$crDir = Join-Path $out 'cellrun'
cmd /c "`"$exe`" run --fixture adult --scenario 1 --days 1 --seed 1 --out `"$crDir`" > `"$out\cellrun.txt`" 2>&1"
$csv = Join-Path $crDir 'days.csv'
if ($LASTEXITCODE -ne 0 -or -not (Test-Path $csv)) { $fail += 'cell-run'; $lines += 'cell-run: FAIL' }
else { $d1 = (Get-Content $csv | Select-Object -Skip 1 | Where-Object { $_ -like '1,*' }); $lines += "cell-run: day 1 hash $(($d1 -split ',')[3]), live $(($d1 -split ',')[2])" }

# 3. EditMode tests
Step 'Unity EditMode tests (batchmode, -nographics)'
$xml = Join-Path $out 'editmode-results.xml'
$p = Start-Process -FilePath $Unity -ArgumentList @('-batchmode', '-nographics', '-projectPath', "`"$proj`"", '-runTests', '-testPlatform', 'EditMode', '-testResults', "`"$xml`"", '-logFile', "`"$out\editmode.log`"") -Wait -PassThru -NoNewWindow
if (Test-Path $xml) {
    [xml]$doc = Get-Content $xml
    $run = $doc.'test-run'
    $lines += "editmode tests: $($run.result) (total $($run.total), passed $($run.passed), failed $($run.failed), skipped $($run.skipped))"
    if ($run.failed -ne '0' -or $run.total -eq '0') {
        $fail += 'tests'
        $doc.SelectNodes("//test-case[@result='Failed']") | ForEach-Object { $lines += "  FAILED $($_.fullname): $(($_.failure.message.'#cdata-section' -split "`n")[0])" }
    }
} else { $fail += 'tests'; $lines += "editmode tests: FAIL (no results, exit $($p.ExitCode); see $out\editmode.log)" }

# 4. Capture run with graphics: screenshots and figures
Step 'Unity capture (batchmode with graphics)'
$p = Start-Process -FilePath $Unity -ArgumentList @('-batchmode', '-projectPath', "`"$proj`"", '-executeMethod', 'CellView.EditorTools.ViewerCapture.RunBatch', '-logFile', "`"$out\capture.log`"") -Wait -PassThru -NoNewWindow
$fig = Join-Path $out 'figures.txt'
$pngs = @('overview_t0000.png', 'overview_t0120.png', 'overview_t1440.png', 'mid_t1440.png', 'close_t1440.png') | ForEach-Object { Join-Path $out $_ }
$missing = $pngs | Where-Object { -not (Test-Path $_) }
if ($p.ExitCode -ne 0 -or -not (Test-Path $fig) -or $missing) {
    $fail += 'capture'
    $lines += "capture: FAIL (exit $($p.ExitCode); missing: $($missing -join ', '); see $out\capture.log)"
} else { $lines += 'capture: ok' }
if (Test-Path $fig) { Get-Content $fig | ForEach-Object { $lines += "  $_" } }

# 5. Play-mode smoke: the scene's MonoBehaviour runs 150 frames at 60 ticks/s (input, IMGUI, camera, instanced draw path)
Step 'Unity play-mode smoke (batchmode with graphics)'
$p = Start-Process -FilePath $Unity -ArgumentList @('-batchmode', '-projectPath', "`"$proj`"", '-executeMethod', 'CellView.EditorTools.ViewerCapture.PlaySmoke', '-logFile', "`"$out\playmode.log`"") -Wait -PassThru -NoNewWindow
$pm = Join-Path $out 'playmode.txt'
if ($p.ExitCode -ne 0 -or -not (Test-Path $pm) -or -not (Select-String -Path $pm -Pattern 'PLAYMODE PASS' -Quiet)) {
    $fail += 'playmode'; $lines += "playmode: FAIL (exit $($p.ExitCode); see $out\playmode.log)"
} else { $lines += "playmode: ok ($((Get-Content $pm)[0]))" }

# 6. Darwinian capture (Agent D): default free-rider run, a lethal run and a mutation run with the lineage overlay, frame texts,
# organ faces, panels, timeline, legend, charts and performance figures in out/viewer/darwin/
Step 'Unity Darwinian capture (batchmode with graphics)'
$p = Start-Process -FilePath $Unity -ArgumentList @('-batchmode', '-projectPath', "`"$proj`"", '-executeMethod', 'CellView.EditorTools.ViewerCapture.RunDarwinBatch', '-logFile', "`"$out\darwin.log`"") -Wait -PassThru -NoNewWindow
$df = Join-Path $out 'darwin/darwin_figures.txt'
if ($p.ExitCode -ne 0 -or -not (Test-Path $df) -or -not (Select-String -Path $df -Pattern 'DARWIN CAPTURE PASS' -Quiet)) {
    $fail += 'darwin'; $lines += "darwin capture: FAIL (exit $($p.ExitCode); see $out\darwin.log)"
} else {
    $lines += 'darwin capture: ok'
    Get-Content $df | Where-Object { $_ -notmatch 'luminance' } | ForEach-Object { $lines += "  $_" }
}

# 6b. V6 capture: a walker and a red cell followed at x0.25 (contact sheets, frame dumps), side-on views, relocation and queue
# figures in out/viewer/v6/; then short mp4s from the frame dumps when ffmpeg is on PATH
Step 'Unity V6 capture (batchmode with graphics)'
$p = Start-Process -FilePath $Unity -ArgumentList @('-batchmode', '-projectPath', "`"$proj`"", '-executeMethod', 'CellView.EditorTools.V6Capture.RunBatch', '-logFile', "`"$out\v6.log`"") -Wait -PassThru -NoNewWindow
$vf = Join-Path $out 'v6/v6_figures.txt'
if ($p.ExitCode -ne 0 -or -not (Test-Path $vf) -or -not (Select-String -Path $vf -Pattern 'V6 CAPTURE PASS' -Quiet)) {
    $fail += 'v6'; $lines += "v6 capture: FAIL (exit $($p.ExitCode); see $out\v6.log)"
} else {
    $lines += 'v6 capture: ok'
    Get-Content $vf | ForEach-Object { $lines += "  $_" }
}
if (Get-Command ffmpeg -ErrorAction SilentlyContinue) {
    foreach ($n in @('walker', 'red')) {
        $dir = Join-Path $out "v6/video_$n"
        if (Test-Path (Join-Path $dir 'f0000.png')) {
            cmd /c "ffmpeg -y -loglevel error -framerate 30 -i `"$dir\f%04d.png`" -c:v libx264 -pix_fmt yuv420p `"$out\v6\follow_$n.mp4`" 2>&1" | Out-Null
            if (Test-Path (Join-Path $out "v6/follow_$n.mp4")) { $lines += "  video: out/viewer/v6/follow_$n.mp4" }
        }
    }
}

# 6c. V6 life capture: division, burst, deaths by kernel cause, activities (O2, gut, neuron, heart, fat, wound,
# infection) and the gut free-rider run, sheets and texts in out/viewer/v6/life/; mp4s at 15 fps when ffmpeg is on PATH
Step 'Unity V6 life capture (batchmode with graphics)'
$p = Start-Process -FilePath $Unity -ArgumentList @('-batchmode', '-projectPath', "`"$proj`"", '-executeMethod', 'CellView.EditorTools.V6LifeCapture.RunBatch', '-logFile', "`"$out\v6life.log`"") -Wait -PassThru -NoNewWindow
$lf = Join-Path $out 'v6/life/life_figures.txt'
if ($p.ExitCode -ne 0 -or -not (Test-Path $lf) -or -not (Select-String -Path $lf -Pattern 'V6 LIFE CAPTURE PASS' -Quiet)) {
    $fail += 'v6life'; $lines += "v6 life capture: FAIL (exit $($p.ExitCode); see $out\v6life.log)"
} else {
    $lines += 'v6 life capture: ok'
    Get-Content $lf | ForEach-Object { $lines += "  $_" }
}
if (Get-Command ffmpeg -ErrorAction SilentlyContinue) {
    Get-ChildItem (Join-Path $out 'v6/life') -Directory -Filter 'video_*' -ErrorAction SilentlyContinue | ForEach-Object {
        $n = $_.Name.Substring(6)
        if (Test-Path (Join-Path $_.FullName 'f0000.png')) {
            cmd /c "ffmpeg -y -loglevel error -framerate 15 -i `"$($_.FullName)\f%04d.png`" -c:v libx264 -pix_fmt yuv420p `"$out\v6\life\$n.mp4`" 2>&1" | Out-Null
            if (Test-Path (Join-Path $out "v6/life/$n.mp4")) { $lines += "  video: out/viewer/v6/life/$n.mp4" }
        }
    }
}

# 6d. V6 final capture: organ gallery and overview with the values driving each organ, heart and lung sequences, fat full and
# empty, the heart before and at failure, frame-time figures, the tour and free-rider videos (out/viewer/v6/final/); the
# corrected division, gut-pair and red-cell sequences are copied over from life/
Step 'Unity V6 final capture (batchmode with graphics)'
$p = Start-Process -FilePath $Unity -ArgumentList @('-batchmode', '-projectPath', "`"$proj`"", '-executeMethod', 'CellView.EditorTools.V6FinalCapture.RunBatch', '-logFile', "`"$out\v6final.log`"") -Wait -PassThru -NoNewWindow
$ff = Join-Path $out 'v6/final/final_figures.txt'
if ($p.ExitCode -ne 0 -or -not (Test-Path $ff) -or -not (Select-String -Path $ff -Pattern 'V6 FINAL CAPTURE PASS' -Quiet)) {
    $fail += 'v6final'; $lines += "v6 final capture: FAIL (exit $($p.ExitCode); see $out\v6final.log)"
} else {
    $lines += 'v6 final capture: ok'
    Get-Content $ff | ForEach-Object { $lines += "  $_" }
}
$fin = Join-Path $out 'v6/final'
foreach ($n in @('division', 'gut_pair', 'redcell_o2')) {
    foreach ($e in @("${n}_sheet.png", "$n.txt", "$n.mp4")) {
        $src = Join-Path $out "v6/life/$e"
        if (Test-Path $src) { Copy-Item $src (Join-Path $fin $e) -Force }
    }
}
if (Get-Command ffmpeg -ErrorAction SilentlyContinue) {
    foreach ($n in @('tour', 'freerider')) {
        $dir = Join-Path $fin "video_$n"
        if (Test-Path (Join-Path $dir 'f0000.png')) {
            cmd /c "ffmpeg -y -loglevel error -framerate 15 -i `"$dir\f%04d.png`" -c:v libx264 -pix_fmt yuv420p `"$fin\$n.mp4`" 2>&1" | Out-Null
            if (Test-Path (Join-Path $fin "$n.mp4")) { $lines += "  video: out/viewer/v6/final/$n.mp4" }
        }
    }
}

# 7. Optional: Windows build and a windowless player smoke run
if ($Build) {
    Step 'Unity Windows build'
    $p = Start-Process -FilePath $Unity -ArgumentList @('-batchmode', '-projectPath', "`"$proj`"", '-executeMethod', 'CellView.EditorTools.ViewerBuild.BuildBatch', '-logFile', "`"$out\build.log`"") -Wait -PassThru -NoNewWindow
    $exe = Join-Path $proj 'Builds/Windows/CellularLife.exe'
    if ($p.ExitCode -ne 0 -or -not (Test-Path $exe)) { $fail += 'build'; $lines += "build: FAIL (exit $($p.ExitCode); see $out\build.log)" }
    else {
        $lines += "build: ok ($(Get-Content (Join-Path $out 'build.txt') -TotalCount 1))"
        Step 'player smoke (batchmode, no window)'
        $shot = Join-Path $out 'player_shot.png'
        $pp = Start-Process -FilePath $exe -ArgumentList @('-batchmode', '-cellview-shot', "`"$shot`"", '-logFile', "`"$out\player.log`"") -PassThru -NoNewWindow
        if (-not $pp.WaitForExit(300000)) { $pp.Kill(); $fail += 'player'; $lines += 'player smoke: FAIL (timeout, killed)' }
        elseif (-not (Test-Path $shot) -or -not (Test-Path "$shot.txt") -or -not (Select-String -Path "$shot.txt" -Pattern 'PLAYER SHOT PASS' -Quiet)) { $fail += 'player'; $lines += "player smoke: FAIL (exit $($pp.ExitCode); see $out\player.log)" }
        else { Get-Content "$shot.txt" | ForEach-Object { $lines += "  player: $_" } }

        # 8. Game shell capture (GAME_UI.md): the built player, windowed 1600x900 (IMGUI needs a real window; it appears on the
        # desktop for a few minutes), plays menu, gestation, adult start, miracle, possession, omen and end of life into out/viewer/game/
        Step 'game capture (built player, windowed)'
        $gdir = Join-Path $out 'game'
        New-Item -ItemType Directory -Force $gdir | Out-Null
        $gp = Start-Process -FilePath $exe -ArgumentList @('-screen-width', '1600', '-screen-height', '900', '-screen-fullscreen', '0', '-cellgame-capture', "`"$gdir`"", '-logFile', "`"$out\game_capture.log`"") -PassThru
        # U3 added first-person stills and a recorded play stretch: the limit is 25 minutes (the run takes about 15)
        if (-not $gp.WaitForExit(1500000)) { $gp.Kill(); $fail += 'game'; $lines += 'game capture: FAIL (timeout, killed)' }
        else {
            $gt = Join-Path $gdir 'game_capture.txt'
            if (-not (Test-Path $gt) -or -not (Select-String -Path $gt -Pattern 'GAME CAPTURE PASS' -Quiet)) { $fail += 'game'; $lines += "game capture: FAIL (exit $($gp.ExitCode); see $out\game_capture.log)" }
            else { $lines += 'game capture: ok' }
            if (Test-Path $gt) { Get-Content $gt | ForEach-Object { $lines += "  $_" } }
            # the recorded play stretch (15 fps jpg frames) into play.mp4
            if ((Get-Command ffmpeg -ErrorAction SilentlyContinue) -and (Test-Path (Join-Path $gdir 'video_play/f0000.jpg'))) {
                cmd /c "ffmpeg -y -loglevel error -framerate 15 -i `"$gdir\video_play\f%04d.jpg`" -c:v libx264 -pix_fmt yuv420p `"$gdir\play.mp4`" 2>&1" | Out-Null
                if (Test-Path (Join-Path $gdir 'play.mp4')) { $lines += "  video: out/viewer/game/play.mp4" }
            }
        }
    }
}

$sw.Stop()
Write-Host ''
$lines | ForEach-Object { Write-Host $_ }
if ($fail.Count -eq 0) { Write-Host ("VIEWER CHECK PASSED in {0:N1}s" -f $sw.Elapsed.TotalSeconds); exit 0 }
Write-Host ("VIEWER CHECK FAILED ({0}) in {1:N1}s" -f ($fail -join ', '), $sw.Elapsed.TotalSeconds)
exit 1
