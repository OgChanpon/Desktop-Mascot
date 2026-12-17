@echo off
cd /d "%~dp0"
set "F=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319"
"%F%\csc.exe" /nologo /target:winexe /platform:x64 /optimize+ /out:..\Yokohamarmot.exe /win32icon:pet.ico /resource:spritesheet.png,CodexDesktopPet.Atlas.png /resource:pet.config.json,CodexDesktopPet.Config.json /r:"%F%\WPF\PresentationFramework.dll" /r:"%F%\WPF\PresentationCore.dll" /r:"%F%\WPF\WindowsBase.dll" /r:System.Xaml.dll /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Web.Extensions.dll Pet.cs
if errorlevel 1 pause
