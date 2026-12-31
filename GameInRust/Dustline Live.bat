@echo off
rem The live version: play a mission while the game is being changed; it refreshes by itself at the same place.
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0native\live.ps1"
pause
