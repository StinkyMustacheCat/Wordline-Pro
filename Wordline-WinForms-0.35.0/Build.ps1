$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$output = $root

if (-not (Test-Path -LiteralPath $compiler)) { throw "No se encontró el compilador de .NET Framework: $compiler" }
foreach ($name in @('ffmpeg.exe', 'ffprobe.exe')) {
    $runtimeFile = Join-Path $root "runtime\$name"
    if (-not (Test-Path -LiteralPath $runtimeFile)) { throw "Falta el runtime local: $runtimeFile" }
}
$python = Join-Path $root 'runtime\python\python.exe'
if (-not (Test-Path -LiteralPath $python)) { throw "Falta el motor Python local: $python" }
$asrSource = Join-Path $root 'src\ASR\wordline_asr.py'
$asrBinary = Join-Path $root 'runtime\asr\wordline_asr.pyc'
New-Item -ItemType Directory -Force -Path (Split-Path $asrBinary) | Out-Null
& $python -c 'import py_compile,sys; py_compile.compile(sys.argv[1], cfile=sys.argv[2], doraise=True)' $asrSource $asrBinary
if ($LASTEXITCODE -ne 0) { throw 'Falló la compilación del motor de transcripción.' }

function Compile([string]$label, [string[]]$arguments) {
    & $compiler @arguments
    if ($LASTEXITCODE -ne 0) { throw "Falló la compilación de $label" }
}

$core = Join-Path $output 'Wordline.Core.dll'
$media = Join-Path $output 'Wordline.Media.dll'
$exe = Join-Path $output 'Wordline.exe'

Compile 'núcleo de edición' @(
    '/nologo', '/target:library', '/platform:x64', '/optimize+',
    '/reference:System.Web.Extensions.dll', "/out:$core",
    (Join-Path $root 'src\Core\Core.cs'),
    (Join-Path $root 'src\Core\InteractionMath.cs'),
    (Join-Path $root 'src\Core\WaveformEditing.cs'),
    (Join-Path $root 'src\Core\AudioEffects.cs'),
    (Join-Path $root 'src\Core\Markers.cs'),
    (Join-Path $root 'src\Core\Transcript.cs'),
    (Join-Path $root 'src\Core\TranscriptExport.cs'),
    (Join-Path $root 'src\Core\TranscriptImport.cs'),
    (Join-Path $root 'src\Core\WordFinder.cs'),
    (Join-Path $root 'src\Core\Cleanup.cs')
)

Compile 'servicios de audio' @(
    '/nologo', '/target:library', '/platform:x64', '/optimize+',
    '/reference:System.Web.Extensions.dll', "/reference:$core", "/out:$media",
    (Join-Path $root 'src\Media\MediaProcess.cs'),
    (Join-Path $root 'src\Media\AudioServices.cs'),
    (Join-Path $root 'src\Media\EmbeddedSubtitleImport.cs'),
    (Join-Path $root 'src\Media\AudioPlayback.cs'),
    (Join-Path $root 'src\Media\AudioCapture.cs'),
    (Join-Path $root 'src\Media\AudioCleanup.cs')
)

Compile 'Wordline' @(
    '/nologo', '/target:winexe', '/platform:x64', '/optimize+',
    '/reference:System.Windows.Forms.dll', '/reference:System.Drawing.dll',
    "/reference:$(Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\WPF\UIAutomationClient.dll')",
    "/reference:$(Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\WPF\UIAutomationTypes.dll')",
    '/reference:System.Web.Extensions.dll', "/reference:$core", "/reference:$media",
    "/win32icon:$(Join-Path $root 'assets\Wordline.ico')", "/out:$exe",
    (Join-Path $root 'src\UI\App.cs'),
    (Join-Path $root 'src\UI\WaveformTimeline.cs'),
    (Join-Path $root 'src\UI\EffectsWorkspace.cs'),
    (Join-Path $root 'src\UI\MediaWorkspace.cs'),
    (Join-Path $root 'src\UI\TextTimeline.cs'),
    (Join-Path $root 'src\UI\VoiceAnalysis.cs'),
    (Join-Path $root 'src\UI\VoiceWorkspace.cs'),
    (Join-Path $root 'src\UI\RecorderGadget.cs'),
    (Join-Path $root 'src\UI\DictationTarget.cs'),
    (Join-Path $root 'src\UI\DictationWorkspace.cs'),
    (Join-Path $root 'src\UI\WordFinderWorkspace.cs')
)

Write-Output "Wordline listo: $exe"
