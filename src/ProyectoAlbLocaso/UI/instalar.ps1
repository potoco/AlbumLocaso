# Forzar que el script se detenga ante cualquier error
$ErrorActionPreference = "Stop"

# --- CONFIGURACIÓN ---
$poolName       = "albumkra"   # <-- Cambialo por el nombre del AppPool
$targetDir      = "C:\inetpub\albumkra\" # <-- La ruta física de tu web en el IIS
$zipFilePath    = "C:\instaladores\DesplegarWebapps\albumkra\ab.zip" # <-- Pasale el ZIP que generaste

# Archivos o extensiones que NO querés que se borren bajo ningún concepto
$excludeList    = @("*.db", "appsettings.json", "appsettings.Development.json")
$albumDir       = Join-Path $targetDir "wwwroot\Album"
# ---------------------

# 1. Importar módulo de IIS (requiere ejecutar PowerShell como Administrador)
Import-Module WebAdministration
$poolStopped = $false

try {
    # El ZIP de publicar.ps1 no debe contener datos locales de Album.
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $archive = [System.IO.Compression.ZipFile]::OpenRead($zipFilePath)
    try {
        foreach ($entry in $archive.Entries) {
            $entryPath = $entry.FullName.Replace('\', '/').TrimStart('/')
            if ($entryPath -match '^(?i:wwwroot/Album)(/|$)') {
                throw "El ZIP contiene wwwroot/Album y podría sobrescribir datos locales."
            }
        }
    }
    finally {
        $archive.Dispose()
    }

    # 2. Detener el Application Pool para liberar los archivos (incluyendo SQLite)
    Write-Host "🛑 Deteniendo el Application Pool: $poolName..." -ForegroundColor Yellow
    Stop-WebAppPool -Name $poolName
    $poolStopped = $true
    
    # Esperar unos segundos a que los procesos de .NET (w3wp.exe) mueran del todo
    Start-Sleep -Seconds 3
    
    # 3. Limpiar archivos, conservando Album y las excepciones.
    Write-Host "🧹 Limpiando carpeta destino (guardando configuraciones y base de datos)..." -ForegroundColor Cyan

    $albumPrefix = $albumDir.TrimEnd('\') + '\'
    $filesToDelete = Get-ChildItem -LiteralPath $targetDir -Recurse -Force -File
    foreach ($item in $filesToDelete) {
        if ($item.FullName.StartsWith($albumPrefix, [StringComparison]::OrdinalIgnoreCase)) {
            continue
        }
        $excluded = $false
        foreach ($pattern in $excludeList) {
            if ($item.Name -like $pattern) {
                $excluded = $true
                break
            }
        }
        if (-not $excluded) {
            Remove-Item -LiteralPath $item.FullName -Force
        }
    }

    # Eliminar sólo carpetas vacías; nunca tocar Album ni sus subcarpetas.
    $dirsToDelete = Get-ChildItem -LiteralPath $targetDir -Recurse -Force -Directory |
        Sort-Object { $_.FullName.Length } -Descending
    foreach ($dir in $dirsToDelete) {
        if ($dir.FullName.Equals($albumDir.TrimEnd('\'), [StringComparison]::OrdinalIgnoreCase) -or
            $dir.FullName.StartsWith($albumPrefix, [StringComparison]::OrdinalIgnoreCase)) {
            continue
        }
        if (-not (Get-ChildItem -LiteralPath $dir.FullName -Force | Select-Object -First 1)) {
            Remove-Item -LiteralPath $dir.FullName -Force
        }
    }
    
    # 4. Descomprimir el nuevo ZIP
    Write-Host "🗜️ Descomprimiendo el nuevo paquete en $targetDir..." -ForegroundColor Green
    Expand-Archive -Path $zipFilePath -DestinationPath $targetDir -Force

    # Crear Album sólo en la primera instalación y dar escritura al AppPool.
    if (-not (Test-Path -LiteralPath $albumDir -PathType Container)) {
        New-Item -ItemType Directory -Path $albumDir -Force | Out-Null
        $appPoolIdentity = "IIS AppPool\$poolName"
        & icacls.exe $albumDir /grant "${appPoolIdentity}:(OI)(CI)M" | Out-Null
        if ($LASTEXITCODE -ne 0) {
            throw "No se pudo conceder permiso de escritura a $appPoolIdentity en $albumDir."
        }
    }
    
    Write-Host "✨ Contenido actualizado con éxito." -ForegroundColor Green

}
catch {
    Write-Host "`n[ERROR] 🛑 Algo falló durante el despliegue: $($_.Exception.Message)" -ForegroundColor Red
    throw
}
finally {
    # 5. Volver a levantar el Pool si se detuvo para el despliegue.
    if ($poolStopped) {
        Write-Host "🚀 Iniciando el Application Pool: $poolName..." -ForegroundColor Green
        Start-WebAppPool -Name $poolName
    }
}
