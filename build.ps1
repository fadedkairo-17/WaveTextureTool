# Builds WaveTextureTool.exe with the C# compiler that ships with Windows (.NET Framework 4).
# No Visual Studio or SDK needed. Run:  powershell -ExecutionPolicy Bypass -File build.ps1
$ErrorActionPreference = "Stop"
$here = Split-Path -Parent $MyInvocation.MyCommand.Path
$csc = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if (-not (Test-Path $csc)) { $csc = "$env:WINDIR\Microsoft.NET\Framework\v4.0.30319\csc.exe" }
$refs = "/r:System.Windows.Forms.dll", "/r:System.Drawing.dll", "/r:System.IO.Compression.dll",
        "/r:System.IO.Compression.FileSystem.dll", "/r:System.Web.Extensions.dll", "/r:System.Core.dll"
$src = "$here\src\PackEngine.cs", "$here\src\WaveUI.cs", "$here\src\WaveWindow.cs"
$out = "$here\WaveTextureTool.exe"
$ico = "$here\assets\WaveTextureTool.ico"

if (-not (Test-Path $ico)) {
    # first build: compile without an icon, let the app draw its own wave icon, then rebuild with it
    & $csc /nologo /optimize /target:winexe /out:$out @refs @src
    if ($LASTEXITCODE -ne 0) { throw "Build failed" }
    New-Item -ItemType Directory -Force "$here\assets" | Out-Null
    Start-Process -Wait $out -ArgumentList "--make-icon", "`"$ico`""
}
& $csc /nologo /optimize /target:winexe /win32icon:$ico /out:$out @refs @src
if ($LASTEXITCODE -ne 0) { throw "Build failed" }
Write-Host "Built $out"
