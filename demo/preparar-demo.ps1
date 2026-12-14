#Requires -Version 7
<#
.SYNOPSIS
    Prepara y levanta la demo integrada: Urgencias + Seguridad, Trabajo Social, Imagenología, Farmacia,
    Almacén, Quirófano, Expediente, Banco de Sangre y Piso en esta máquina. Se puede volver a ejecutar: lo que ya existe se respeta.
.DESCRIPTION
    1. Revisa requisitos (Docker, submódulos, .env de Urgencias).
    2. Genera demo/.env.demo con contraseñas aleatorias y la llave RS256 de la Seguridad local.
    3. Levanta Seguridad y da de alta roles, usuarios de prueba y las aplicaciones (urg-backend, qx-web).
    4. Crea en SQL Server las bases de Trabajo Social y Banco de Sangre con los scripts de sus equipos,
       y da de alta en Trabajo Social a la paciente de prueba que siembra Expediente.
    5. Levanta todo.
    Nada de esto se sube a git: demo/.env.demo y demo/secretos/ están en .gitignore.
.EXAMPLE
    pwsh demo/preparar-demo.ps1
#>
param([switch]$SinConstruir)

. "$PSScriptRoot/comun.ps1"

# ------------------------------------------------------------------ 1. Requisitos
Write-Host "`n[1/5] Revisando requisitos..." -ForegroundColor Cyan
docker info *> $null
if ($LASTEXITCODE -ne 0) { throw 'Docker no está corriendo. Abre Docker Desktop y espera a que diga "Engine running".' }

$submodulos = 'seguridad', 'trabajo-social', 'imagenologia', 'farmacia', 'almacen', 'quirofano', 'expediente', 'banco-sangre', 'piso'
$faltan = $submodulos | Where-Object { -not (Get-ChildItem "modulos/$_" -ErrorAction SilentlyContinue) }
if ($faltan) {
    throw "Faltan los submódulos: $($faltan -join ', '). Ejecuta:  git submodule update --init --recursive"
}
if (-not (Test-Path '.env')) { throw 'Falta el .env de Urgencias (copia .env.example a .env y llena los valores de Mongo).' }

# ------------------------------------------------------------------ 2. Secretos locales
Write-Host "[2/5] Preparando secretos locales (demo/.env.demo y demo/secretos)..." -ForegroundColor Cyan
New-Item -ItemType Directory -Force $Script:Secretos | Out-Null

$pem = Join-Path $Script:Secretos 'jwt-privada.pem'
if (-not (Test-Path $pem)) {
    $rsa = [Security.Cryptography.RSA]::Create(3072)
    Set-Content $pem $rsa.ExportPkcs8PrivateKeyPem() -Encoding ascii -NoNewline
    $rsa.Dispose()
    Write-Host "  Llave RS256 de la Seguridad local creada."
}

$v = Read-EnvDemo
$porOmision = [ordered]@{
    # Seguridad
    POSTGRES_PASSWORD             = { New-Secreto }
    REPLICACION_PASSWORD          = { New-Secreto }
    APP_DB_PASSWORD               = { New-Secreto }
    BOOTSTRAP_ADMIN_USUARIO       = { 'admin.seg' }
    BOOTSTRAP_ADMIN_PERSONAL_UUID = { [guid]::NewGuid().ToString() }
    BOOTSTRAP_ADMIN_PASSWORD      = { New-Secreto 16 }
    # Almacén
    ALMACEN_ADMIN_PASSWORD        = { New-Secreto }
    ALMACEN_LECTOR_PASSWORD       = { New-Secreto }
    ALMACEN_ESCRITOR_PASSWORD     = { New-Secreto }
    ALMACEN_REPLICA_PASSWORD      = { New-Secreto }
    ALMACEN_BASE_APLICACION       = { 'hsp_almacen' }
    # Quirófano
    QX_DB_USUARIO                 = { 'quirofano_admin' }
    QX_DB_PASSWORD                = { New-Secreto }
    QX_DB_API_USUARIO             = { 'quirofano_api' }
    QX_DB_API_PASSWORD            = { New-Secreto }
    REPLICACION_USUARIO           = { 'replicador' }
    QX_SEGURIDAD_URL              = { 'http://seguridad:8080' }
    QX_SEGURIDAD_CLIENT_SECRET    = { 'pendiente' }
    # Urgencias (cliente de servicio en la Seguridad local)
    URG_CLIENT_SECRET             = { 'pendiente' }
    # Usuarios de prueba de Urgencias en la Seguridad local
    DEMO_PASSWORD_RECEPCION       = { New-Secreto 12 }
    DEMO_PASSWORD_ENFERMERIA      = { New-Secreto 12 }
    DEMO_PASSWORD_MEDICO          = { New-Secreto 12 }
    # Banco de Sangre (usuario de aplicación en su base BancoSangreDb)
    BANCO_APP_PASSWORD            = { New-Secreto }
    # Piso: su compose la exige aunque en la demo usa el SQL Server compartido.
    PISO_SQL_PASSWORD             = { 'Admin_TAIH_2026!' }
}
foreach ($clave in $porOmision.Keys) {
    if (-not $v.Contains($clave) -or [string]::IsNullOrWhiteSpace($v[$clave])) { $v[$clave] = & $porOmision[$clave] }
}
Write-EnvDemo $v

# ------------------------------------------------------------------ 3. Seguridad local
Write-Host "[3/5] Levantando la Seguridad local..." -ForegroundColor Cyan
[string[]]$construir = if ($SinConstruir) { @() } else { @('--build') }
Invoke-Compose up -d @construir seguridad
Wait-Url "$Script:UrlSeg/.well-known/openid-configuration" 240
$token = Get-TokenAdmin
$cabeceras = @{ Authorization = "Bearer $token" }

# Roles: se reutiliza el script del equipo de Seguridad (salta los que ya existen).
$claveAdmin = ConvertTo-SecureString $v.BOOTSTRAP_ADMIN_PASSWORD -AsPlainText -Force
& "$Script:Raiz/modulos/seguridad/scripts/crear-roles.ps1" -Url $Script:UrlSeg -Usuario $v.BOOTSTRAP_ADMIN_USUARIO -Password $claveAdmin

# Usuarios de prueba (mismos personalUuid que el acceso de desarrollo del front).
$usuarios = @(
    @{ nombre = 'urg.recepcion';  uuid = '6f1d2c3b-0a4e-4b5f-8c6d-7e8f9a0b1c21'; codigo = 'RECEPCIONISTA'; clave = 'DEMO_PASSWORD_RECEPCION' },
    @{ nombre = 'urg.enfermeria'; uuid = '6f1d2c3b-0a4e-4b5f-8c6d-7e8f9a0b1c22'; codigo = 'ENFERMERO';     clave = 'DEMO_PASSWORD_ENFERMERIA' },
    @{ nombre = 'urg.medico';     uuid = '6f1d2c3b-0a4e-4b5f-8c6d-7e8f9a0b1c23'; codigo = 'MEDICO';        clave = 'DEMO_PASSWORD_MEDICO' }
)
foreach ($u in $usuarios) {
    $cuerpo = @{
        personalUuid  = $u.uuid
        nombreUsuario = $u.nombre
        password      = $v[$u.clave]
        roles         = @(@{ modulo = 'URG'; codigo = $u.codigo })
    } | ConvertTo-Json -Depth 4
    $r = Invoke-WebRequest "$Script:UrlSeg/api/usuarios" -Method Post -Headers $cabeceras -ContentType 'application/json' -Body $cuerpo -SkipHttpErrorCheck
    switch ($r.StatusCode) {
        201     { Write-Host "  Usuario $($u.nombre) creado." }
        409     { Write-Host "  Usuario $($u.nombre) ya existía." }
        default { throw "No se pudo crear $($u.nombre) ($($r.StatusCode)): $($r.Content)" }
    }
}

# Aplicaciones con tokens de servicio. El secreto solo se ve una vez: se guarda en demo/.env.demo.
function Register-Aplicacion([string]$clientId, [string]$nombre, [string]$modulo, [string]$variable) {
    $actual = Read-EnvDemo
    if ($actual[$variable] -and $actual[$variable] -ne 'pendiente') {
        Write-Host "  Aplicación $clientId ya registrada."
        return
    }
    $cuerpo = @{
        clientId = $clientId; nombre = $nombre; modulo = $modulo; tipo = 'CONFIDENCIAL'
        permiteClientCredentials = $true; permiteAuthorizationCode = $false
        urisRetorno = @(); urisCierreSesion = @(); urlInicio = $null
    } | ConvertTo-Json
    $r = Invoke-WebRequest "$Script:UrlSeg/api/aplicaciones" -Method Post -Headers $cabeceras -ContentType 'application/json' -Body $cuerpo -SkipHttpErrorCheck
    if ($r.StatusCode -eq 409) {
        # Ya existía pero perdimos el secreto: se rota para obtener uno nuevo.
        $r = Invoke-WebRequest "$Script:UrlSeg/api/aplicaciones/$clientId/secreto" -Method Post -Headers $cabeceras -SkipHttpErrorCheck
    }
    if ($r.StatusCode -notin 200, 201) { throw "No se pudo registrar $clientId ($($r.StatusCode)): $($r.Content)" }
    $actual[$variable] = ($r.Content | ConvertFrom-Json).data.clientSecret
    Write-EnvDemo $actual
    Write-Host "  Aplicación $clientId registrada (secreto guardado en demo/.env.demo)."
}
Register-Aplicacion 'urg-backend' 'Urgencias (servicio)' 'URG' 'URG_CLIENT_SECRET'
Register-Aplicacion 'qx-web' 'Quirófano (demo integrada)' 'QX' 'QX_SEGURIDAD_CLIENT_SECRET'

# ------------------------------------------------------------------ 4. Base de Trabajo Social (SQL Server)
Write-Host "[4/5] Preparando las bases de Trabajo Social y Banco de Sangre (SQL Server)..." -ForegroundColor Cyan
Invoke-Compose up -d sqlserver
$sqlcmd = @('exec', 'urgencias-demo-sqlserver', '/opt/mssql-tools18/bin/sqlcmd', '-S', 'localhost', '-U', 'sa', '-P', 'Admin_TAIH_2026!', '-C', '-I', '-b')
$limite = (Get-Date).AddMinutes(3)
do {
    Start-Sleep -Seconds 5
    $existe = docker @sqlcmd -h -1 -W -Q "SET NOCOUNT ON; SELECT CASE WHEN DB_ID('TAIH_TrabajoSocial') IS NULL THEN 0 ELSE 1 END" 2>$null
} while ($LASTEXITCODE -ne 0 -and (Get-Date) -lt $limite)
if ($LASTEXITCODE -ne 0) { throw 'SQL Server no arrancó a tiempo. Revisa: pwsh demo/demo.ps1 logs sqlserver' }

$tsCompleto = docker @sqlcmd -h -1 -W -Q "SET NOCOUNT ON; SELECT CASE WHEN DB_ID('TAIH_TrabajoSocial') IS NOT NULL AND OBJECT_ID('TAIH_TrabajoSocial.dbo.ts_aviso_externo') IS NOT NULL THEN 1 ELSE 0 END" 2>$null
if ("$tsCompleto".Trim() -eq '1') {
    Write-Host "  La base TAIH_TrabajoSocial ya existe."
} else {
    if ("$existe".Trim() -ne '1') {
        docker @sqlcmd -i "/scripts/init.sql" | Out-Null
        if ($LASTEXITCODE -ne 0) { throw "Falló el script de Trabajo Social init.sql" }
        Write-Host "  init.sql"
    }
    # Columnas de RRHH (00-rh-esquema.sql) requeridas por 11-PRIMARY-personal-prueba.sql.
    docker @sqlcmd -d TAIH_TrabajoSocial -Q "IF COL_LENGTH('dbo.rh_empleado', 'especialidad') IS NULL ALTER TABLE dbo.rh_empleado ADD especialidad VARCHAR(100) NULL; IF COL_LENGTH('dbo.rh_empleado', 'cedula_profesional') IS NULL ALTER TABLE dbo.rh_empleado ADD cedula_profesional VARCHAR(30) NULL;" | Out-Null
    if ($LASTEXITCODE -ne 0) { throw 'No se pudieron agregar las columnas de RRHH en dbo.rh_empleado.' }
    # Scripts del equipo de Trabajo Social para la PRIMARIA, sin los de replicación (01-servername,
    # 02-distribution, 03-publication, 04-subscription): en la demo no hay réplica.
    $scripts = Get-ChildItem 'modulos/trabajo-social/db/replica-setup/primary' -Filter '*-PRIMARY-*.sql' |
        Sort-Object { [int]($_.Name -replace '^(\d+).*', '$1') }, Name | ForEach-Object Name
    foreach ($s in $scripts) {
        docker @sqlcmd -d TAIH_TrabajoSocial -i "/scripts/$s" | Out-Null
        if ($LASTEXITCODE -ne 0) { throw "Falló el script de Trabajo Social $s" }
        Write-Host "  $s"
    }
}

# SP de lectura get_derechohabiencia_x_uuid (CU02 de Urgencias), idempotente (CREATE OR ALTER).
if (Test-Path 'modulos/trabajo-social/db/replica-setup/replica/05-REPLICA-farmacia.sql') {
    docker @sqlcmd -i '/scripts-replica/05-REPLICA-farmacia.sql' | Out-Null
    if ($LASTEXITCODE -ne 0) { throw 'Falló el script de Trabajo Social 05-REPLICA-farmacia.sql' }
    docker @sqlcmd -d TAIH_TrabajoSocial -Q 'GRANT EXECUTE TO taih_app;' | Out-Null
    if ($LASTEXITCODE -ne 0) { throw 'No se pudieron otorgar permisos EXECUTE a taih_app' }
    Write-Host '  05-REPLICA-farmacia.sql (get_derechohabiencia_x_uuid)'
}

# Paciente de prueba que Expediente siembra al arrancar (María López Hernández). Se da de alta también en
# Trabajo Social con derechohabiencia vigente, para que el flujo completo use el mismo pacienteUuid.
$maria = 'a1b2c3d4-e5f6-4a7b-8c9d-0e1f2a3b4c5d'
docker @sqlcmd -d TAIH_TrabajoSocial -Q @"
IF NOT EXISTS (SELECT 1 FROM dbo.paciente_paciente WHERE uuid_expediente = '$maria')
    INSERT INTO dbo.paciente_paciente (id_paciente, uuid_expediente, nombre, curp, fecha_nacimiento, sexo)
    VALUES (2990, '$maria', N'María López Hernández', 'LOHM900101MDGPRR01', '1990-01-01', 'F');
IF NOT EXISTS (SELECT 1 FROM dbo.paciente_derechohabiencia d
               JOIN dbo.paciente_paciente p ON p.id_paciente = d.id_paciente WHERE p.uuid_expediente = '$maria')
    INSERT INTO dbo.paciente_derechohabiencia
        (id_paciente, institucion, numero_afiliacion, estado, tipo, vigente_hasta, clinica_adscripcion)
    SELECT id_paciente, 'ISSSTE', '29902990299', 'Vigente', 'TITULAR', '2027-12-31', 'UMF 01'
    FROM dbo.paciente_paciente WHERE uuid_expediente = '$maria';
"@ | Out-Null
if ($LASTEXITCODE -ne 0) { throw 'No se pudo dar de alta a la paciente de prueba en Trabajo Social.' }
Write-Host "  Paciente de prueba María López Hernández ($maria) con derechohabiencia vigente."

# Banco de Sangre: su esquema y migraciones 001 a 024 en la base BancoSangreDb (mismo SQL Server).
$existeBanco = docker @sqlcmd -h -1 -W -Q "SET NOCOUNT ON; SELECT CASE WHEN DB_ID('BancoSangreDb') IS NULL THEN 0 ELSE 1 END"
if ("$existeBanco".Trim() -eq '1') {
    Write-Host "  La base BancoSangreDb ya existe."
} else {
    $scriptsBanco = Get-ChildItem 'modulos/banco-sangre/database/sql' -Filter '*.sql' | Sort-Object Name | ForEach-Object Name
    foreach ($s in $scriptsBanco) {
        docker @sqlcmd -i "/scripts-banco/$s" | Out-Null
        if ($LASTEXITCODE -ne 0) { throw "Falló el script de Banco de Sangre $s" }
        Write-Host "  Banco de Sangre: $s"
    }
}

# Usuario de aplicación de Banco (miembro de BancoSangreApplicationRole, como pide su guía).
$claveBanco = (Read-EnvDemo).BANCO_APP_PASSWORD
docker @sqlcmd -Q "IF SUSER_ID('banco_app') IS NULL CREATE LOGIN banco_app WITH PASSWORD = '$claveBanco', CHECK_POLICY = OFF; ELSE ALTER LOGIN banco_app WITH PASSWORD = '$claveBanco', CHECK_POLICY = OFF;" | Out-Null
if ($LASTEXITCODE -ne 0) { throw 'No se pudo crear el login banco_app.' }
docker @sqlcmd -d BancoSangreDb -Q "IF USER_ID('banco_app') IS NULL CREATE USER banco_app FOR LOGIN banco_app; ALTER ROLE BancoSangreApplicationRole ADD MEMBER banco_app;" | Out-Null
if ($LASTEXITCODE -ne 0) { throw 'No se pudo dar permisos a banco_app en BancoSangreDb.' }
Write-Host "  Usuario de aplicación banco_app listo."

# ------------------------------------------------------------------ 5. Todo arriba
if (-not (Test-Path 'modulos/quirofano/publish/Quirofano.Api/Quirofano.Api.dll')) {
    Write-Host "[5/5] Publicando Quirófano.Api (su Dockerfile copia publish/Quirofano.Api)..." -ForegroundColor Cyan
    dotnet publish modulos/quirofano/Quirofano.Api -c Release -o modulos/quirofano/publish/Quirofano.Api
    if ($LASTEXITCODE -ne 0) { throw 'No se pudo publicar modulos/quirofano/Quirofano.Api.' }
}
Write-Host "[5/5] Levantando todos los módulos (la primera vez tarda varios minutos)..." -ForegroundColor Cyan
Invoke-Compose up -d @construir

$v = Read-EnvDemo
$puerto = '5111'
$linea = Get-Content .env | Where-Object { $_ -match '^URGENCIAS_PUERTO=(\d+)' } | Select-Object -First 1
if ($linea) { $puerto = ($linea -split '=')[1].Trim() }
Write-Host "`nListo. Urgencias: http://localhost:$puerto" -ForegroundColor Green
Write-Host "Paciente para el flujo completo: María López Hernández, pacienteUuid a1b2c3d4-e5f6-4a7b-8c9d-0e1f2a3b4c5d"
Write-Host "Para entrar, pide un token y pégalo en el login:"
Write-Host "  pwsh demo/token.ps1 recepcion | enfermeria | medico"
Write-Host "Estado de los contenedores:  pwsh demo/demo.ps1 ps"
