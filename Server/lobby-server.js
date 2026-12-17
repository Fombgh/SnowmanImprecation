// Snowman Imprection - lobby server (release build)
// This server does NOT run the game. The headsets do. It only:
//   1. Matches players into rooms by code (max 20 per room). Each game mode (Survival, Be the
//      Monster) has its own rooms: join/quickjoin/list take an optional "mode" number (0 = Survival).
//   2. Tells each headset the internet address of the others so they can link directly.
//   3. Relays packets for pairs of headsets whose routers block a direct link.
//   4. Runs a quick upload speed test so each headset knows its share of the work.
//   5. Keeps players safe: name and room code filter, rate limits, bans, player reports.
// Needs only Node.js 18+ (no npm packages). Run:  node lobby-server.js
// Ports: TCP 7777 (control), UDP 7778 (address discovery + relay). Open both on your firewall.
//
// Settings (environment variables, all optional):
//   TCP_PORT=7777  UDP_PORT=7778     ports
//   MIN_BUILD=0                      reject game builds older than this ("Update the game")
//   MAX_PER_IP=12                    connections from one internet address (a house can have many headsets)
//   DATA_DIR=./data                  where bans.json, reports.jsonl and words.txt live
//   ID_SECRET=<random>               makes the public player ids; set it once so ids stay the same after restarts
//
// Files in DATA_DIR:
//   bans.json     {"uids": ["<player pid or install id>"], "ips": ["1.2.3.4"]}   re-read every 30 s
//   reports.jsonl one line per in-game report (who, whom, why, room, time)
//   words.txt     extra blocked words for names and room codes, one per line

'use strict';
const net = require('net');
const dgram = require('dgram');
const crypto = require('crypto');
const fs = require('fs');
const path = require('path');

const TCP_PORT = +process.env.TCP_PORT || 7777;
const UDP_PORT = +process.env.UDP_PORT || 7778;
const MIN_BUILD = +process.env.MIN_BUILD || 0;
const MAX_PER_IP = +process.env.MAX_PER_IP || 12;
const DATA_DIR = process.env.DATA_DIR || path.join(__dirname, 'data');
const ID_SECRET = process.env.ID_SECRET || loadOrMakeSecret();
const MAX_PLAYERS = 20;
const CODE_RE = /^[A-Z0-9]{3,10}$/;
const RELAY_BYTES_PER_SEC = 96 * 1024; // per player cap, stops abuse of the relay
const MSG_PER_SEC = 20, MSG_BURST = 60; // control messages per connection
const MAX_LINE = 256 * 1024;            // the upload test line is ~150 KB
const PROTOCOL = 1;

let nextId = 1;
const clients = new Map();  // id -> client
const rooms = new Map();    // key -> { key, code, mode, isPrivate, members:Set<id> }
// Game modes (0 = Survival, 1 = Be the Monster, ...) share room codes but not rooms: code ABC in
// Survival and code ABC in Be the Monster are two different rooms. key = code (mode 0) or "mode:code".
const MAX_MODE = 15;
function cleanMode(m) { m = m | 0; return m >= 0 && m <= MAX_MODE ? m : 0; }
function roomKey(code, mode) { return mode ? mode + ':' + code : code; }
const byToken = new Map();  // hex token -> client
const byAddr = new Map();   // "ip:port" (UDP) -> client
const perIp = new Map();    // ip -> open connections
let bans = { uids: new Set(), ips: new Set() };
let stats = { relayBytes: 0, reports: 0, joins: 0 };

// ------------------------------------------------------------------ data files
function loadOrMakeSecret() {
  try {
    fs.mkdirSync(DATA_DIR, { recursive: true });
    const f = path.join(DATA_DIR, 'id-secret.txt');
    if (fs.existsSync(f)) return fs.readFileSync(f, 'utf8').trim();
    const s = crypto.randomBytes(24).toString('hex');
    fs.writeFileSync(f, s);
    return s;
  } catch { return crypto.randomBytes(24).toString('hex'); }
}

function loadBans() {
  try {
    const j = JSON.parse(fs.readFileSync(path.join(DATA_DIR, 'bans.json'), 'utf8'));
    bans = { uids: new Set((j.uids || []).map(String)), ips: new Set((j.ips || []).map(String)) };
  } catch { /* no bans file yet */ }
  for (const c of clients.values()) if (isBanned(c)) kick(c, 'banned', 'You are banned');
}

// Kept short and mild on purpose: it catches the obvious stuff in 3-12 letter names and codes.
// Add your own words to DATA_DIR/words.txt (one per line, letters only).
const BASE_WORDS = ['fuck', 'shit', 'cunt', 'nigg', 'nigga', 'fag', 'faggot', 'rape', 'rapist', 'nazi', 'hitler',
  'kkk', 'porn', 'penis', 'vagina', 'dick', 'cock', 'pussy', 'bitch', 'whore', 'slut', 'retard', 'kys', 'killyourself',
  'pedo', 'molest', 'sex', 'cum', 'tits', 'boob', 'anal', 'dildo', 'chink', 'spic', 'kike', 'tranny'];
let words = BASE_WORDS;
function loadWords() {
  try {
    const extra = fs.readFileSync(path.join(DATA_DIR, 'words.txt'), 'utf8').split(/\r?\n/)
      .map(w => w.trim().toLowerCase().replace(/[^a-z]/g, '')).filter(w => w.length >= 3);
    words = BASE_WORDS.concat(extra);
  } catch { words = BASE_WORDS; }
}
function isRude(s) {
  // fold common number-for-letter swaps so "SH1T" is caught too
  const t = String(s).toLowerCase().replace(/0/g, 'o').replace(/1/g, 'i').replace(/3/g, 'e').replace(/4/g, 'a')
    .replace(/5/g, 's').replace(/7/g, 't').replace(/8/g, 'b').replace(/[^a-z]/g, '');
  return words.some(w => t.includes(w));
}
function cleanName(n) {
  n = String(n || '').replace(/[\u0000-\u001f\u007f<>]/g, '').trim().slice(0, 24);
  if (!n || isRude(n)) n = 'SNOWMAN' + (1000 + crypto.randomInt(9000));
  return n;
}

loadBans(); loadWords();
setInterval(() => { loadBans(); loadWords(); }, 30000).unref();

// ------------------------------------------------------------------ helpers
function send(c, obj) {
  if (!c.sock.destroyed) c.sock.write(JSON.stringify(obj) + '\n');
}
function kick(c, err, msg) { send(c, { t: 'error', err, msg }); c.sock.end(); setTimeout(() => c.sock.destroy(), 1000); }
function roomOf(c) { return c.room ? rooms.get(c.room) : null; }
function isBanned(c) { return bans.ips.has(c.ip) || (c.uid && bans.uids.has(c.uid)) || (c.pid && bans.uids.has(c.pid)); }
function publicId(uid) { return crypto.createHmac('sha256', ID_SECRET).update(uid).digest('hex').slice(0, 16); }
function peerInfo(c) {
  return { id: c.id, pid: c.pid, name: c.name, headset: c.headset, weight: c.weight,
           ip: c.udp ? c.udp.address : '', port: c.udp ? c.udp.port : 0,
           lip: c.lip || '', lport: c.lport || 0 };
}
function broadcast(room, obj, exceptId) {
  for (const id of room.members) if (id !== exceptId) send(clients.get(id), obj);
}
function randomCode(mode = 0) {
  const a = 'ABCDEFGHJKLMNPQRSTUVWXYZ23456789';
  let s; do { s = ''; for (let i = 0; i < 5; i++) s += a[crypto.randomInt(a.length)]; } while (rooms.has(roomKey(s, mode)) || isRude(s));
  return s;
}
function log(...a) { console.log(new Date().toISOString(), ...a); }

// ------------------------------------------------------------------ rooms
function leaveRoom(c) {
  const room = roomOf(c);
  if (!room) return;
  room.members.delete(c.id);
  c.room = null;
  broadcast(room, { t: 'peer_leave', id: c.id });
  if (room.members.size === 0) rooms.delete(room.key);
}

function joinRoom(c, code, isPrivate, createIfMissing, mode = 0) {
  mode = cleanMode(mode);
  code = String(code || '').toUpperCase().trim();
  if (!CODE_RE.test(code)) return send(c, { t: 'error', err: 'bad_code', msg: 'Codes are 3-10 letters or numbers' });
  if (isRude(code)) return send(c, { t: 'error', err: 'bad_code', msg: 'Pick a different code' });
  const now = Date.now();
  if (now - c.lastJoin < 1000) return send(c, { t: 'error', err: 'rate', msg: 'Slow down' });
  c.lastJoin = now;
  const key = roomKey(code, mode);
  let room = rooms.get(key);
  if (!room) {
    if (!createIfMissing) return send(c, { t: 'error', err: 'no_room', msg: 'Room not found' });
    room = { key, code, mode, isPrivate: !!isPrivate, members: new Set() };
    rooms.set(key, room);
  }
  if (room.members.has(c.id)) return send(c, { t: 'joined', code, mode, isPrivate: room.isPrivate, max: MAX_PLAYERS,
    peers: [...room.members].filter(id => id !== c.id).map(id => peerInfo(clients.get(id))) });
  if (room.members.size >= MAX_PLAYERS) return send(c, { t: 'error', err: 'room_full', msg: 'Room is full' });
  leaveRoom(c);
  room.members.add(c.id);
  c.room = key;
  stats.joins++;
  const peers = [...room.members].filter(id => id !== c.id).map(id => peerInfo(clients.get(id)));
  send(c, { t: 'joined', code, mode, isPrivate: room.isPrivate, max: MAX_PLAYERS, peers });
  broadcast(room, { t: 'peer_join', peer: peerInfo(c) }, c.id);
}

function quickJoin(c, mode = 0) {
  mode = cleanMode(mode);
  // fill the fullest public room that still has space, so players end up together
  let best = null;
  for (const room of rooms.values())
    if (!room.isPrivate && room.mode === mode && room.members.size < MAX_PLAYERS && !room.members.has(c.id) &&
        (!best || room.members.size > best.members.size)) best = room;
  if (best) return joinRoom(c, best.code, false, false, mode);
  joinRoom(c, randomCode(mode), false, true, mode);
}

// ------------------------------------------------------------------ messages
function handle(c, m) {
  if (m.t !== 'hello' && !c.ready) return; // must say hello first
  switch (m.t) {
    case 'hello': {
      if (c.ready) return;
      if (m.protocol !== PROTOCOL || (m.build | 0) < MIN_BUILD) return kick(c, 'old_version', 'Update the game to play online');
      c.uid = /^[0-9a-f]{32}$/.test(m.uid || '') ? m.uid : crypto.randomBytes(16).toString('hex');
      c.pid = publicId(c.uid);
      if (isBanned(c)) { log('banned player tried to connect', c.ip, c.pid); return kick(c, 'banned', 'You are banned'); }
      c.ready = true;
      c.build = m.build | 0;
      c.name = cleanName(m.name);
      c.headset = Math.max(0, Math.min(5, m.headset | 0));
      c.weight = Math.max(1, Math.min(65535, m.weight | 0));
      c.lip = /^[0-9.]{7,15}$/.test(m.lip || '') ? m.lip : ''; c.lport = Math.max(0, Math.min(65535, m.lport | 0));
      return send(c, { t: 'welcome', id: c.id, pid: c.pid, name: c.name, token: c.token, udpPort: UDP_PORT });
    }
    case 'join':      return joinRoom(c, m.code, m.isPrivate, m.create !== false, m.mode);
    case 'quickjoin': return quickJoin(c, m.mode);
    case 'leave':     leaveRoom(c); return send(c, { t: 'left' });
    case 'weight': {
      c.weight = Math.max(1, Math.min(65535, m.w | 0));
      const room = roomOf(c);
      if (room) broadcast(room, { t: 'weight', id: c.id, w: c.weight }, c.id);
      return;
    }
    case 'name': {
      c.name = cleanName(m.name);
      send(c, { t: 'name', id: c.id, name: c.name }); // tells the player if their name was changed
      const room = roomOf(c);
      if (room) broadcast(room, { t: 'name', id: c.id, name: c.name }, c.id);
      return;
    }
    case 'list': {
      const mode = cleanMode(m.mode);
      const list = [...rooms.values()].filter(r => !r.isPrivate && r.mode === mode)
        .map(r => ({ code: r.code, count: r.members.size, max: MAX_PLAYERS })).slice(0, 50);
      return send(c, { t: 'rooms', rooms: list, online: clients.size }); // online = everyone connected right now
    }
    case 'report': {
      const now = Date.now();
      c.reportTimes = (c.reportTimes || []).filter(t => now - t < 60000);
      if (c.reportTimes.length >= 5) return send(c, { t: 'error', err: 'rate', msg: 'Too many reports' });
      c.reportTimes.push(now);
      const target = clients.get(m.target | 0);
      const entry = {
        time: new Date().toISOString(), room: c.room || '',
        reporter: { pid: c.pid, name: c.name },
        target: target ? { pid: target.pid, name: target.name, ip: target.ip, room: target.room || '' } : { id: m.target | 0 },
        reason: String(m.reason || '').slice(0, 64),
      };
      try { fs.appendFileSync(path.join(DATA_DIR, 'reports.jsonl'), JSON.stringify(entry) + '\n'); } catch (e) { log('report write failed', e.message); }
      stats.reports++;
      log('REPORT', entry.reporter.name, '->', target ? target.name : m.target, entry.reason);
      return send(c, { t: 'reported', id: m.target | 0 });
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

// ------------------------------------------------------------------ TCP
const tcp = net.createServer(sock => {
  const ip = (sock.remoteAddress || '').replace(/^::ffff:/, '');
  if ((perIp.get(ip) || 0) >= MAX_PER_IP || bans.ips.has(ip)) { sock.destroy(); return; }
  perIp.set(ip, (perIp.get(ip) || 0) + 1);
  sock.setNoDelay(true);
  const c = { id: nextId++, token: crypto.randomBytes(16).toString('hex'), sock, ip, name: 'Player', ready: false,
              headset: 0, weight: 100, room: null, udp: null, buf: '', lastJoin: 0,
              msgBudget: MSG_BURST, msgAt: Date.now(), strikes: 0,
              relayBudget: RELAY_BYTES_PER_SEC, relayAt: Date.now() };
  clients.set(c.id, c); byToken.set(c.token, c);
  sock.setEncoding('utf8');
  sock.on('data', d => {
    c.buf += d;
    if (c.buf.length > MAX_LINE) return sock.destroy();
    let i;
    while ((i = c.buf.indexOf('\n')) >= 0) {
      const line = c.buf.slice(0, i); c.buf = c.buf.slice(i + 1);
      if (!line) continue;
      const now = Date.now();
      c.msgBudget = Math.min(MSG_BURST, c.msgBudget + (now - c.msgAt) * MSG_PER_SEC / 1000); c.msgAt = now;
      if (c.msgBudget < 1) { if (++c.strikes > 200) { log('flood, dropping', c.ip); return sock.destroy(); } continue; }
      c.msgBudget--;
      let m; try { m = JSON.parse(line); } catch { continue; }
      if (m && typeof m === 'object') try { handle(c, m); } catch (e) { log('handler error', e.message); }
    }
  });
  let gone = false;
  const bye = () => {
    if (gone) return; gone = true;
    leaveRoom(c); clients.delete(c.id); byToken.delete(c.token);
    if (c.udp) byAddr.delete(c.udp.address + ':' + c.udp.port);
    const n = (perIp.get(ip) || 1) - 1; if (n <= 0) perIp.delete(ip); else perIp.set(ip, n);
  };
  sock.on('close', bye); sock.on('error', bye);
  sock.setTimeout(30000, () => sock.destroy()); // clients ping every 5 s
});
tcp.maxConnections = 5000;
tcp.listen(TCP_PORT, () => log(`lobby TCP ${TCP_PORT}`));

// ------------------------------------------------------------------ UDP
//  0x01 REGISTER [token 16 bytes]           -> server learns public address, replies 0x04
//  0x02 RELAY    [target u32 LE][payload]   -> forwarded as 0x03 [from u32 LE][payload]
const udp = dgram.createSocket('udp4');
udp.on('error', e => log('udp error', e.message));
udp.on('message', (msg, rinfo) => {
  if (msg.length < 1) return;
  if (msg[0] === 0x01 && msg.length === 17) {
    const c = byToken.get(msg.subarray(1, 17).toString('hex'));
    if (!c || !c.ready) return;
    const changed = !c.udp || c.udp.address !== rinfo.address || c.udp.port !== rinfo.port;
    if (changed && c.udp) byAddr.delete(c.udp.address + ':' + c.udp.port);
    c.udp = { address: rinfo.address, port: rinfo.port };
    byAddr.set(rinfo.address + ':' + rinfo.port, c);
    udp.send(Buffer.from([0x04]), rinfo.port, rinfo.address);
    if (changed) {
      const room = roomOf(c);
      if (room) broadcast(room, { t: 'endpoint', peer: peerInfo(c) }, c.id);
    }
    return;
  }
  if (msg[0] === 0x02 && msg.length > 5 && msg.length <= 1400) {
    const from = byAddr.get(rinfo.address + ':' + rinfo.port);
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
    stats.relayBytes += msg.length;
  }
});
udp.bind(UDP_PORT, () => log(`lobby UDP ${UDP_PORT}`));

// ------------------------------------------------------------------ stats + shutdown
setInterval(() => {
  log(`online ${clients.size}  rooms ${rooms.size}  joins/min ${stats.joins}  relay ${(stats.relayBytes / 1024 / 60).toFixed(1)} KB/s  reports ${stats.reports}`);
  stats = { relayBytes: 0, reports: 0, joins: 0 };
}, 60000).unref();

function shutdown() {
  log('shutting down');
  for (const c of clients.values()) send(c, { t: 'error', err: 'restart', msg: 'Server restarting' });
  tcp.close(); udp.close();
  setTimeout(() => process.exit(0), 500);
}
process.on('SIGTERM', shutdown);
process.on('SIGINT', shutdown);
