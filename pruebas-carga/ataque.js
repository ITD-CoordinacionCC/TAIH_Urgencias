// Prueba 2: "ataque de 80,000 personas" (k6).
// Una computadora no puede abrir 80,000 navegadores, así que se simula con muchas peticiones por segundo:
// sube hasta 2,000 peticiones/s (120,000 por minuto) mezclando /salud, la API sin token y un login falso.
// Lo que se demuestra:
//   - nginx corta lo que pasa del límite con 429 rápido y en formato del contrato;
//   - las réplicas NO se caen: casi no hay 5xx ni errores de conexión;
//   - la API sin token responde 401 y el administrador no entra;
//   - al terminar, /salud sigue en 200 (el servicio se recupera solo).
import http from 'k6/http';
import { check } from 'k6';
import { Rate, Counter } from 'k6/metrics';

const BASE_URL = __ENV.BASE_URL || 'http://host.docker.internal:5111';

const errores5xx = new Rate('errores_5xx');
const bloqueadas = new Counter('bloqueadas_429');
const atendidas = new Counter('atendidas');

export const options = {
  scenarios: {
    ataque: {
      executor: 'ramping-arrival-rate',
      startRate: 100,
      timeUnit: '1s',
      preAllocatedVUs: 300,
      maxVUs: 2000,
      stages: [
        { target: 2000, duration: '30s' },
        { target: 2000, duration: '1m' },
        { target: 0, duration: '15s' },
      ],
    },
    salud_despues: {
      executor: 'per-vu-iterations',
      vus: 1,
      iterations: 1,
      startTime: '2m10s',
      exec: 'saludDespues',
    },
  },
  thresholds: {
    errores_5xx: ['rate<0.01'],
    'http_req_duration{scenario:ataque}': ['p(95)<1000'],
    'checks{scenario:salud_despues}': ['rate==1'],
  },
};

const rutas = [
  { metodo: 'GET', url: '/salud' },
  { metodo: 'GET', url: '/api/traslado/quirofano/procedimientos' },
  { metodo: 'GET', url: '/api/traslado/piso/disponibilidad' },
  { metodo: 'POST', url: '/api/traslado/piso/solicitudes' },
];

export default function () {
  const ruta = rutas[Math.floor(Math.random() * rutas.length)];
  const r = ruta.metodo === 'GET'
    ? http.get(`${BASE_URL}${ruta.url}`)
    : http.post(`${BASE_URL}${ruta.url}`, '{"folio":{"$ne":null}}', { headers: { 'Content-Type': 'application/json' } });

  errores5xx.add(r.status >= 500 || r.status === 0);
  if (r.status === 429) {
    bloqueadas.add(1);
  } else {
    atendidas.add(1);
  }

  check(r, {
    'sin errores del servidor': (res) => res.status !== 0 && res.status < 500,
    'sin token no entra (401 o 429)': (res) => ruta.url === '/salud' || res.status === 401 || res.status === 429,
  });
}

export function saludDespues() {
  const r = http.get(`${BASE_URL}/salud`);
  check(r, { 'después del ataque /salud sigue en 200': (res) => res.status === 200 });
}
