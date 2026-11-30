param()
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$exe = Join-Path $root 'Wordline.exe'
$icon = Join-Path $root 'Wordline-Project.ico'
if (-not (Test-Path -LiteralPath $exe -PathType Leaf)) { throw 'Falta Wordline.exe en esta carpeta.' }
if (-not (Test-Path -LiteralPath $icon -PathType Leaf)) { throw 'Falta Wordline-Project.ico en esta carpeta.' }

# Asociación opcional por usuario. No necesita permisos de administrador.
$classes = 'HKCU:\Software\Classes'
$extension = Join-Path $classes '.wordline'
$kind = Join-Path $classes 'WordlinePro.Project'
if (Test-Path -LiteralPath $extension) {
    $current = (Get-Item -LiteralPath $extension).GetValue('')
    if ($current -and $current -ne 'WordlinePro.Project') { throw "La extensión .wordline ya pertenece a $current; no se sustituyó." }
}
New-Item -Path $extension -Force | Out-Null
Set-Item -Path $extension -Value 'WordlinePro.Project'
New-Item -Path $kind -Force | Out-Null
Set-Item -Path $kind -Value 'Proyecto Wordline Pro'
$iconKey = Join-Path $kind 'DefaultIcon'
New-Item -Path $iconKey -Force | Out-Null
Set-Item -Path $iconKey -Value ('"' + $icon + '",0')
$openKey = Join-Path $kind 'shell\open\command'
New-Item -Path $openKey -Force | Out-Null
Set-Item -Path $openKey -Value ('"' + $exe + '" "%1"')
Write-Output 'Asociación .wordline registrada para este usuario. Mantén esta carpeta en su ubicación actual.'
