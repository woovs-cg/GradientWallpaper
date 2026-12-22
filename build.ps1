param([string]$OutputDirectory = (Join-Path $PSScriptRoot 'dist'))

$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$compiler = Join-Path $framework 'csc.exe'
$output = [System.IO.Path]::GetFullPath($OutputDirectory)

if (-not [System.IO.File]::Exists($compiler)) {
    throw '.NET Framework 4.x compiler was not found.'
}

[System.IO.Directory]::CreateDirectory($output) | Out-Null
$sources = [System.IO.Directory]::GetFiles((Join-Path $root 'src'), '*.cs')
$resources = foreach ($kind in 'Locales', 'Flags') {
    foreach ($file in [System.IO.Directory]::GetFiles((Join-Path $root "assets\$kind"))) {
        '/resource:' + $file + ',' + $kind + '.' + [System.IO.Path]::GetFileName($file)
    }
}
$arguments = @(
    '/nologo', '/target:winexe', '/platform:anycpu', '/unsafe', '/optimize+', '/codepage:65001',
    '/r:System.Drawing.dll', '/r:System.Windows.Forms.dll', '/r:Accessibility.dll',
    ('/win32manifest:' + (Join-Path $root 'app.manifest')),
    ('/out:' + (Join-Path $output 'GradientWallpaper.exe'))
)
& $compiler @arguments @sources @resources
if ($LASTEXITCODE -ne 0) { throw "Compilation failed ($LASTEXITCODE)." }
