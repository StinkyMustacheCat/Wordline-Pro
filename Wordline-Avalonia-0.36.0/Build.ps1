$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$userSdk = Join-Path $env:USERPROFILE '.dotnet\dotnet.exe'
$dotnetPath = if (Test-Path -LiteralPath $userSdk) { $userSdk } else { (Get-Command dotnet).Source }
$name = 'Wordline-Pro-0.36.0-Avalonia-Preview-win-x64'
$publish = Join-Path $root "work\publish\$name"
& $dotnetPath publish (Join-Path $root 'src\Wordline.Avalonia') -c Release -r win-x64 --self-contained false -o $publish
if ($LASTEXITCODE -ne 0) { throw 'No se pudo publicar Wordline.' }
foreach ($file in @('LEEME-0.36.0.txt', 'Wordline-Software.cmd')) {
    Copy-Item -LiteralPath (Join-Path $root $file) -Destination $publish -Force
}
Write-Output $publish
