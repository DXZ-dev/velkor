# Publica Velkor autocontenido para x64, x86 y ARM64 en <Salida>\<rid>\Velkor.exe y crea el instalador
# <Salida>\instalador\Velkor-Setup-<versión>.exe (necesita Inno Setup 6).
#   .\build\publish.ps1                       → artifacts\
#   .\build\publish.ps1 -Salida artifacts\v2  → otra carpeta (si Velkor está abierto desde artifacts\, Windows bloquea el .exe)
param([string]$Salida = 'artifacts')
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$app  = Join-Path $root 'src\Velkor.App\Velkor.App.csproj'
$out  = if ([IO.Path]::IsPathRooted($Salida)) { $Salida } else { Join-Path $root $Salida }

dotnet test (Join-Path $root 'Velkor.slnx') -c Release
if ($LASTEXITCODE -ne 0) { throw 'Las pruebas fallaron; no se publica.' }

foreach ($rid in 'win-x64', 'win-x86', 'win-arm64') {
    Write-Host "Publicando $rid..."
    dotnet publish $app -p:PublishProfile=$rid "-p:PublishDir=$out\$rid\"
    if ($LASTEXITCODE -ne 0) { throw "Falló la publicación de $rid." }
    $exe = Join-Path $out "$rid\Velkor.exe"
    if (-not (Test-Path $exe)) { throw "No se encontró $exe" }
    '{0,-10} {1,8:N1} MB' -f $rid, ((Get-Item $exe).Length / 1MB)
}

# Instalador
$iscc = @("$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe", "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe", "$env:ProgramFiles\Inno Setup 6\ISCC.exe") |
    Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $iscc) { throw 'Falta Inno Setup 6 (winget install JRSoftware.InnoSetup) para crear el instalador.' }
$version = ([xml](Get-Content (Join-Path $root 'Directory.Build.props'))).Project.PropertyGroup.Version
Write-Host "Creando el instalador $version..."
& $iscc /Q "/DAppVersion=$version" "/DArtifacts=$out" (Join-Path $PSScriptRoot 'Velkor.iss')
if ($LASTEXITCODE -ne 0) { throw 'Falló el instalador.' }
$setup = Join-Path $out "instalador\Velkor-Setup-$version.exe"
'{0,-10} {1,8:N1} MB' -f 'instalador', ((Get-Item $setup).Length / 1MB)
