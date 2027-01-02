'use strict';
/* Studio Display on a Stream Deck: eight keys and five dials for the Studio Display app.

   The app (https://github.com/didistars13/studio-display-windows) keeps a small door open, the
   named pipe \\.\pipe\StudioDisplay: it says what it is doing, one line of JSON each time
   something changes, and takes wishes the same way. This file passes the Stream Deck's presses
   and turns through that door and draws every key and dial from what comes back (draw.js),
   five or six times a second, so the pictures are alive and always true.

   With no app running the keys say NO APP, and a press starts it the way Windows does at sign-in. */

const net = require('node:net'), {execFile} = require('node:child_process');
const draw = require('./draw.js');

const arg = k => process.argv[process.argv.indexOf('-' + k) + 1];
const ws = new WebSocket('ws://127.0.0.1:' + arg('port'));
const shown = new Map();              // what is on the Stream Deck now: context -> {name, dial, last}
const held = new Map();               // dials pushed in right now: context -> was it turned meanwhile?
let state = null, pipe = null, buffer = '', frame = 0, asked = 0, deckShown = 0;

/* ---- the app's door --------------------------------------------------------------------------- */

function connect() {
  const p = net.connect('\\\\.\\pipe\\StudioDisplay');
  p.setEncoding('utf8');
  p.on('connect', () => { pipe = p; buffer = ''; });
  p.on('data', chunk => {
    buffer += chunk;
    for (let end; (end = buffer.indexOf('\n')) >= 0;) {
      const line = buffer.slice(0, end);
      buffer = buffer.slice(end + 1);
      try { state = JSON.parse(line); } catch { continue; }
      paint();
    }
    if (buffer.length > 65536) buffer = '';
  });
  p.on('error', () => {});
  p.on('close', () => {
    if (pipe === p) { pipe = null; state = null; paint(); }
    setTimeout(connect, 2000);
  });
}

function wish(w) {
  if (pipe && state) { pipe.write(JSON.stringify(w) + '\n'); return; }
  if (Date.now() - asked < 8000) return;                 // no app: start it, and give it time to come up
  asked = Date.now();
  execFile('schtasks.exe', ['/run', '/tn', 'Studio Display'], {windowsHide: true}, () => {});
}

/* ---- what each press and turn means -------------------------------------------------------------- */

const PRESS = {
  dark: () => ({do: 'dark'}),
  auto: () => ({do: 'mode', to: 'auto'}),
  clock: () => ({do: 'mode', to: 'schedule'}),
  manual: () => ({do: 'mode', to: 'manual'}),
  follow: () => ({do: 'follow'}),
  blur: () => ({do: 'blur'}),
  camera: () => ({do: 'camera'}),
  lid: () => ({do: 'lid'}),
  // a dial pushed in
  level: () => ({do: 'mode', to: state && state.mode === 'auto' ? 'manual' : 'auto'}),
  zoom: () => ({do: 'follow'}),
  soft: () => ({do: 'blur'}),
  day: () => ({do: 'mode', to: state && state.mode === 'schedule' ? 'manual' : 'schedule'}),
  deck: () => ({do: 'dark'})
};
const TURN = {
  level: ticks => ({do: 'level', by: 0.02 * ticks}),
  zoom: ticks => ({do: 'zoom', by: 0.04 * ticks}),
  soft: ticks => ({do: 'blurStrength', by: 0.04 * ticks}),
  day: ticks => ({do: 'clock', by: 0.02 * ticks}),
  deck: ticks => ({do: 'deckLight', by: 0.02 * ticks})
};
const TAP = {                                              // a finger on the strip above a dial
  level: () => ({do: 'dark'}),
  zoom: () => ({do: 'camera'}),
  soft: () => ({do: 'blur'}),
  day: () => ({do: 'mode', to: 'schedule'})
};

/* ---- drawing ---------------------------------------------------------------------------------- */

function paint() {
  if (ws.readyState !== 1 || ws.bufferedAmount > 200000) return;
  for (const [context, it] of shown) {
    let event, payload;
    if (it.dial) {
      // The brightness dial, pushed in and turned, is the knob for the Stream Deck's own light:
      // for a moment it shows that instead.
      const deck = it.name === 'level' && Date.now() < deckShown;
      event = 'setFeedback';
      payload = {art: draw.dial(deck ? 'deck' : it.name, state, frame), ...draw.words(deck ? 'deck' : it.name, state)};
      if (deck) payload.device = 'DECK LIGHT';
    } else {
      event = 'setImage';
      payload = {image: 'data:image/svg+xml;charset=utf8,' + draw.key(it.name, state, frame), target: 0};
    }
    const text = JSON.stringify(payload);
    if (text === it.last) continue;                        // nothing moved in this one
    it.last = text;
    ws.send(JSON.stringify({event, context, payload}));
  }
}

/* ---- the Stream Deck ---------------------------------------------------------------------------- */

ws.onopen = () => ws.send(JSON.stringify({event: arg('registerEvent'), uuid: arg('pluginUUID')}));
ws.onclose = () => process.exit();
ws.onmessage = e => {
  const m = JSON.parse(e.data);
  const name = typeof m.action === 'string' ? m.action.slice(m.action.lastIndexOf('.') + 1) : '';
  if (m.event === 'willAppear') {
    if (!(name in draw.KEYS) && !(name in draw.DIALS)) return;
    shown.set(m.context, {name, dial: m.payload.controller === 'Encoder', last: ''});
    paint();
  } else if (m.event === 'willDisappear') {
    shown.delete(m.context);
  } else if (m.event === 'keyDown') {
    if (PRESS[name]) wish(PRESS[name]());
  } else if (m.event === 'dialDown') {
    held.set(m.context, false);                          // a push counts when the dial is let go ...
  } else if (m.event === 'dialUp') {
    const turned = held.get(m.context);
    held.delete(m.context);
    if (turned === false && PRESS[name]) wish(PRESS[name]());   // ... unless it was turned while held
  } else if (m.event === 'dialRotate') {
    if (!Number.isInteger(m.payload.ticks)) return;
    if (m.payload.pressed) held.set(m.context, true);
    if (m.payload.pressed && name === 'level') {           // pushed in and turned: the Stream Deck's own light
      deckShown = Date.now() + 1800;
      wish(TURN.deck(m.payload.ticks));
      paint();
    } else if (TURN[name]) wish(TURN[name](m.payload.ticks));
  } else if (m.event === 'touchTap') {
    if (TAP[name]) wish(TAP[name]());
  }
};

connect();
setInterval(() => { if (shown.size) { frame = (frame + 1) % draw.FRAMES; paint(); } }, 160);
