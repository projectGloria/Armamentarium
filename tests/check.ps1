
param([string]$InsidersDirectory, [switch]$CaptureWindows)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
& (Join-Path $root 'build.ps1') | Out-Null
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path -LiteralPath $compiler)) {
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe'
}

$sourceDirectories = @((Join-Path $root 'Brave'), (Join-Path $root 'VSCode'))
$sources = @(Join-Path $PSScriptRoot 'Smoke.cs')
$sources += Join-Path $root 'Program.cs'
$sources += Get-ChildItem -LiteralPath $sourceDirectories -Filter '*.cs' -File | Select-Object -ExpandProperty FullName
$out = Join-Path $root 'build\Smoke.exe'
$arguments = @(
    '/nologo', '/target:exe', '/main:BraveTweaker.Smoke', '/codepage:65001',
    '/r:System.Windows.Forms.dll', '/r:System.Drawing.dll', '/r:System.Web.Extensions.dll', '/r:Microsoft.CSharp.dll', '/r:Microsoft.VisualBasic.dll',
    '/r:System.IO.Compression.dll', '/r:System.IO.Compression.FileSystem.dll',
    "/out:$out", "/resource:$(Join-Path $root 'Brave\BraveTweaker.png'),BraveTweaker.png"
)
& $compiler @arguments @sources
if ($LASTEXITCODE -ne 0) { throw 'Could not compile smoke checks.' }

$runtimeArgs = @($InsidersDirectory)
if ($CaptureWindows) {
    $captures = Join-Path $root 'build\captures'
    New-Item -Path $captures -ItemType Directory -Force | Out-Null
    $runtimeArgs += $captures
}
& $out @runtimeArgs
if ($LASTEXITCODE -ne 0) { throw 'Armamentarium smoke checks failed.' }
