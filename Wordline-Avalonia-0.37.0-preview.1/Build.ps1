param([string]$PythonPath)

$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$userSdk = Join-Path $env:USERPROFILE '.dotnet\dotnet.exe'
$dotnetPath = if (Test-Path -LiteralPath $userSdk) { $userSdk } else { (Get-Command dotnet).Source }
$publish = Join-Path $root 'work\publish\Wordline-Pro-0.37.0-Preview-1-win-x64'

& $dotnetPath publish (Join-Path $root 'src\Wordline.Avalonia') -c Release -r win-x64 --self-contained false -o $publish
if ($LASTEXITCODE -ne 0) { throw 'No se pudo compilar Wordline.' }
Copy-Item -LiteralPath (Join-Path $root 'Wordline-Software.cmd') -Destination $publish -Force

if ($PythonPath) {
    $python = (Resolve-Path -LiteralPath $PythonPath).Path
    $asr = Join-Path $publish 'runtime\asr'
    New-Item -ItemType Directory -Path $asr -Force | Out-Null
    & $python -c 'import py_compile,sys; assert sys.version_info[:2] == (3,11), "Se necesita Python 3.11"; py_compile.compile(sys.argv[1],cfile=sys.argv[2],dfile="wordline_asr.py",doraise=True)' (Join-Path $root 'src\ASR\wordline_asr.py') (Join-Path $asr 'wordline_asr.pyc')
    if ($LASTEXITCODE -ne 0) { throw 'No se pudo compilar el módulo de reconocimiento.' }
}
Write-Output $publish
