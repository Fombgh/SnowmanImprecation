// Run: node --test Server/test   (Node 18+, no packages)
'use strict';
const test = require('node:test');
const assert = require('node:assert');
const net = require('net'), dgram = require('dgram'), fs = require('fs'), os = require('os'), path = require('path');
const { spawn } = require('child_process');

const TCP = 27777, UDP = 27778;
const dataDir = fs.mkdtempSync(path.join(os.tmpdir(), 'snowlobby-'));
let srv;
const sleep = ms => new Promise(r => setTimeout(r, ms));
const all = [];

function client(name, opts = {}) {
  const c = { msgs: [], closed: false, sock: net.connect(TCP, '127.0.0.1'), udp: dgram.createSocket('udp4'), udpMsgs: [] };
  let buf = '';
  c.sock.on('data', d => { buf += d; let i; while ((i = buf.indexOf('\n')) >= 0) { c.msgs.push(JSON.parse(buf.slice(0, i))); buf = buf.slice(i + 1); } });
  c.sock.on('close', () => { c.closed = true; }); c.sock.on('error', () => {});
  c.send = o => c.sock.write(JSON.stringify(o) + '\n');
  c.udp.on('message', m => c.udpMsgs.push(m)); c.udp.bind(0);
  c.last = t => [...c.msgs].reverse().find(m => m.t === t);
  c.close = () => { if (c.done) return; c.done = true; c.sock.destroy(); c.udp.close(); };
  all.push(c);
  if (opts.hello !== false)
    c.send({ t: 'hello', protocol: 1, build: opts.build ?? 5, uid: opts.uid ?? require('crypto').randomBytes(16).toString('hex'),
             name, headset: 3, weight: 190, lip: '10.0.0.5', lport: 1234 });
  return c;
}
function register(c) { const w = c.last('welcome'); const p = Buffer.alloc(17); p[0] = 1; Buffer.from(w.token, 'hex').copy(p, 1); c.udp.send(p, UDP, '127.0.0.1'); }

test.before(async () => {
  fs.writeFileSync(path.join(dataDir, 'bans.json'), JSON.stringify({ uids: ['b'.repeat(32)] }));
  fs.writeFileSync(path.join(dataDir, 'words.txt'), 'snowflakeword\n');
  srv = spawn(process.execPath, [path.join(__dirname, '..', 'lobby-server.js')],
    { env: { ...process.env, TCP_PORT: TCP, UDP_PORT: UDP, DATA_DIR: dataDir, MIN_BUILD: 3, MAX_PER_IP: 30 }, stdio: 'ignore' });
  await sleep(400);
});
test.after(() => { for (const c of all) c.close(); srv.kill(); });

test('hello, rooms, endpoints, relay, leave', async () => {
  const a = client('Alice'), b = client('Bob'); await sleep(150);
  const wa = a.last('welcome'), wb = b.last('welcome');
  assert.ok(wa && wb && wa.pid.length === 16);
  register(a); register(b); await sleep(150);
  assert.ok(a.udpMsgs.some(m => m[0] === 4), 'udp register ack');
  a.send({ t: 'join', code: 'snow1', isPrivate: true }); await sleep(100);
  b.send({ t: 'join', code: 'SNOW1' }); await sleep(150);
  assert.strictEqual(a.last('joined').code, 'SNOW1');
  const peer = b.last('joined').peers[0];
  assert.strictEqual(peer.id, wa.id); assert.strictEqual(peer.pid, wa.pid); assert.ok(peer.port > 0);
  assert.strictEqual(a.last('peer_join').peer.id, wb.id);
  const r = Buffer.alloc(10); r[0] = 2; r.writeUInt32LE(wb.id, 1); r.write('hello', 5); a.udp.send(r, UDP, '127.0.0.1'); await sleep(150);
  const got = b.udpMsgs.find(m => m[0] === 3);
  assert.ok(got && got.readUInt32LE(1) === wa.id && got.slice(5).toString() === 'hello', 'relay');
  b.close(); await sleep(150);
  assert.strictEqual(a.last('peer_leave').id, wb.id);
  a.close();
});

test('same install id keeps the same public id', async () => {
  const uid = 'c'.repeat(32);
  const a = client('A', { uid }); await sleep(120); const p1 = a.last('welcome').pid; a.close();
  const b = client('B', { uid }); await sleep(120); assert.strictEqual(b.last('welcome').pid, p1); b.close();
});

test('old builds and banned players are turned away', async () => {
  const old = client('Old', { build: 1 }); await sleep(150);
  assert.strictEqual(old.last('error').err, 'old_version');
  const banned = client('Bad', { uid: 'b'.repeat(32) }); await sleep(150);
  assert.strictEqual(banned.last('error').err, 'banned');
  await sleep(1100); assert.ok(old.closed && banned.closed);
});

test('nothing works before hello', async () => {
  const c = client('X', { hello: false }); await sleep(50);
  c.send({ t: 'join', code: 'ABCDE' }); c.send({ t: 'list' }); await sleep(150);
  assert.strictEqual(c.msgs.length, 0); c.close();
});

test('rude names and codes are filtered', async () => {
  const c = client('SH1THEAD'); await sleep(150);
  assert.match(c.last('welcome').name, /^SNOWMAN\d{4}$/);
  c.send({ t: 'join', code: 'FUCK1' }); await sleep(100);
  assert.strictEqual(c.last('error').err, 'bad_code');
  c.send({ t: 'name', name: 'xxsnowflakewordxx' }); await sleep(100);
  assert.match(c.last('name').name, /^SNOWMAN\d{4}$/);
  c.close();
});

test('20 player cap and quick join fills rooms', async () => {
  const cs = []; for (let i = 0; i < 20; i++) cs.push(client('P' + i));
  await sleep(300);
  for (const c of cs) c.send({ t: 'quickjoin' });
  await sleep(500);
  const codes = new Set(cs.map(c => c.last('joined') && c.last('joined').code));
  assert.strictEqual(codes.size, 1, 'quick join puts everyone together: ' + [...codes]);
  const z = client('Z'); await sleep(150);
  z.send({ t: 'join', code: [...codes][0] }); await sleep(150);
  assert.strictEqual(z.last('error').err, 'room_full');
  z.send({ t: 'list' }); await sleep(100);
  assert.ok(z.last('rooms').online >= 21);
  for (const c of cs) c.close(); z.close();
});

test('reports are written to reports.jsonl and rate limited', async () => {
  const a = client('Rep'), b = client('Target'); await sleep(150);
  a.send({ t: 'join', code: 'REPRT' }); await sleep(1100); b.send({ t: 'join', code: 'REPRT' }); await sleep(150);
  const tid = b.last('welcome').id;
  for (let i = 0; i < 7; i++) a.send({ t: 'report', target: tid, reason: 'HARASSMENT' });
  await sleep(200);
  const lines = fs.readFileSync(path.join(dataDir, 'reports.jsonl'), 'utf8').trim().split('\n').map(JSON.parse);
  assert.strictEqual(lines.length, 5);
  assert.strictEqual(lines[0].target.name, 'Target'); assert.strictEqual(lines[0].reason, 'HARASSMENT');
  assert.strictEqual(a.last('error').err, 'rate');
  a.close(); b.close();
});

test('message flood is dropped, upload test works', async () => {
  const c = client('Flood'); await sleep(150);
  c.send({ t: 'uptest_begin' }); c.send({ t: 'uptest_data', d: 'x'.repeat(100000) }); await sleep(200);
  assert.ok(c.last('uptest_result').kbps > 0);
  for (let i = 0; i < 300; i++) c.send({ t: 'ping', s: i });
  await sleep(300);
  const pongs = c.msgs.filter(m => m.t === 'pong').length;
  assert.ok(pongs < 120, 'pongs ' + pongs);
  c.close();
});

test('game modes share codes but not rooms', async () => {
  const a = client('SurvA'), b = client('MonB'), c2 = client('MonC'), d = client('SurvD');
  await sleep(200);
  a.send({ t: 'join', code: 'MODES', isPrivate: false });          // no mode = Survival (old builds)
  b.send({ t: 'join', code: 'MODES', isPrivate: false, mode: 1 });  // Be the Monster
  await sleep(150);
  assert.strictEqual(a.last('joined').code, 'MODES');
  assert.strictEqual(b.last('joined').code, 'MODES', 'the player still sees their plain code');
  assert.strictEqual(b.last('joined').mode, 1);
  assert.strictEqual(b.last('joined').peers.length, 0, 'Survival players are not in the monster room');
  c2.send({ t: 'join', code: 'modes', mode: 1 }); await sleep(150);
  assert.deepStrictEqual(c2.last('joined').peers.map(p => p.name), ['MonB']);
  assert.ok(!a.msgs.some(m => m.t === 'peer_join' && m.peer.name === 'MonC'));
  d.send({ t: 'list' }); d.send({ t: 'list', mode: 1 }); await sleep(150);
  const lists = d.msgs.filter(m => m.t === 'rooms');
  assert.ok(lists[0].rooms.some(r => r.code === 'MODES' && r.count === 1));
  assert.ok(lists[1].rooms.some(r => r.code === 'MODES' && r.count === 2));
  d.send({ t: 'quickjoin', mode: 1 }); await sleep(150);
  assert.strictEqual(d.last('joined').mode, 1, 'quick join stays in its mode');
  // switching mode: same code, other room
  await sleep(1000);
  b.send({ t: 'join', code: 'MODES', isPrivate: false, mode: 0 }); await sleep(150);
  assert.deepStrictEqual(b.last('joined').peers.map(p => p.name), ['SurvA']);
  assert.ok(c2.msgs.some(m => m.t === 'peer_leave'));
  for (const x of [a, b, c2, d]) x.close();
});
