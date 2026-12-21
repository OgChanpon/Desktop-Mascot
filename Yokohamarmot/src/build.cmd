@echo off
cd /d "%~dp0"
set "F=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319"
"%F%\csc.exe" /nologo /target:winexe /platform:x64 /optimize+ /out:..\Yokohamarmot.exe /win32icon:pet.ico /resource:spritesheet-extra.png,CodexDesktopPet.Extra.png /resource:motions.json,CodexDesktopPet.Motions.json /resource:spritesheet.png,CodexDesktopPet.Atlas.png /resource:pet.config.json,CodexDesktopPet.Config.json /r:"%F%\WPF\PresentationFramework.dll" /r:"%F%\WPF\PresentationCore.dll" /r:"%F%\WPF\WindowsBase.dll" /r:System.Xaml.dll /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Web.Extensions.dll AnimationController.cs BehaviorController.cs InputController.cs MenuManager.cs MovementController.cs NativeMethods.cs Pet.cs SettingsManager.cs TickPolicy.cs SystemMonitor.cs MonitorController.cs BubbleWindow.cs EventMonitor.cs EventSignals.cs EventRules.cs GesturePolicy.cs DesktopStatus.cs Physics.cs WindowPlatforms.cs LifeController.cs HandCursors.cs IdlePose.cs
exit /b %errorlevel%
