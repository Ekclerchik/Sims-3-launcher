@echo off
setlocal
set S3SS_SRC=C:\Users\Ekcle\AppData\Local\Temp\opencode\s3ss-full
set VCTOOLS=C:\Program Files (x86)\Microsoft Visual Studio\2022\BuildTools\VC\Auxiliary\Build\vcvars32.bat
set MSBUILD=C:\Program Files (x86)\Microsoft Visual Studio\2022\BuildTools\MSBuild\Current\Bin\MSBuild.exe

if not exist "%VCTOOLS%" goto no_vctools
call "%VCTOOLS%"
if errorlevel 1 goto fail

rem vcvars32 overwrites VCPKG_ROOT with the VS-bundled copy; set it back.
set VCPKG_ROOT=C:\Users\Ekcle\AppData\Local\Temp\opencode\vcpkg

cd /d "%S3SS_SRC%"
if errorlevel 1 goto no_src

if exist "%S3SS_SRC%\vcpkg_installed\x86-windows-static\include\detours\detours.h" goto deps_ok
echo Installing vcpkg dependencies (x86-windows-static)...
"%VCPKG_ROOT%\vcpkg.exe" install --triplet x86-windows-static
if errorlevel 1 goto fail

:deps_ok
echo Building Sims3SettingsSetter.asi...
"%MSBUILD%" Sims3SettingsSetter.sln /p:Configuration=Release /p:Platform=x86 /m
if errorlevel 1 goto fail

echo.
echo Result:
dir /b "%S3SS_SRC%\Release\Sims3SettingsSetter.asi" 2>nul
if errorlevel 1 dir /b "%S3SS_SRC%\Release\*.dll" 2>nul
goto done

:no_vctools
echo Visual Studio Build Tools C++ not found: "%VCTOOLS%"
goto fail

:no_src
echo Source directory not found: "%S3SS_SRC%"
goto fail

:fail
echo BUILD FAILED
endlocal
exit /b 1

:done
endlocal
