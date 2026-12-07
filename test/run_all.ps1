# Build the test exe and run the self tests on a hidden desktop (no windows on your screen, no real input).
# usage: powershell -NoProfile -ExecutionPolicy Bypass -File test\run_all.ps1 [-Only RENAME,HELP]
param([string[]]$Only = @('RENAME', 'COMPARE', 'HELP', 'DLCOLOR', 'IDEAS', 'NAV', 'DRIVES', 'TODAY'), [string]$Exe)
$ErrorActionPreference = 'Stop'
[Console]::OutputEncoding = New-Object Text.UTF8Encoding($false)
$root = Split-Path -Parent $PSScriptRoot
if (-not $Exe) {
    $Exe = Join-Path $PSScriptRoot 'KanKan_test.exe'
    $o = cmd /c "`"$root\build_test.bat`" `"$Exe`""
    if (-not ($o -match 'BUILD OK')) { '== BUILD FAILED'; $o | Select-String 'error' | Select-Object -First 8; exit 1 }
}
$ideaParts = 'bundle', 'content', 'zippeek', 'broken', 'welcome', 'sort', 'design', 'look', 'preview2', 'contrast', 'narrow', 'timing', 'listfix', 'redx', 'keep', 'trashbar', 'savecancel', 'rightclick'
$runs = foreach ($n in @($Only -split ',')) { if ($n -eq 'IDEAS') { $ideaParts | ForEach-Object { "IDEAS:$_" } } else { $n } }
foreach ($run in $runs) {
    $name, $part = $run -split ':', 2
    $work = Join-Path $env:TEMP ('kankan_test_' + $name + '_' + [guid]::NewGuid().ToString('N'))
    New-Item -ItemType Directory -Force $work | Out-Null
    $copy = Join-Path $work 'KanKan_test.exe'
    Copy-Item -LiteralPath $Exe -Destination $copy
    $arg = $work
    if ($name -eq 'DRIVES') { $arg = Join-Path $work 'drives.txt' }   # this test takes an output file
    $o = & (Join-Path $PSScriptRoot 'hidden.ps1') -Script 'one.ps1' -ArgLine "-Exe '$copy' -Name 'KANKAN_TEST_$name' -Value '$arg' -Part '$part'" -TimeoutSec 420
    $lines = @(Get-ChildItem $work -Recurse -File -Filter '*.txt' | Where-Object { $_.Name -match 'test|result|drives|ideas|help|compare|rename|today|nav|dl' } |
        ForEach-Object { Get-Content -LiteralPath $_.FullName -Encoding UTF8 })
    $ok = @($lines | Where-Object { $_ -match '^\s*(OK\b|PASS\b|\[OK\]|\[통과\]|통과\b)' }).Count
    $bad = @($lines | Where-Object { $_ -match '^\s*(FAIL\b|\[FAIL\]|\[실패\]|실패\b(?!\s*0))' })
    "== $run : ok $ok / fail $($bad.Count) / $($o | Select-Object -Last 1)"
    $bad | Select-Object -First 5
    if ($ok + $bad.Count -eq 0) { $lines | Select-Object -Last 4; Get-ChildItem $work -Recurse -File | Select-Object -First 8 -ExpandProperty Name }
    Remove-Item -LiteralPath $work -Recurse -Force -ErrorAction SilentlyContinue
}
