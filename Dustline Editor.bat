@echo off
rem The Dustline editor: hands, guns and characters without playing. Not beside the game: the graphics card has 4 GB.
cd /d "%~dp0"
dotnet run --project Editor -c Release -- "%~dp0Assets"
if errorlevel 1 pause
