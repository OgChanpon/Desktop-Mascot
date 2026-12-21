@echo off
setlocal
cd /d "%~dp0"
set "TESTEXE=%TEMP%\YokohamarmotTiming-%RANDOM%.exe"
"%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /out:"%TESTEXE%" TimingTest.cs ..\src\TickPolicy.cs ..\src\SystemMonitor.cs
if errorlevel 1 exit /b 1
"%TESTEXE%"
set "RC=%ERRORLEVEL%"
del "%TESTEXE%"
if not "%RC%"=="0" exit /b %RC%
start "" /wait "..\Yokohamarmot.exe" --self-test
exit /b %errorlevel%
