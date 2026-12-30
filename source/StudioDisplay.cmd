@echo off
rem Runs a Studio Display command from any shell, for example:
rem   StudioDisplay.cmd info        what the app sees of the screen
rem   StudioDisplay.cmd set 60      brightness to 60%
rem   StudioDisplay.cmd help        every command
powershell.exe -NoProfile -ExecutionPolicy RemoteSigned -File "%~dp0StudioDisplay.ps1" %*
