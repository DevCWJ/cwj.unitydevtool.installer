@echo off
setlocal
cd /d "%~dp0"
"%SystemRoot%\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /target:winexe /platform:anycpu /optimize+ /codepage:65001 /out:WaitOverlay.exe /r:System.dll,System.Core.dll,System.Drawing.dll,System.Windows.Forms.dll WaitOverlay.cs ..\Editor\WaitState.cs
exit /b %errorlevel%
