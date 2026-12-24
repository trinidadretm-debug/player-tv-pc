<#
Compila Player TV PC y genera Output_Installer\PlayerTvPC_Setup_v<versión>.exe (incluye .NET: no hay que instalar nada más).
Cada ejecución sube el último número de version.txt; con -SameVersion se repite la versión actual.
Si la app está instalada en este equipo, también la actualiza (y la cierra si está abierta).
#>
param([switch]$SameVersion)
$ErrorActionPreference = "Stop"

$root = Split-Path $PSScriptRoot -Parent
$env:DOTNET_CLI_HOME = "$root\.dotnet_home"
$env:NUGET_PACKAGES = "$root\.nuget"

function Invoke-Dotnet {
    & dotnet @args
    if ($LASTEXITCODE -ne 0) { throw "Falló: dotnet $args" }
}

$versionFile = "$root\version.txt"
$version = (Get-Content $versionFile -Raw).Trim()
if (-not $SameVersion) {
    $parts = $version.Split('.')
    $parts[2] = [string]([int]$parts[2] + 1)
    $version = $parts -join '.'
    Set-Content -Path $versionFile -Value $version -Encoding ASCII
}
Write-Host "=== Versión $version ==="

# La firma es opcional: usa el certificado del almacén del usuario, si existe
$signtool = Get-ChildItem "${env:ProgramFiles(x86)}\Windows Kits\10\bin\*\x64\signtool.exe" -ErrorAction SilentlyContinue |
    Sort-Object FullName -Descending | Select-Object -First 1 -ExpandProperty FullName
$cert = Get-ChildItem Cert:\CurrentUser\My -CodeSigningCert |
    Where-Object { $_.Subject -like "CN=Player TV PC*" -and $_.HasPrivateKey -and $_.NotAfter -gt (Get-Date) } |
    Sort-Object NotAfter -Descending | Select-Object -First 1
function Set-Signature([string]$Description, [string[]]$Files) {
    if (-not $signtool -or -not $cert) { Write-Host "Aviso: sin certificado o signtool, no se firma."; return }
    & $signtool sign /q /sha1 $cert.Thumbprint /fd SHA256 /d $Description @Files
    if ($LASTEXITCODE -ne 0) { throw "No se pudo firmar: $Files" }
}

Write-Host "=== 1. App y desinstalador (con .NET incluido) ==="
# Carpeta nueva en cada compilación: así no se cuelan archivos de versiones anteriores ni datos locales
$payload = "$root\bin\Payload"
$uninstallOut = "$root\bin\UninstallPublish"
foreach ($dir in $payload, $uninstallOut) { if (Test-Path $dir) { Remove-Item $dir -Recurse -Force } }
$publish = @('-c', 'Release', '-r', 'win-x64', '--self-contained', 'true', '-p:SatelliteResourceLanguages=es', '-p:DebugType=none', '-v', 'q', '--nologo')
Invoke-Dotnet publish "$root\PlayerTvPC.csproj" @publish -o $payload
Invoke-Dotnet publish "$root\Installer\Uninstall\Uninstall.csproj" @publish -o $uninstallOut

# El desinstalador comparte el .NET de la app
foreach ($name in 'Uninstall.exe', 'Uninstall.dll', 'Uninstall.deps.json', 'Uninstall.runtimeconfig.json') {
    Copy-Item "$uninstallOut\$name" $payload
}
foreach ($arch in 'win-x86', 'win-arm64') {
    if (Test-Path "$payload\libvlc\$arch") { Remove-Item "$payload\libvlc\$arch" -Recurse -Force }
}
Set-Signature "Player TV PC" @("$payload\PlayerTvPC.exe", "$payload\PlayerTvPC.dll", "$payload\Uninstall.exe", "$payload\Uninstall.dll")

Write-Host "=== 2. Instalador ==="
Add-Type -AssemblyName System.IO.Compression.FileSystem
$zip = "$root\Installer\Setup\pkg_payload.zip"
if (Test-Path $zip) { Remove-Item $zip -Force }
[System.IO.Compression.ZipFile]::CreateFromDirectory($payload, $zip, [System.IO.Compression.CompressionLevel]::Optimal, $false)

$output = "$root\Output_Installer"
Invoke-Dotnet publish "$root\Installer\Setup\Setup.csproj" -c Release -v q --nologo -o $output
$setup = Get-Item "$output\PlayerTvPC_Setup_v$version.exe"
Set-Signature "Player TV PC Setup" @($setup.FullName)
Get-ChildItem $output -Filter "PlayerTvPC_Setup_v*" | Where-Object { $_.Name -ne $setup.Name } | Remove-Item -Force

$installed = Join-Path $env:LOCALAPPDATA "Programs\PlayerTvPC"
if (Test-Path "$installed\PlayerTvPC.exe") {
    Write-Host "=== 3. Actualizando la app instalada en este equipo ==="
    Get-Process PlayerTvPC -ErrorAction SilentlyContinue | Stop-Process -Force
    Start-Sleep -Milliseconds 800

    $files = @(Get-ChildItem $payload -Recurse -File | ForEach-Object { $_.FullName.Substring($payload.Length + 1) }) + 'install_manifest.txt'
    $manifest = "$installed\install_manifest.txt"
    $previous = @(if (Test-Path $manifest) { Get-Content $manifest -Encoding UTF8 })
    Copy-Item "$payload\*" $installed -Recurse -Force
    # Retirar solo lo que instaló una versión anterior y ya no se usa
    foreach ($old in $previous | Where-Object { $_ -and $_ -notmatch '\.\.|:' -and $files -notcontains $_ }) {
        if (Test-Path -LiteralPath "$installed\$old") { Remove-Item -LiteralPath "$installed\$old" -Force }
    }
    [System.IO.File]::WriteAllLines($manifest, $files)

    $key = "HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\PlayerTvPC"
    if (Test-Path $key) { Set-ItemProperty $key DisplayVersion $version }
}

Write-Host "Listo: $($setup.FullName) ($([math]::Round($setup.Length / 1MB)) MB)"
