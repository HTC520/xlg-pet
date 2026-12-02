@echo off
rem Frame sheet exporter (developer tool).
rem Builds a temporary FrameDump.exe that references the compiled StardewPet.exe and
rem renders every character's "walk: 4 directions x 4 frames" and "eat: 4 frames"
rem into zoomed contact sheets, then opens the output folder.
rem Run build.bat first so StardewPet.exe exists.
rem NOTE: keep this file ASCII-only. cmd.exe reads a .bat in the ANSI code page
rem until chcp runs, so non-ASCII bytes before/around that line corrupt parsing.
setlocal
cd /d "%~dp0.."

set CSC=C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe
if not exist "%CSC%" set CSC=C:\Windows\Microsoft.NET\Framework\v4.0.30319\csc.exe
if not exist "%CSC%" (
    echo [Error] .NET Framework 4.0 csc.exe not found.
    exit /b 1
)

if not exist "StardewPet.exe" (
    echo [Error] StardewPet.exe not found. Run build.bat first.
    exit /b 1
)

if not exist "Temp" mkdir "Temp"
echo Building frame dump tool ...
"%CSC%" /nologo /target:winexe /out:"Temp\FrameDump.exe" ^
  /reference:StardewPet.exe /reference:System.dll ^
  /reference:System.Drawing.dll /reference:System.Windows.Forms.dll ^
  tools\FrameDump.cs
if errorlevel 1 (
    echo [Error] FrameDump build failed.
    exit /b 1
)

rem FrameDump.exe loads StardewPet.exe as an assembly at runtime, so a copy must
rem sit next to it in Temp\.
copy /y "StardewPet.exe" "Temp\StardewPet.exe" >nul

echo Exporting frame sheets into Temp\frames ...
rem All arguments are forwarded. --quiet: no message box / explorer (scripts).
rem --row <PetType>: also export that character alone at 8x zoom.
"Temp\FrameDump.exe" "%CD%\Temp\frames" %*
if errorlevel 1 exit /b 1
echo %* | findstr /c:"--quiet" >nul && exit /b 0

explorer "%CD%\Temp\frames"
exit /b 0
