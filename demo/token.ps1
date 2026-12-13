#Requires -Version 7
<#
.SYNOPSIS
    Pide a la Seguridad local un token de un usuario de prueba de Urgencias y lo copia al portapapeles
    para pegarlo en el login (http://localhost:5111/Login). Dura 60 minutos.
.EXAMPLE
    pwsh demo/token.ps1 medico
#>
param([Parameter(Mandatory)][ValidateSet('recepcion', 'enfermeria', 'medico')][string]$Rol)

. "$PSScriptRoot/comun.ps1"

$v = Read-EnvDemo
$usuario = "urg.$Rol"
$clave = $v["DEMO_PASSWORD_$($Rol.ToUpperInvariant())"]
if (-not $clave) { throw 'No hay usuarios de prueba. Ejecuta primero: pwsh demo/preparar-demo.ps1' }

$cuerpo = @{ nombreUsuario = $usuario; password = $clave } | ConvertTo-Json
$r = Invoke-WebRequest "$Script:UrlSeg/api/auth/login" -Method Post -ContentType 'application/json' -Body $cuerpo -SkipHttpErrorCheck
if ($r.StatusCode -ne 200) { throw "Seguridad respondió $($r.StatusCode). ¿Está arriba? pwsh demo/demo.ps1 ps" }

$token = ($r.Content | ConvertFrom-Json).data.attributes.accessToken
Set-Clipboard $token
Write-Host "Token de $usuario copiado al portapapeles (vence en 60 min). Pégalo en el login de Urgencias." -ForegroundColor Green
