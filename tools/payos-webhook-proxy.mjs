// Expose only this webhook through a tunnel; never forward arbitrary API paths.
import http from 'node:http';
const target = new URL(process.env.PAYOS_PROXY_TARGET || 'http://127.0.0.1:5170');
if (!['127.0.0.1', 'localhost'].includes(target.hostname)) throw new Error('Local API target required');
const port = Number(process.env.PAYOS_PROXY_PORT || 5109);
const path = '/api/payments/payos/webhook';
http.createServer((req, res) => {
  if (req.method !== 'POST' || req.url !== path) { res.writeHead(404); res.end(); return; }
  let size = 0; const parts = [];
  req.on('data', chunk => { size += chunk.length; if (size > 32768) req.destroy(); else parts.push(chunk); });
  req.on('end', () => {
    const body = Buffer.concat(parts);
    const upstream = http.request(new URL(path, target), { method: 'POST', headers: { 'content-type': 'application/json', 'content-length': body.length }, timeout: 20000 }, reply => {
      console.log(JSON.stringify({ at: new Date().toISOString(), path, target: target.origin, status: reply.statusCode }));
      res.writeHead(reply.statusCode, { 'content-type': 'application/json' }); reply.pipe(res);
    });
    upstream.on('timeout', () => upstream.destroy());
    upstream.on('error', () => { console.log(JSON.stringify({ at: new Date().toISOString(), path, status: 502 })); if (!res.headersSent) res.writeHead(502); res.end(); });
    upstream.end(body);
  });
}).listen(port, '127.0.0.1', () => console.log(`payOS webhook proxy http://127.0.0.1:${port}${path} -> ${target.origin}`));
