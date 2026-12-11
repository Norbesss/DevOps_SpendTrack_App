import http from 'k6/http';
import { check, sleep } from 'k6';

export const options = {
  vus: 10,
  duration: '60s',
  thresholds: {
    http_req_failed: ['rate<0.01'],
    http_req_duration: ['p(95)<=500'],
    checks: ['rate>=0.99'],
  },
};

const base = __ENV.BASE_URL || 'http://127.0.0.1:8080';
const month = __ENV.MONTH || '2026-12';
const expected = __ENV.EXPECTED_BALANCE;

export default function () {
  const response = http.get(`${base}/api/reports/monthly?month=${month}`, { timeout: '5s' });
  check(response, {
    'report is successful': (r) => r.status === 200,
    'report contains correct financial fields': (r) => {
      try {
        const body = r.json();
        return body.month === month && typeof body.income === 'number' && typeof body.expense === 'number' && body.balance === body.income - body.expense && (expected === undefined || body.balance === Number(expected));
      } catch (_) { return false; }
    },
  });
  sleep(1);
}
