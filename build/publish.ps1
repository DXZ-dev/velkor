# Publica Velkor autocontenido para x64, x86 y ARM64 en artifacts\<rid>\Velkor.exe
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$app  = Join-Path $root 'src\Velkor.App\Velkor.App.csproj'

dotnet test (Join-Path $root 'Velkor.slnx') -c Release
if ($LASTEXITCODE -ne 0) { throw 'Las pruebas fallaron; no se publica.' }

foreach ($rid in 'win-x64', 'win-x86', 'win-arm64') {
    Write-Host "Publicando $rid..."
    dotnet publish $app -p:PublishProfile=$rid
    if ($LASTEXITCODE -ne 0) { throw "Falló la publicación de $rid." }
    $exe = Join-Path $root "artifacts\$rid\Velkor.exe"
    if (-not (Test-Path $exe)) { throw "No se encontró $exe" }
    '{0,-10} {1,8:N1} MB' -f $rid, ((Get-Item $exe).Length / 1MB)
}
