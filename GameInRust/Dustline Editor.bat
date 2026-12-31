@echo off
rem The Dustline editor: hands, guns, knife and characters without playing a mission.
cd /d "%~dp0"
if exist "Dustline-Native\Dustline.exe" (start "" "Dustline-Native\Dustline.exe" --windowed --editor) else (start "" "native\target\debug\dustline.exe" --windowed --editor)
