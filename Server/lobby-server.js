// Snowman Imprection - lobby server
// This server does NOT run the game. The headsets do. It only:
//   1. Matches players into rooms by code (max 20 per room).
//   2. Tells each headset the internet address of the others so they can link directly.
//   3. Relays packets for pairs of headsets whose routers block a direct link.
//   4. Runs a quick upload speed test so each headset knows its share of the work.
// Needs only Node.js 18+ (no npm packages). Run:  node lobby-server.js
// Ports: TCP 7777 (control), UDP 7778 (address discovery + relay). Open both on your firewall.

'use strict';
const net = require('net');
const dgram = require('dgram');
const crypto = require('crypto');

const TCP_PORT = +process.env.TCP_PORT || 7777;
const UDP_PORT = +process.env.UDP_PORT || 7778;
const MAX_PLAYERS = 20;
const CODE_RE = /^[A-Z0-9]{3,10}$/;
const RELAY_BYTES_PER_SEC = 96 * 1024; // per player cap, stops abuse of the relay
const PROTOCOL = 1;

let nextId = 1;
const clients = new Map(); // id -> client
const rooms = new Map();   // code -> { code, isPrivate, members:Set<id> }
const byToken = new Map(); // hex token -> client

const udp = dgram.createSocket('udp4');

function send(c, obj) {
  if (!c.sock.destroyed) c.sock.write(JSON.stringify(obj) + '\n');
}
function roomOf(c) { return c.room ? rooms.get(c.room) : null; }
function peerInfo(c) {
  return { id: c.id, name: c.name, headset: c.headset, weight: c.weight,
           ip: c.udp ? c.udp.address : '', port: c.udp ? c.udp.port : 0,
           lip: c.lip || '', lport: c.lport || 0 };
}
function broadcast(room, obj, exceptId) {
  for (const id of room.members) if (id !== exceptId) send(clients.get(id), obj);
}
function randomCode() {
  const a = 'ABCDEFGHJKLMNPQRSTUVWXYZ23456789';
  let s; do { s = ''; for (let i = 0; i < 5; i++) s += a[crypto.randomInt(a.length)]; } while (rooms.has(s));
  return s;
}

function leaveRoom(c) {
  const room = roomOf(c);
  if (!room) return;
  room.members.delete(c.id);
  c.room = null;
  broadcast(room, { t: 'peer_leave', id: c.id });
  if (room.members.size === 0) rooms.delete(room.code);
}

function joinRoom(c, code, isPrivate, createIfMissing) {
  code = String(code || '').toUpperCase().trim();
  if (!CODE_RE.test(code)) return send(c, { t: 'error', err: 'bad_code', msg: 'Codes are 3-10 letters or numbers' });
  let room = rooms.get(code);
  if (!room) {
    if (!createIfMissing) return send(c, { t: 'error', err: 'no_room', msg: 'Room not found' });
    room = { code, isPrivate: !!isPrivate, members: new Set() };
    rooms.set(code, room);
  }
  if (room.members.has(c.id)) return;
  if (room.members.size >= MAX_PLAYERS) return send(c, { t: 'error', err: 'room_full', msg: 'Room is full' });
  leaveRoom(c);
  room.members.add(c.id);
  c.room = code;
  const peers = [...room.members].filter(id => id !== c.id).map(id => peerInfo(clients.get(id)));
  send(c, { t: 'joined', code, isPrivate: room.isPrivate, max: MAX_PLAYERS, peers });
  broadcast(room, { t: 'peer_join', peer: peerInfo(c) }, c.id);
}

function quickJoin(c) {
  for (const room of rooms.values())
    if (!room.isPrivate && room.members.size < MAX_PLAYERS && !room.members.has(c.id))
      return joinRoom(c, room.code, false, false);
  joinRoom(c, randomCode(), false, true);
}

function handle(c, m) {
  switch (m.t) {
    case 'hello':
      if (m.protocol !== PROTOCOL) return send(c, { t: 'error', err: 'old_version', msg: 'Update the game' });
      c.name = String(m.name || 'Player').slice(0, 24);
      c.headset = m.headset | 0;
      c.weight = Math.max(1, Math.min(65535, m.weight | 0));
      c.lip = String(m.lip || ''); c.lport = m.lport | 0;
      return send(c, { t: 'welcome', id: c.id, token: c.token, udpPort: UDP_PORT });
    case 'join':      return joinRoom(c, m.code, m.isPrivate, m.create !== false);
    case 'quickjoin': return quickJoin(c);
    case 'leave':     leaveRoom(c); return send(c, { t: 'left' });
    case 'weight': {
      c.weight = Math.max(1, Math.min(65535, m.w | 0));
      const room = roomOf(c);
      if (room) broadcast(room, { t: 'weight', id: c.id, w: c.weight }, c.id);
      return;
    }
    case 'name': {
      c.name = String(m.name || 'Player').slice(0, 24);
      const room = roomOf(c);
      if (room) broadcast(room, { t: 'name', id: c.id, name: c.name }, c.id);
      return;
    }
    case 'list': {
      const list = [...rooms.values()].filter(r => !r.isPrivate)
        .map(r => ({ code: r.code, count: r.members.size, max: MAX_PLAYERS })).slice(0, 50);
      return send(c, { t: 'rooms', rooms: list, online: clients.size }); // online = everyone connected right now
    }
    case 'uptest_begin': c.upStart = process.hrtime.bigint(); return;
    case 'uptest_data': {
      if (!c.upStart) return;
      const secs = Number(process.hrtime.bigint() - c.upStart) / 1e9;
      const bytes = (m.d || '').length;
      c.upStart = null;
      return send(c, { t: 'uptest_result', kbps: Math.round((bytes * 8 / 1000) / Math.max(secs, 0.01)) });
    }
    case 'ping': return send(c, { t: 'pong', s: m.s });
  }
}

net.createServer(sock => {
  sock.setNoDelay(true);
  const c = { id: nextId++, token: crypto.randomBytes(16).toString('hex'), sock, name: 'Player',
              headset: 0, weight: 100, room: null, udp: null, buf: '', relayBudget: RELAY_BYTES_PER_SEC, relayAt: Date.now() };
  clients.set(c.id, c); byToken.set(c.token, c);
  sock.setEncoding('utf8');
  sock.on('data', d => {
    c.buf += d;
    if (c.buf.length > 1 << 20) return sock.destroy(); // 1 MB line limit
    let i;
    while ((i = c.buf.indexOf('\n')) >= 0) {
      const line = c.buf.slice(0, i); c.buf = c.buf.slice(i + 1);
      if (!line) continue;
      try { handle(c, JSON.parse(line)); } catch (e) { /* ignore bad input */ }
    }
  });
  const bye = () => { if (!clients.has(c.id)) return; leaveRoom(c); clients.delete(c.id); byToken.delete(c.token); };
  sock.on('close', bye); sock.on('error', bye);
  sock.setTimeout(30000, () => sock.destroy()); // clients ping every 5 s
}).listen(TCP_PORT, () => console.log(`lobby TCP ${TCP_PORT}`));

// UDP packets:
//  0x01 REGISTER [token 16 bytes]           -> server learns public address, replies 0x04 [ip/port text]
//  0x02 RELAY    [target u32 LE][payload]   -> forwarded as 0x03 [from u32 LE][payload]
udp.on('message', (msg, rinfo) => {
  if (msg.length < 1) return;
  if (msg[0] === 0x01 && msg.length === 17) {
    const c = byToken.get(msg.subarray(1, 17).toString('hex'));
    if (!c) return;
    const changed = !c.udp || c.udp.address !== rinfo.address || c.udp.port !== rinfo.port;
    c.udp = { address: rinfo.address, port: rinfo.port };
    udp.send(Buffer.from([0x04]), rinfo.port, rinfo.address);
    if (changed) {
      const room = roomOf(c);
      if (room) broadcast(room, { t: 'endpoint', peer: peerInfo(c) }, c.id);
    }
    return;
  }
  if (msg[0] === 0x02 && msg.length > 5 && msg.length <= 1400) {
    let from = null;
    for (const c of clients.values()) // small player counts, linear scan is fine
      if (c.udp && c.udp.port === rinfo.port && c.udp.address === rinfo.address) { from = c; break; }
    if (!from || !from.room) return;
    const now = Date.now();
    from.relayBudget = Math.min(RELAY_BYTES_PER_SEC, from.relayBudget + (now - from.relayAt) * RELAY_BYTES_PER_SEC / 1000);
    from.relayAt = now;
    if (from.relayBudget < msg.length) return;
    from.relayBudget -= msg.length;
    const target = clients.get(msg.readUInt32LE(1));
    if (!target || target.room !== from.room || !target.udp) return;
    const out = Buffer.allocUnsafe(msg.length);
    out[0] = 0x03; out.writeUInt32LE(from.id, 1); msg.copy(out, 5, 5);
    udp.send(out, target.udp.port, target.udp.address);
  }
});
udp.bind(UDP_PORT, () => console.log(`lobby UDP ${UDP_PORT}`));
