param(
    [switch]$RunTests
)

$ErrorActionPreference = "Stop"
Set-Location $PSScriptRoot

$csc = Join-Path $env:SystemRoot "Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if (-not (Test-Path $csc)) {
    $csc = Join-Path $env:SystemRoot "Microsoft.NET\Framework\v4.0.30319\csc.exe"
}
if (-not (Test-Path $csc)) {
    throw "Could not find .NET Framework 4.x csc.exe."
}

New-Item -ItemType Directory -Force -Path (Join-Path $PSScriptRoot "dist") | Out-Null

$mainOut = Join-Path $PSScriptRoot "dist\iFlyIME-StatusBar-Positioner.exe"
& $csc /nologo /target:winexe /platform:anycpu /optimize+ /warnaserror /codepage:65001 `
    "/win32manifest:src\app.manifest" `
    "/out:$mainOut" `
    /r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:System.Xml.dll `
    src\AssemblyInfo.cs src\Crc32.cs src\KvConfigStore.cs src\SharedMemoryConfig.cs src\Win32Helper.cs src\DragOverlayForm.cs src\MainForm.cs src\Program.cs

if ($LASTEXITCODE -ne 0) {
    throw "Main build failed with exit code $LASTEXITCODE."
}

$size = (Get-Item $mainOut).Length
Write-Output "[OK] Built $mainOut ($size bytes)"

if ($RunTests) {
    New-Item -ItemType Directory -Force -Path (Join-Path $PSScriptRoot "build") | Out-Null
    $testOut = Join-Path $PSScriptRoot "build\SelfTest.exe"
    & $csc /nologo /target:exe /platform:anycpu /optimize+ /warnaserror /codepage:65001 `
        "/out:$testOut" `
        /r:System.dll /r:System.Core.dll `
        src\Crc32.cs src\KvConfigStore.cs tests\SelfTest.cs
    if ($LASTEXITCODE -ne 0) {
        throw "Test build failed with exit code $LASTEXITCODE."
    }

    & $testOut
    if ($LASTEXITCODE -ne 0) {
        throw "SelfTest failed with exit code $LASTEXITCODE."
    }
}
