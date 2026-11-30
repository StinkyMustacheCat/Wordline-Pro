param([switch]$Playback)

$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$work = Join-Path $root 'work\stability-0.35.0'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$bin = Join-Path $work 'probe'
New-Item -ItemType Directory -Force -Path $bin | Out-Null
Copy-Item -LiteralPath (Join-Path $root 'Wordline.Core.dll'),(Join-Path $root 'Wordline.Media.dll') -Destination $bin -Force
$probe = Join-Path $bin 'StabilityCheckpoint.exe'
& $compiler '/nologo' '/platform:x64' "/out:$probe" "/r:$bin\Wordline.Core.dll" "/r:$bin\Wordline.Media.dll" '/r:System.Web.Extensions.dll' (Join-Path $root 'tests\StabilityCheckpoint.cs')
if ($LASTEXITCODE -ne 0) { throw 'No se pudo compilar StabilityCheckpoint' }

& $probe $root $work
if ($LASTEXITCODE -ne 0) { throw 'Falló la prueba de sesión larga' }
& $probe $root $work dense
if ($LASTEXITCODE -ne 0) { throw 'Falló la prueba de montaje denso' }
if ($Playback) {
    & $probe $root $work play
    if ($LASTEXITCODE -ne 0) { throw 'Falló la prueba de reproducción prolongada' }
}
