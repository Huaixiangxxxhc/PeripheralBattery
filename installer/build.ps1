$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$dist = Join-Path $root 'dist'
$appDir = Join-Path $dist 'app'

if (Test-Path -LiteralPath $appDir) { Remove-Item -LiteralPath $appDir -Recurse -Force }
if (-not (Test-Path -LiteralPath $dist)) { New-Item -ItemType Directory -Path $dist | Out-Null }

Push-Location $root
try {
    dotnet publish PeripheralBattery.csproj -c Release -r win-x64 --self-contained true `
        -p:PublishSingleFile=true `
        -p:EnableCompressionInSingleFile=true `
        -p:IncludeNativeLibrariesForSelfExtract=true `
        -p:DebugType=none `
        -o $appDir
    if ($LASTEXITCODE -ne 0) { throw 'dotnet publish failed' }

    $exe = Join-Path $appDir 'PeripheralBattery.exe'
    if (-not (Test-Path -LiteralPath $exe)) { throw 'published exe not found' }
    $mb = [math]::Round((Get-Item -LiteralPath $exe).Length / 1MB, 1)
    Write-Output "published app: $exe ($mb MB)"

    $iscc = Join-Path $env:LOCALAPPDATA 'Programs\Inno Setup 6\ISCC.exe'
    if (-not (Test-Path -LiteralPath $iscc)) {
        $iscc = 'C:\Program Files (x86)\Inno Setup 6\ISCC.exe'
    }
    if (-not (Test-Path -LiteralPath $iscc)) { throw 'ISCC.exe not found; install Inno Setup 6 first' }

    & $iscc (Join-Path $PSScriptRoot 'PeripheralBattery.iss')
    if ($LASTEXITCODE -ne 0) { throw 'ISCC failed' }
} finally {
    Pop-Location
}

Get-ChildItem -LiteralPath $dist -Filter 'PeripheralBattery-Setup-*.exe' | ForEach-Object {
    $size = [math]::Round($_.Length / 1MB, 1)
    Write-Output "installer: $($_.FullName) ($size MB)"
}
