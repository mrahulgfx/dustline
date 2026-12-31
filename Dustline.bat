@echo off
cd /d "%~dp0"
dotnet run --project Game -c Release -- %*
if errorlevel 1 pause
