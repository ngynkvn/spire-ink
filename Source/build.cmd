@echo off
setlocal
cd /d "%~dp0"
set "FX=%SystemRoot%\Microsoft.NET\Framework64\v4.0.30319"
if not exist "%FX%\csc.exe" set "FX=%SystemRoot%\Microsoft.NET\Framework\v4.0.30319"
"%FX%\csc.exe" /nologo /target:winexe /platform:anycpu /optimize+ /utf8output /codepage:65001 /out:..\SpireInk.exe /win32manifest:app.manifest /win32icon:SpireInk.ico /resource:Main.xaml,Main.xaml /reference:"%FX%\WPF\WindowsBase.dll" /reference:"%FX%\WPF\PresentationCore.dll" /reference:"%FX%\WPF\PresentationFramework.dll" /reference:"%FX%\System.Xaml.dll" /reference:System.Core.dll /reference:System.dll App.cs Artwork.cs Raster.cs Tracer.cs StrokeOrder.cs Playback.cs Tests.cs Views.cs
exit /b %errorlevel%
