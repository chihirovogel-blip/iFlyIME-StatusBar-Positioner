@echo off
setlocal
cd /d "%~dp0"

set "CSC=%SystemRoot%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%CSC%" (
    set "CSC=%SystemRoot%\Microsoft.NET\Framework\v4.0.30319\csc.exe"
)
if not exist "%CSC%" (
    echo [ERROR] Could not find .NET Framework 4.x csc.exe.
    exit /b 1
)

if not exist "dist" mkdir "dist"

"%CSC%" /nologo /target:winexe /platform:anycpu /optimize+ /warnaserror /codepage:65001 ^
    /win32manifest:src\app.manifest ^
    /out:dist\iFlyIME-StatusBar-Positioner.exe ^
    /r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:System.Xml.dll ^
    src\AssemblyInfo.cs src\Crc32.cs src\KvConfigStore.cs src\SharedMemoryConfig.cs src\Win32Helper.cs src\DragOverlayForm.cs src\MainForm.cs src\Program.cs

if errorlevel 1 (
    echo [ERROR] Build failed.
    exit /b 1
)

echo [OK] Built dist\iFlyIME-StatusBar-Positioner.exe
exit /b 0
