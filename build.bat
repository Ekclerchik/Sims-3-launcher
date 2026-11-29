@echo off
cd /d "%~dp0"
%SystemRoot%\Microsoft.NET\Framework\v4.0.30319\csc.exe /nologo /target:winexe /out:TS3FixLauncher.exe /resource:resources\Sims3SettingsSetter.asi,TS3Fix.Sims3SettingsSetter.asi /resource:resources\wininet.dll,TS3Fix.wininet.dll /resource:resources\d3d9.dll,TS3Fix.d3d9.dll /resource:resources\ld_SmoothPatch.package,TS3Fix.ld_SmoothPatch.package /resource:resources\tiny-ui-fix-for-ts3.zip,TS3Fix.TinyUI.zip /resource:resources\s3pi.zip,TS3Fix.DBPF.zip /resource:info.png,TS3Fix.Info /resource:app.ico,TS3Fix.AppIcon /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.IO.Compression.dll /r:System.IO.Compression.FileSystem.dll source\*.cs
if errorlevel 1 goto fail
echo BUILD OK
if /i "%~1"=="/nolaunch" exit /b 0
if "%~1"=="" goto gui
start "" "%~dp0TS3FixLauncher.exe" %*
exit /b 0
:gui
start "" "%~dp0TS3FixLauncher.exe"
exit /b 0
:fail
echo BUILD FAILED
pause
exit /b 1
