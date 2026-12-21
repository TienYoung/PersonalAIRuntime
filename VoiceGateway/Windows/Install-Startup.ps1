$ErrorActionPreference = 'Stop'
$taskName = 'Voice Input Speech Backend'
$script = (Resolve-Path (Join-Path $PSScriptRoot 'run.py')).Path
$python = (Resolve-Path (Join-Path $PSScriptRoot '.venv\Scripts\pythonw.exe')).Path
$action = New-ScheduledTaskAction -Execute $python -Argument "-B `"$script`""
$trigger = New-ScheduledTaskTrigger -AtLogOn -User ([System.Security.Principal.WindowsIdentity]::GetCurrent().Name)
$settings = New-ScheduledTaskSettingsSet -RestartCount 3 -RestartInterval (New-TimeSpan -Minutes 1) -ExecutionTimeLimit (New-TimeSpan -Seconds 0) -MultipleInstances IgnoreNew -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries
$principal = New-ScheduledTaskPrincipal -UserId ([System.Security.Principal.WindowsIdentity]::GetCurrent().Name) -LogonType Interactive -RunLevel Limited
Register-ScheduledTask -TaskName $taskName -Action $action -Trigger $trigger -Settings $settings -Principal $principal -Force | Out-Null
Start-ScheduledTask -TaskName $taskName
Write-Output "Started $taskName. Check http://127.0.0.1:8765/health after warmup."
