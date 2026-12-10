// Prueba 1: uso normal del hospital (k6).
// 30 usuarios consultan /salud cada 3 s durante 1 minuto (unas 10 peticiones por segundo, dentro del límite por IP).
// Se espera: todo 200 y que respondan las 3 réplicas (cabecera X-Urgencias-Replica).
import http from 'k6/http';
import { check, sleep } from 'k6';
import { Counter } from 'k6/metrics';

const BASE_URL = __ENV.BASE_URL || 'http://host.docker.internal:5111';
const replicas = {
  r1: new Counter('respuestas_urgencias_api1'),
  r2: new Counter('respuestas_urgencias_api2'),
  r3: new Counter('respuestas_urgencias_api3'),
};

export const options = {
  vus: 30,
  duration: '1m',
  thresholds: {
    http_req_failed: ['rate<0.01'],
    http_req_duration: ['p(95)<500'],
  },
};

export default function () {
  const r = http.get(`${BASE_URL}/salud`);
  check(r, {
    'status 200': (res) => res.status === 200,
    'base de datos ok': (res) => res.status === 200 && res.json('estado') === 'ok',
  });

  const replica = r.status === 200 ? r.json('replica') : '';
  if (replica === 'urgencias-api1') replicas.r1.add(1);
  if (replica === 'urgencias-api2') replicas.r2.add(1);
  if (replica === 'urgencias-api3') replicas.r3.add(1);

  sleep(3);
}
