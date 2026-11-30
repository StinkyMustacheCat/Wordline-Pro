$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$app = $root
$work = Join-Path $root 'work\tests'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'

if (-not (Test-Path -LiteralPath (Join-Path $app 'Wordline.exe'))) { & (Join-Path $root 'Build.ps1') }
New-Item -ItemType Directory -Force -Path $work | Out-Null
Copy-Item -LiteralPath (Join-Path $app 'Wordline.Core.dll'),(Join-Path $app 'Wordline.Media.dll'),(Join-Path $app 'Wordline.exe') -Destination $work -Force

$sample = Join-Path $work 'voz-prueba.wav'
& (Join-Path $app 'runtime\ffmpeg.exe') -hide_banner -loglevel error -y -f lavfi -i 'sine=frequency=440:duration=2' -ar 48000 -ac 1 $sample
if ($LASTEXITCODE -ne 0) { throw 'No se pudo generar el audio de prueba' }

function CompileTest([string]$name, [string[]]$references) {
    $args = @('/nologo', '/target:exe', '/platform:x64', "/out:$(Join-Path $work "$name.exe")", "/reference:$(Join-Path $work 'Wordline.Core.dll')", "/reference:$(Join-Path $work 'Wordline.Media.dll')") + $references + @((Join-Path $root "tests\$name.cs"))
    & $compiler @args
    if ($LASTEXITCODE -ne 0) { throw "No se pudo compilar $name" }
}

CompileTest 'Checkpoint' @('/reference:System.Web.Extensions.dll')
CompileTest 'InteractionCheckpoint' @('/reference:System.Windows.Forms.dll', '/reference:System.Drawing.dll', '/reference:System.Web.Extensions.dll', "/reference:$(Join-Path $work 'Wordline.exe')")
CompileTest 'TranscriptCheckpoint' @('/reference:System.Web.Extensions.dll')
CompileTest 'SegmentExportCheckpoint' @('/reference:System.Web.Extensions.dll')
CompileTest 'EffectsCheckpoint' @('/reference:System.Web.Extensions.dll')
CompileTest 'AudioExportCheckpoint' @('/reference:System.Web.Extensions.dll')
CompileTest 'EmbeddedSubtitleCheckpoint' @('/reference:System.Web.Extensions.dll')
CompileTest 'WordFinderCheckpoint' @('/reference:System.Web.Extensions.dll')
CompileTest 'UiSmoke' @('/reference:System.Windows.Forms.dll', '/reference:System.Drawing.dll', '/reference:System.Web.Extensions.dll', "/reference:$(Join-Path $work 'Wordline.exe')")

& (Join-Path $work 'Checkpoint.exe') $app $sample $work
if ($LASTEXITCODE -ne 0) { throw 'Falló Checkpoint' }
& (Join-Path $work 'InteractionCheckpoint.exe') $app $sample
if ($LASTEXITCODE -ne 0) { throw 'Falló InteractionCheckpoint' }
& (Join-Path $work 'TranscriptCheckpoint.exe') $app $sample $work
if ($LASTEXITCODE -ne 0) { throw 'Falló TranscriptCheckpoint' }
& (Join-Path $work 'SegmentExportCheckpoint.exe') $app $sample $work
if ($LASTEXITCODE -ne 0) { throw 'Falló SegmentExportCheckpoint' }
& (Join-Path $work 'EffectsCheckpoint.exe') $app $sample $work
if ($LASTEXITCODE -ne 0) { throw 'Falló EffectsCheckpoint' }
& (Join-Path $work 'AudioExportCheckpoint.exe') $app $sample $work
if ($LASTEXITCODE -ne 0) { throw 'Falló AudioExportCheckpoint' }
& (Join-Path $work 'EmbeddedSubtitleCheckpoint.exe') $app $sample $work
if ($LASTEXITCODE -ne 0) { throw 'Falló EmbeddedSubtitleCheckpoint' }
& (Join-Path $work 'WordFinderCheckpoint.exe')
if ($LASTEXITCODE -ne 0) { throw 'Falló WordFinderCheckpoint' }
& (Join-Path $work 'UiSmoke.exe') (Join-Path $work 'wordline-ui.png') $sample $app
if ($LASTEXITCODE -ne 0) { throw 'Falló UiSmoke' }

Write-Output 'Pruebas Wordline completas.'
