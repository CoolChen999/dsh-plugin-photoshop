<#
.SYNOPSIS
Compiles the bundled variable-width Photoshop painting engine (PaintVar.exe).

.DESCRIPTION
PaintVar.exe is a drop-in superset of photoshop-pencil's Paint.exe. It uses the
classic .NET Framework C# compiler that ships with Windows, so no SDK is needed.
`paint.jsx` must sit next to the executable; the build copies it automatically.

.PARAMETER Output
Destination for the executable (default: ..\scripts\PaintVar.exe in this repo).

.EXAMPLE
powershell -NoProfile -ExecutionPolicy Bypass -File .\engine\build.ps1
#>
param(
  [string]$Output = (Join-Path $PSScriptRoot '..\scripts\PaintVar.exe'),
  [switch]$NoCopyHelper
)
$ErrorActionPreference = 'Stop'
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path -LiteralPath $csc)) {
  throw "Classic .NET Framework C# compiler not found at $csc. Install .NET Framework 4.x (ships with Windows 10/11)."
}
$src = Join-Path $PSScriptRoot 'src'
$files = @('Paint.cs', 'Glide.cs', 'Pencil.cs', 'Recording.cs') | ForEach-Object { Join-Path $src $_ }
$outAbs = [System.IO.Path]::GetFullPath($Output)
$outDir = Split-Path -Parent $outAbs
if (-not (Test-Path -LiteralPath $outDir)) { New-Item -ItemType Directory -Force -Path $outDir | Out-Null }
& $csc /nologo /target:exe /platform:x64 /optimize+ /main:Paint "/out:$outAbs" `
  /r:System.Web.Extensions.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll @files
if ($LASTEXITCODE -ne 0) { throw "csc failed with exit code $LASTEXITCODE" }
if (-not $NoCopyHelper) {
  Copy-Item -LiteralPath (Join-Path $src 'paint.jsx') -Destination (Join-Path $outDir 'paint.jsx') -Force
}
Write-Host "Built $outAbs"
