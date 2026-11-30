param(
    [Parameter(Mandatory = $true)][string]$Audio,
    [Parameter(Mandatory = $true)][string]$Reference
)
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$audioFile = (Resolve-Path -LiteralPath $Audio).Path
$referenceFile = (Resolve-Path -LiteralPath $Reference).Path
$python = Join-Path $root 'runtime\python\python.exe'
$engine = Join-Path $root 'runtime\asr\wordline_asr.pyc'
$model = Join-Path $root 'runtime\models\asr'
$destination = Join-Path $root 'work\measure'
New-Item -ItemType Directory -Force -Path $destination | Out-Null
$prediction = Join-Path $destination ("prediction-" + [Guid]::NewGuid().ToString('N') + '.json')
& $python $engine --input $audioFile --output $prediction --model $model --language es
if ($LASTEXITCODE -ne 0) { throw 'Falló el reconocimiento del audio de medición.' }
& $python (Join-Path $root 'tests\measure_asr.py') --prediction $prediction --reference $referenceFile
if ($LASTEXITCODE -ne 0) { throw 'No se pudo calcular la medición.' }
Write-Output "Resultado bruto conservado en: $prediction"
