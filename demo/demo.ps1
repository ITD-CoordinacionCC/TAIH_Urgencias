#Requires -Version 7
<#
.SYNOPSIS
    Atajo para docker compose con los archivos de la demo integrada.
.EXAMPLE
    pwsh demo/demo.ps1 up             # levanta todo (después de preparar-demo.ps1)
    pwsh demo/demo.ps1 ps             # estado de los contenedores
    pwsh demo/demo.ps1 logs farmacia  # últimas 100 líneas de un servicio
    pwsh demo/demo.ps1 down           # apaga (conserva los datos)
    pwsh demo/demo.ps1 down -v        # apaga y BORRA los datos (luego hay que volver a preparar)
#>
param([Parameter(ValueFromRemainingArguments)][string[]]$Comando = @('ps'))

. "$PSScriptRoot/comun.ps1"

$resto = @($Comando | Select-Object -Skip 1)
switch ($Comando[0]) {
    'up'    { Invoke-Compose up -d @resto }
    'logs'  { Invoke-Compose logs --tail 100 @resto }
    default { Invoke-Compose @Comando }
}
