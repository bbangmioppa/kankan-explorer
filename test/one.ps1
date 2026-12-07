param([string]$Exe, [string]$Name, [string]$Value, [string]$Part)
[Environment]::SetEnvironmentVariable($Name, $Value, 'Process')
[Environment]::SetEnvironmentVariable('KANKAN_TEST_IDEAS_PART', $Part, 'Process')
$p = Start-Process -FilePath $Exe -PassThru
$null = $p.Handle
if (-not $p.WaitForExit(400000)) { $p.Kill(); 'TIMEOUT'; exit 99 }
"exit code $($p.ExitCode)"
