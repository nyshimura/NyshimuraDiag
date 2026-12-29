@echo off
cd /d "%~dp0"
if exist "publish\NyshimuraDiag_v2.3\NyshimuraDiag.exe" (
    start "" "publish\NyshimuraDiag_v2.3\NyshimuraDiag.exe"
) else (
    start "" "NyshimuraDiag_Portable\NyshimuraDiag.exe"
)
