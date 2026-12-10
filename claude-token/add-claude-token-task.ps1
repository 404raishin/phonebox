# Registers a per-user scheduled task that runs renew-claude-token.ps1 every 15 minutes.
# Remove it with:  Unregister-ScheduledTask -TaskName 'PhoneBox - renew Claude token'
param([switch]$Remove)
$name = 'PhoneBox - renew Claude token'
if ($Remove) { Unregister-ScheduledTask -TaskName $name -Confirm:$false; "removed"; return }

$script = Join-Path $PSScriptRoot 'renew-claude-token.ps1'
# conhost --headless keeps a console window from flashing on every run
$action = New-ScheduledTaskAction -Execute 'conhost.exe' -Argument "--headless powershell.exe -NoProfile -ExecutionPolicy Bypass -File `"$script`""
$trigger = New-ScheduledTaskTrigger -Once -At (Get-Date).AddMinutes(1) -RepetitionInterval (New-TimeSpan -Minutes 15)
$settings = New-ScheduledTaskSettingsSet -StartWhenAvailable -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries -ExecutionTimeLimit (New-TimeSpan -Minutes 5) -MultipleInstances IgnoreNew
Register-ScheduledTask -TaskName $name -Action $action -Trigger $trigger -Settings $settings -Description 'Keeps Claude Code signed in so PhoneBox can read the Claude quota. Uses no quota.' -ErrorAction Stop | Out-Null
Start-ScheduledTask -TaskName $name
Start-Sleep -Seconds 8
$info = Get-ScheduledTaskInfo -TaskName $name
"registered. last result={0} last run={1} next run={2}" -f $info.LastTaskResult, $info.LastRunTime, $info.NextRunTime
