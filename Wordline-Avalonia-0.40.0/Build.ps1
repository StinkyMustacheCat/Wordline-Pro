param(
    [string]$PythonPath,
    [switch]$SelfContained
)

$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$userSdk = Join-Path $env:USERPROFILE '.dotnet\dotnet.exe'
$dotnet = if (Test-Path -LiteralPath $userSdk) { $userSdk } else { (Get-Command dotnet).Source }
$name = 'Wordline-Pro-0.40.0-win-x64'
if ($SelfContained) { $name += '-autocontenido' }
$publish = Join-Path $root "work\publish\$name"
$includeRuntime = $SelfContained.IsPresent.ToString().ToLowerInvariant()

& $dotnet publish (Join-Path $root 'src\Wordline.Avalonia') -c Release -r win-x64 --self-contained $includeRuntime -o $publish
if ($LASTEXITCODE -ne 0) { throw 'No se pudo compilar Wordline.' }
foreach ($file in @('LEEME-0.40.0.txt', 'Wordline-Software.cmd')) {
    Copy-Item -LiteralPath (Join-Path $root $file) -Destination $publish -Force
}

if ($PythonPath) {
    $python = (Resolve-Path -LiteralPath $PythonPath).Path
    $asr = Join-Path $publish 'runtime\asr'
    New-Item -ItemType Directory -Path $asr -Force | Out-Null
    & $python -c 'import py_compile,sys; assert sys.version_info[:2] == (3,11), "Se necesita Python 3.11"; py_compile.compile(sys.argv[1],cfile=sys.argv[2],dfile="wordline_asr.py",doraise=True)' (Join-Path $root 'src\ASR\wordline_asr.py') (Join-Path $asr 'wordline_asr.pyc')
    if ($LASTEXITCODE -ne 0) { throw 'No se pudo compilar el módulo de transcripción.' }
}

Write-Output $publish
