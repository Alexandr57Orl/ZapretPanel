@echo off
setlocal
cd /d "%~dp0"
set "fx=%SystemRoot%\Microsoft.NET\Framework64\v4.0.30319"
if /i "%1"=="telegram-only" goto telegram
set "flags=/target:winexe /win32manifest:app.manifest /out:..\ZapretPanel.exe"
if "%1"=="test" set "flags=/target:exe /out:CheckPanel.exe"
if "%1"=="stage" set "flags=/target:winexe /win32manifest:app.manifest /out:..\ZapretPanel.new.exe"
"%fx%\csc.exe" /nologo /optimize+ /platform:x64 /win32icon:Panel.ico %flags% /resource:components.sha256,components.sha256 /resource:Panel.xaml,Panel.xaml /resource:Brand.xaml,Brand.xaml /resource:AiPolicy.ps1,AiPolicy.ps1 /reference:"%fx%\WPF\PresentationFramework.dll","%fx%\WPF\PresentationCore.dll","%fx%\WPF\WindowsBase.dll",System.Xaml.dll,System.Web.Extensions.dll,System.Drawing.dll,System.Windows.Forms.dll,Microsoft.CSharp.dll BuildInfo.cs Panel.cs Services.cs Engines.cs Shell.cs Releases.cs Desktop.cs Health.cs Preferences.cs AiResolver.cs AiHttp.cs ProviderTest.cs AiSession.cs AiWindow.cs Experience.cs Compare.cs GameTrace.cs Games.cs Modes.cs Profiles.cs AutoProfile.cs Rating.cs NetworkView.cs HappSettings.cs
if errorlevel 1 exit /b 1
if /i not "%1"=="telegram" exit /b 0
:telegram
"%fx%\csc.exe" /nologo /target:winexe /optimize+ /platform:x64 /win32icon:Panel.ico /out:TelegramPanel.exe /reference:"%fx%\WPF\PresentationFramework.dll","%fx%\WPF\PresentationCore.dll","%fx%\WPF\WindowsBase.dll",System.Xaml.dll,System.Web.Extensions.dll BuildInfo.cs TelegramPanel.cs
exit /b %errorlevel%
