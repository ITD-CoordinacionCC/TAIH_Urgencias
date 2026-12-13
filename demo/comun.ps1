# Funciones compartidas por los scripts de la demo integrada. Se carga con:  . "$PSScriptRoot/comun.ps1"
$ErrorActionPreference = 'Stop'

$Script:Raiz      = Split-Path $PSScriptRoot -Parent
$Script:EnvDemo   = Join-Path $PSScriptRoot '.env.demo'
$Script:Secretos  = Join-Path $PSScriptRoot 'secretos'
$Script:UrlSeg    = 'http://localhost:5089'
$Script:ArgsCompose = @('--env-file', '.env', '--env-file', 'demo/.env.demo',
                        '-f', 'docker-compose.yml', '-f', 'docker-compose.demo.yml')

Set-Location $Script:Raiz

function Invoke-Compose {
    docker compose @Script:ArgsCompose @args
    if ($LASTEXITCODE -ne 0) { throw "Falló: docker compose $($args -join ' ')" }
}

function Read-EnvDemo {
    $valores = [ordered]@{}
    if (Test-Path $Script:EnvDemo) {
        foreach ($linea in Get-Content $Script:EnvDemo) {
            if ($linea -match '^\s*([A-Za-z_][A-Za-z0-9_]*)=(.*)$') { $valores[$Matches[1]] = $Matches[2] }
        }
    }
    return $valores
}

function Write-EnvDemo([System.Collections.IDictionary]$valores) {
    $lineas = @(
        '# Generado por demo/preparar-demo.ps1 para la demo integrada. NO se sube a git (está en .gitignore).',
        '# Contiene contraseñas y secretos de prueba de esta máquina; no lo compartas por chat ni correo.'
    ) + ($valores.GetEnumerator() | ForEach-Object { "$($_.Key)=$($_.Value)" })
    Set-Content -Path $Script:EnvDemo -Value $lineas -Encoding utf8NoBOM
}

function New-Secreto([int]$bytes = 24) {
    # Hexadecimal: sirve igual en PostgreSQL, cadenas de conexión y JSON sin escapar nada.
    $b = [byte[]]::new($bytes)
    [Security.Cryptography.RandomNumberGenerator]::Fill($b)
    return [Convert]::ToHexString($b).ToLowerInvariant()
}

function Wait-Url([string]$url, [int]$segundos = 180) {
    $limite = (Get-Date).AddSeconds($segundos)
    while ((Get-Date) -lt $limite) {
        try {
            $r = Invoke-WebRequest $url -TimeoutSec 5 -SkipHttpErrorCheck
            if ($r.StatusCode -eq 200) { return }
        } catch { }
        Start-Sleep -Seconds 3
    }
    throw "No respondió $url después de $segundos s. Revisa: pwsh demo/demo.ps1 logs"
}

function Get-TokenAdmin {
    $v = Read-EnvDemo
    $cuerpo = @{ nombreUsuario = $v.BOOTSTRAP_ADMIN_USUARIO; password = $v.BOOTSTRAP_ADMIN_PASSWORD } | ConvertTo-Json
    $r = Invoke-WebRequest "$Script:UrlSeg/api/auth/login" -Method Post -ContentType 'application/json' -Body $cuerpo -SkipHttpErrorCheck
    if ($r.StatusCode -ne 200) { throw "No se pudo iniciar sesión como administrador de Seguridad ($($r.StatusCode))." }
    return ($r.Content | ConvertFrom-Json).data.attributes.accessToken
}
