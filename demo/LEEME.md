# Demo integrada (Urgencias + los módulos de los que depende)

El profesor pidió que cada equipo levante en su propio proyecto los módulos de los que depende.
Con esta carpeta, **un solo script** levanta Urgencias junto con Seguridad, Trabajo Social,
Imagenología, Farmacia, Almacén, Quirófano, Expediente y Banco de Sangre en la misma máquina, sin
túneles ni IPs de otros equipos.

> Pendiente: **Piso** (su repo aún no tiene Dockerfile). Mientras, Urgencias usa con Piso lo que
> diga el `.env` (simulador o su túnel).

| Módulo | Rama / versión | Base de datos en la demo |
|---|---|---|
| Seguridad | `features/develop` | PostgreSQL propio |
| Trabajo Social | `develop` | SQL Server compartido (base `TAIH_TrabajoSocial`) |
| Imagenología | `develop` | PostgreSQL propio |
| Farmacia | `develop` | PostgreSQL propio |
| Almacén | `develop` | PostgreSQL propio (con sus datos de prueba de integración) |
| Quirófano | `develop` | PostgreSQL propio |
| Expediente | `features/expediente-clinico` | Nuestro Mongo (replica set), base `hospital_expediente` |
| Banco de Sangre | `feature/docker-api-banco-sangre` (código de `2a3827c` + Dockerfile) | SQL Server compartido (base `BancoSangreDb`) |

## Cómo está armado

- `modulos/` tiene el repo de cada módulo como **git submodule** (apunta a una versión de su rama).
- `docker-compose.demo.yml` se suma a nuestro `docker-compose.yml` y **reutiliza el compose de cada
  equipo** (`extends`): sus Dockerfiles y sus scripts de base de datos tal como ellos los probaron.
  Solo cambia lo necesario para el **modo demo**:
  - una base por módulo, **sin réplicas** y **sin frontends** de los otros módulos (cabe en una laptop);
  - sin puertos hacia la máquina; todo se habla por la red interna de Docker
    (excepción: Seguridad en `127.0.0.1:5089`, para pedir tokens);
  - cada módulo valida los tokens con la **Seguridad local** (`http://seguridad:8080`, RS256 + JWKS);
  - Banco de Sangre solo acepta HTTP desde la misma máquina, así que un nginx comparte la red de su
    contenedor y hace de "localhost" (igual que como ellos lo probaron), sin cambiar su código.
- Urgencias conserva todo lo suyo: Mongo con 3 nodos, 3 réplicas de la API y nginx.

## Requisitos

- Docker Desktop con **al menos 9 GB** para Docker (en `%USERPROFILE%\.wslconfig`: `memory=9GB`) y
  cerrar apps pesadas durante la demo. Cálculo: 6 a 7 GB en uso.
- **PowerShell 7** (`pwsh`). Si no lo tienes: `winget install Microsoft.PowerShell`.
- Git, y el `.env` de Urgencias (el de siempre, con los datos de Mongo).

## Primera vez

```
git clone --recurse-submodules https://github.com/ITD-CoordinacionCC/TAIH_Urgencias.git
cd TAIH_Urgencias
pwsh demo/preparar-demo.ps1
```

Si ya tenías el repo: `git pull` y luego `git submodule update --init --recursive`.

El script (se puede volver a ejecutar sin problema):
1. Revisa Docker, los submódulos y el `.env`.
2. Genera `demo/.env.demo` con contraseñas aleatorias y la llave RS256 de la Seguridad local en
   `demo/secretos/`. **Ninguno de los dos se sube a git** (están en `.gitignore`).
3. Levanta Seguridad y da de alta los roles, tres usuarios de prueba de Urgencias y las aplicaciones
   de servicio (`urg-backend` para nosotros y `qx-web`, que Quirófano necesita para arrancar).
4. Crea en SQL Server las bases de Trabajo Social (sin los scripts de réplica) y de Banco de Sangre
   (001 a 024), y da de alta en Trabajo Social a la paciente de prueba de Expediente.
5. Levanta todo. La primera vez compila 9 imágenes y tarda varios minutos.

## Paciente para el flujo completo

Usa a **María López Hernández**, `pacienteUuid` **a1b2c3d4-e5f6-4a7b-8c9d-0e1f2a3b4c5d**: Expediente
la crea al arrancar y el script la da de alta en Trabajo Social con derechohabiencia vigente.
Banco de Sangre arranca **sin unidades en inventario** (su compose no las carga): la solicitud se
registra, pero quedará sin surtir.

## Entrar a Urgencias

En la demo no hay SSO: se entra pegando un token de la Seguridad local.

```
pwsh demo/token.ps1 medico        # o recepcion / enfermeria
```

El token queda en el portapapeles: abre http://localhost:5111/Login y pégalo. Dura 60 minutos.

## Día a día

```
pwsh demo/demo.ps1 up             # levantar
pwsh demo/demo.ps1 ps             # ver estado
pwsh demo/demo.ps1 logs quirofano # revisar un módulo
pwsh demo/demo.ps1 down           # apagar (conserva datos)
pwsh demo/demo.ps1 down -v        # apagar y borrar datos (luego: preparar-demo.ps1 otra vez)
```

## Si algo falla

- **Un módulo se reinicia en bucle:** `pwsh demo/demo.ps1 logs <servicio>`. Casi siempre es una
  variable que su equipo cambió; se ajusta en `docker-compose.demo.yml`.
- **Se queda sin memoria:** cierra apps, revisa `.wslconfig` y `wsl --shutdown`.
- **Actualizar un módulo a lo último de su rama:** `git submodule update --remote modulos/<módulo>`
  y vuelve a levantar con `pwsh demo/demo.ps1 up --build`.
