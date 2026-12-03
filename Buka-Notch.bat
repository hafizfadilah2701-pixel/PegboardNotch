@echo off
powershell.exe -NoProfile -WindowStyle Hidden -Command "$l = Join-Path ([Environment]::GetFolderPath('Desktop')) 'Pegboard Notch.lnk'; if (-not (Test-Path $l)) { $s = (New-Object -ComObject WScript.Shell).CreateShortcut($l); $s.TargetPath = '%~dp0PegboardNotch.exe'; $s.WorkingDirectory = '%~dp0'; $s.Save() }"
start "" "%~dp0PegboardNotch.exe"
