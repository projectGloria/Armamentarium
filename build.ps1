
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path -LiteralPath $compiler)) {
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe'
}
if (-not (Test-Path -LiteralPath $compiler)) {
    throw 'The .NET Framework 4.x C# compiler is required.'
}

$outputDir = Join-Path $root 'build'
New-Item -Path $outputDir -ItemType Directory -Force | Out-Null
$output = Join-Path $outputDir 'Armamentarium.exe'
$sourceDirectories = @((Join-Path $root 'Brave'), (Join-Path $root 'VSCode'))
$sources = @(Join-Path $root 'Program.cs')
$sources += Get-ChildItem -LiteralPath $sourceDirectories -Filter '*.cs' -File |
    Sort-Object FullName | Select-Object -ExpandProperty FullName
$arguments = @(
    '/nologo', '/target:winexe', '/optimize+', '/platform:anycpu', '/codepage:65001',
    '/r:System.Windows.Forms.dll', '/r:System.Drawing.dll', '/r:System.Web.Extensions.dll', '/r:Microsoft.CSharp.dll', '/r:Microsoft.VisualBasic.dll',
    "/out:$output", "/win32manifest:$(Join-Path $root 'app.manifest')",
    "/resource:$(Join-Path $root 'Brave\BraveTweaker.png'),BraveTweaker.png"
)
& $compiler @arguments @sources
if ($LASTEXITCODE -ne 0) { throw "Compilation failed with exit code $LASTEXITCODE." }
Write-Output $output
