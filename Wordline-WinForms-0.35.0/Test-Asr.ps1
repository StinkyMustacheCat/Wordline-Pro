$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$work = Join-Path $root 'work\tests'
New-Item -ItemType Directory -Force -Path $work | Out-Null
& (Join-Path $root 'Build.ps1')
Copy-Item -LiteralPath (Join-Path $root 'Wordline.Core.dll'),(Join-Path $root 'Wordline.Media.dll'),(Join-Path $root 'Wordline.exe') -Destination $work -Force
$speech = Join-Path $root 'tests\fixtures\speech-es.wav'
if (-not (Test-Path -LiteralPath $speech)) { throw 'Falta el audio de prueba de voz' }
& $compiler '/nologo' '/target:exe' '/platform:x64' "/out:$(Join-Path $work 'AsrCheckpoint.exe')" '/reference:System.Web.Extensions.dll' "/reference:$(Join-Path $work 'Wordline.Core.dll')" "/reference:$(Join-Path $work 'Wordline.Media.dll')" "/reference:$(Join-Path $work 'Wordline.exe')" (Join-Path $root 'tests\AsrCheckpoint.cs')
if ($LASTEXITCODE -ne 0) { throw 'No se pudo compilar AsrCheckpoint' }
$tone = Join-Path $work 'asr-tone.wav'
& (Join-Path $root 'runtime\ffmpeg.exe') -hide_banner -loglevel error -y -f lavfi -i 'sine=frequency=440:duration=2' -ar 48000 -ac 1 $tone
if ($LASTEXITCODE -ne 0) { throw 'No se pudo crear el tono de prueba' }
& (Join-Path $work 'AsrCheckpoint.exe') $root $speech $tone
if ($LASTEXITCODE -ne 0) { throw 'Falló AsrCheckpoint' }
