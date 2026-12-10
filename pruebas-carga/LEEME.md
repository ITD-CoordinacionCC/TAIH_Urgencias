# Pruebas de carga (k6) – Urgencias

Se corren con la imagen oficial de k6 en Docker; no hay que instalar nada.
Primero levanta todo con `docker compose up -d --build` y espera a que `http://localhost:5111/salud` responda.

Desde la carpeta del repositorio, en **cmd**:

```
docker run --rm -v "%cd%\pruebas-carga:/pruebas" grafana/k6 run /pruebas/uso-normal.js
docker run --rm -v "%cd%\pruebas-carga:/pruebas" grafana/k6 run /pruebas/ataque.js
```

En **PowerShell** cambia `%cd%` por `${PWD}`.

| Prueba | Qué simula | Qué debe salir |
|---|---|---|
| `uso-normal.js` | 30 usuarios, 1 min | Todo 200, p95 < 500 ms y respuestas de las 3 réplicas |
| `ataque.js` | Hasta 2,000 peticiones/s (120,000 por minuto) | Muchos 429 de nginx, `errores_5xx` < 1 %, /salud en 200 al final |

Defensas que entran en juego: límite por IP y global en nginx, límite por usuario en la API,
tamaño máximo de petición (256 KB), tiempos cortos contra conexiones lentas, 3 réplicas con
reparto `least_conn` y JWT obligatorio en `/api` (sin token: 401; Administrador: 403).
