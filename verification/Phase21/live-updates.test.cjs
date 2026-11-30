const fs = require('node:fs');
const vm = require('node:vm');
const assert = require('node:assert/strict');
(async () => {
for (const app of ['Baladi.CitizenPortal', 'Baladi.MunicipalityDesk']) {
 const banner = { hidden: true }; let socket, timer, hidden;
 class FakeSocket {
  constructor() { socket = this; this.sent = []; }
  send(value) { this.sent.push(value); }
  close() { this.onclose?.(); }
 }
 const listeners = {};
 vm.runInNewContext(fs.readFileSync(app + '/wwwroot/js/live-updates.js', 'utf8'), {
  document: { getElementById: () => banner }, location: { href: 'https://example.test/', protocol: 'https:' },
  fetch: async () => ({ ok: true, json: async () => ({ connectionToken: 'test-token' }) }),
  URL, WebSocket: FakeSocket, setTimeout: callback => { timer = callback; return 1; }, clearTimeout: () => { timer = null; },
  window: { addEventListener: (name, callback) => { listeners[name] = callback; } }
 });
 await new Promise(resolve => setImmediate(resolve));
 socket.onopen(); assert.match(socket.sent[0], /json/);
 socket.onmessage({ data: '{"type":1,"target":"State' }); assert.equal(banner.hidden, true);
 socket.onmessage({ data: 'Changed"}' + String.fromCharCode(30) }); assert.equal(banner.hidden, false);
 socket.onmessage({ data: '{"type":6}' + String.fromCharCode(30) }); assert.match(socket.sent[1], /6/);
 socket.close(); assert.equal(typeof timer, 'function');
 listeners.pagehide(); assert.equal(timer, null);
 console.log('PASS: ' + app + ' handshake, fragmented notification, ping, reconnect and page cleanup');
}
})().catch(error => { console.error(error); process.exitCode = 1; });
