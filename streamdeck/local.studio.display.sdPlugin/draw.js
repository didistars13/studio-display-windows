'use strict';
/* The living icons of the Studio Display page, drawn as small vector pictures (SVG) five or six
   times a second from what the app says it is doing. Nothing here is a stored picture: the
   slider's knob sits where the brightness is, the clock shows the time, the frame follows the
   head only while the camera follows you.

   key(name, state, frame)  -> the 144 x 144 picture of one key
   dial(name, state, frame) -> the 84 x 84 picture beside a dial's words
   Only plain shapes are used (no filters, masks or styles): the Stream Deck's own SVG reader
   knows no more than that. */

const TAU = Math.PI * 2;
const FRAMES = 24;                        // one loop of every animation, 160 ms a frame
const n = v => Math.round(v * 10) / 10;
const clamp = (v, lo, hi) => Math.max(lo, Math.min(hi, v));
const hex = c => [1, 3, 5].map(i => parseInt(c.slice(i, i + 2), 16));
const mix = (a, b, t) => '#' + hex(a).map((v, i) => Math.round(v + (hex(b)[i] - v) * t).toString(16).padStart(2, '0')).join('');
const NIGHT = '#0a0e18';

/* What each key is: its colour, its word, and when it is "on" (white rim). */
const KEYS = {
  dark:   {c: '#b9a4ff', label: 'SCREEN OFF', size: 18, on: s => s.dark},
  auto:   {c: '#ffb454', label: 'AUTO',       on: s => s.mode === 'auto'},
  clock:  {c: '#7ad4ff', label: 'CLOCK',      on: s => s.mode === 'schedule'},
  manual: {c: '#79f5cf', label: 'MANUAL',     on: s => s.mode === 'manual'},
  follow: {c: '#a8e86b', label: 'FOLLOW',     on: s => s.follow},
  blur:   {c: '#ff8fc7', label: 'BLUR',       on: s => s.blur},
  camera: {c: '#46e0ff', label: 'CAMERA',     on: s => s.cameraOpen},
  lid:    {c: '#ffe08a', label: 'LID',        on: s => s.lid}
};
const DIALS = {
  level: {c: '#ffb454'},
  zoom:  {c: '#a8e86b'},
  soft:  {c: '#ff8fc7'},
  day:   {c: '#7ad4ff'},
  deck:  {c: '#46ffce'}                 // the Stream Deck's own light
};
/* With no app to ask, everything is shown as it would be at rest. */
const REST = {connected: false, level: 0.4, nits: 0, mode: '', dark: false, lux: -1, lid: false, awake: false,
  follow: false, zoom: 1.5, zoomMin: 1, zoomMax: 2.2, blur: false, blurStrength: 0.5, camera: 'off',
  cameraOpen: false, mic: false, isDay: true, dayLevel: 0.6, nightLevel: 0.35, deck: -1, deckFound: false};

const line = (x1, y1, x2, y2, c, w, o = 1) =>
  `<line x1="${n(x1)}" y1="${n(y1)}" x2="${n(x2)}" y2="${n(y2)}" stroke="${c}" stroke-width="${w}" stroke-linecap="round" opacity="${n(o)}"/>`;
const circle = (x, y, r, fill, o = 1, stroke = 'none', w = 0) =>
  `<circle cx="${n(x)}" cy="${n(y)}" r="${n(r)}" fill="${fill}" opacity="${n(o)}" stroke="${stroke}" stroke-width="${w}"/>`;
const path = (d, stroke, w, fill = 'none', o = 1) =>
  `<path d="${d}" stroke="${stroke}" stroke-width="${w}" fill="${fill}" stroke-linecap="round" stroke-linejoin="round" opacity="${n(o)}"/>`;

/* ---- the pictures themselves, drawn round (cx, cy) at size 1 = a key's icon -------------------- */

function sun(cx, cy, c, level, turn, k = 1) {
  const core = (9 + 7 * level) * k, far = core + (6 + 8 * level) * k;
  let out = circle(cx, cy, core, c);
  for (let i = 0; i < 8; i++) {
    const a = TAU * (i / 8 + turn / 8);
    out += line(cx + Math.cos(a) * (core + 5 * k), cy + Math.sin(a) * (core + 5 * k),
                cx + Math.cos(a) * far, cy + Math.sin(a) * far, c, 4 * k);
  }
  return out;
}

function moon(cx, cy, r, c, behind, tilt = 0) {
  return `<g transform="rotate(${n(tilt)} ${n(cx)} ${n(cy)})">` + circle(cx, cy, r, c) +
    circle(cx + r * 0.48, cy - r * 0.3, r * 0.86, behind) + '</g>';
}

const ICON = {
  dark(s, p, c, tile) {
    const wave = Math.sin(TAU * p), screen = s.dark ? '#04050a' : tile;
    let out = `<rect x="40" y="28" width="64" height="46" rx="7" fill="${screen}" stroke="${c}" stroke-width="4"/>` +
      line(72, 76, 72, 85, c, 4) + line(58, 87, 86, 87, c, 4) +
      moon(70, 51, 12, s.dark ? '#ffffff' : c, screen, s.dark ? -18 : -18 + 9 * wave);
    [[54, 40, 0], [91, 44, 0.33], [86, 62, 0.66]].forEach(([x, y, o]) =>
      out += circle(x, y, 1.9, '#ffffff', 0.25 + 0.75 * Math.abs(Math.sin(TAU * (p + o)))));
    return out;
  },
  auto(s, p, c) {
    return sun(72, 56, c, s.connected ? s.level : 0.4, p) +
      circle(72, 56, 4.5, '#ffffff', 0.55 + 0.45 * Math.sin(TAU * p * 2));        // the sensor's eye
  },
  clock(s, p, c) {
    const now = s.at ? new Date(s.at) : new Date(), m = now.getMinutes() + now.getSeconds() / 60, h = now.getHours() % 12 + m / 60;
    const hand = (turns, len, w, col) => {
      const a = TAU * turns - TAU / 4;
      return line(72, 56, 72 + Math.cos(a) * len, 56 + Math.sin(a) * len, col, w);
    };
    let out = circle(72, 56, 25, 'none', 1, c, 4);
    for (let i = 0; i < 4; i++) {
      const a = TAU * i / 4;
      out += line(72 + Math.cos(a) * 19, 56 + Math.sin(a) * 19, 72 + Math.cos(a) * 21, 56 + Math.sin(a) * 21, c, 3, 0.7);
    }
    const a = TAU * p - TAU / 4;                                                  // the seconds go round the rim
    out += hand(h / 12, 11, 4.5, '#ffffff') + hand(m / 60, 17, 3.5, '#ffffff') + circle(72, 56, 3, c) +
      circle(72 + Math.cos(a) * 25, 56 + Math.sin(a) * 25, 3.6, '#ffffff');
    return out + (s.isDay ? circle(112, 30, 6, '#ffd36b') : moon(112, 30, 7, '#cfd8ff', NIGHT));
  },
  manual(s, p, c) {
    const level = s.connected ? s.level : 0.4, x = 36 + 72 * level;
    return line(36, 62, 108, 62, mix(c, NIGHT, 0.7), 7) + line(36, 62, x, 62, c, 7) +
      circle(x, 62, 10.5 + 1.2 * Math.sin(TAU * p), '#ffffff', 1, c, 3) +
      `<text x="72" y="42" text-anchor="middle" font-family="Segoe UI" font-size="19" font-weight="bold" fill="${c}">${Math.round(level * 100)}%</text>`;
  },
  follow(s, p, c) {
    const live = s.follow, a = TAU * p;
    const head = 72 + (live ? 15 * Math.sin(a) : 0), frame = 72 + (live ? 15 * Math.sin(a - 0.75) : 0);
    const seen = s.camera === 'following' ? '#ffffff' : mix('#ffffff', NIGHT, live ? 0.15 : 0.45);
    let out = circle(head, 50, 8.5, seen) + path(`M${n(head - 14)} 76 Q${n(head)} 56 ${n(head + 14)} 76`, seen, 5);
    [[-1, -1], [1, -1], [1, 1], [-1, 1]].forEach(([dx, dy]) => {
      const x = frame + dx * 27, y = 56 + dy * 24;
      out += path(`M${n(x)} ${n(y - dy * 10)} L${n(x)} ${n(y)} L${n(x - dx * 10)} ${n(y)}`, c, 4.5);
    });
    return out;
  },
  blur(s, p, c) {
    const on = s.blur, size = on ? 6 + 11 * s.blurStrength : 5, a = TAU * p;
    let out = '';
    [[45 + 4 * Math.sin(a), 44, 0], [100 + 4 * Math.cos(a), 52, 1], [84, 33 + 3 * Math.sin(a + 1), 2], [52, 70 + 2 * Math.cos(a), 3]].forEach(([x, y, i]) =>
      out += on ? circle(x, y, size * (0.8 + 0.12 * i), c, 0.22 + 0.1 * Math.sin(a + i))
                : circle(x, y, size, 'none', 0.8, c, 2.5));
    return out + circle(72, 49, 10, '#ffffff') + path('M50 80 Q72 54 94 80 Z', '#ffffff', 2, '#ffffff');
  },
  camera(s, p, c) {
    const a = TAU * p, running = s.camera === 'following' || s.camera === 'searching' || s.camera === 'starting';
    let out = circle(72, 56, 25, 'none', 1, c, 4) + circle(72, 56, 14, 'none', 1, c, 3) +
      circle(72, 56, 6 + 1.5 * Math.sin(a), running ? '#ffffff' : c) +
      circle(72 + Math.cos(a) * 19.5, 56 + Math.sin(a) * 19.5, 3, '#ffffff', 0.9);    // light going round the lens
    if (running) out += circle(34, 28, 6, '#ff5a6e', 0.35 + 0.65 * Math.abs(Math.sin(a)));
    return out;
  },
  lid(s, p, c) {
    const a = TAU * p, open = (s.lid ? 14 : 62) + 5 * Math.sin(a), rad = open * Math.PI / 180;
    let out = line(42, 76, 102, 76, c, 5.5) + line(46, 73, 46 + Math.cos(rad) * 54, 73 - Math.sin(rad) * 54, c, 5.5);
    if (s.lid) {                                           // closed, and the laptop is still awake: a little star of light
      const glow = s.awake ? 0.6 + 0.4 * Math.sin(a * 2) : 0.3;
      out += circle(72, 42, 5.5, '#ffffff', glow);
      for (let i = 0; i < 6; i++) {
        const r = TAU * i / 6 + a / 6;
        out += line(72 + Math.cos(r) * 10, 42 + Math.sin(r) * 10, 72 + Math.cos(r) * 15, 42 + Math.sin(r) * 15, '#ffffff', 3, glow);
      }
    }
    return out;
  }
};

/* ---- a whole key -------------------------------------------------------------------------- */

function key(name, state, frame, bare = false) {
  const k = KEYS[name], s = state || REST, p = (frame % FRAMES) / FRAMES;
  const on = !!(state && k.on(s)), asleep = !state;
  const tile = mix(k.c, NIGHT, on ? 0.80 : 0.90), glow = (on ? 0.5 : 0.22) + 0.08 * Math.sin(TAU * p);
  const body = ICON[name](s, p, k.c, tile);
  if (bare)
    return `<svg xmlns="http://www.w3.org/2000/svg" width="96" height="96" viewBox="24 10 96 96">${body}</svg>`;
  return `<svg xmlns="http://www.w3.org/2000/svg" width="144" height="144" viewBox="0 0 144 144">` +
    `<defs><radialGradient id="g"><stop offset="0" stop-color="${k.c}" stop-opacity="${n(glow)}"/><stop offset="1" stop-color="${k.c}" stop-opacity="0"/></radialGradient></defs>` +
    `<rect x="${on ? 4 : 3}" y="${on ? 4 : 3}" width="${on ? 136 : 138}" height="${on ? 136 : 138}" rx="24" fill="${tile}" stroke="${on ? '#ffffff' : mix(k.c, NIGHT, 0.5)}" stroke-width="${on ? 5 : 2}"/>` +
    circle(72, 56, 50, 'url(#g)') +
    `<g opacity="${asleep ? 0.4 : 1}">${body}</g>` +
    `<text x="72" y="126" text-anchor="middle" font-family="Segoe UI" font-size="${k.size || 21}" font-weight="bold" fill="${asleep ? '#8b93a7' : '#ffffff'}">${asleep ? 'NO APP' : k.label}</text>` +
    `</svg>`;
}

/* ---- the picture beside a dial's words, and the words ---------------------------------------- */

function dial(name, state, frame) {
  const c = DIALS[name].c, s = state || REST, p = (frame % FRAMES) / FRAMES, a = TAU * p;
  let body = '';
  if (name === 'level') {
    body = s.dark ? moon(42, 42, 17, '#cfd8ff', '#0c1220', -18 + 6 * Math.sin(a)) : sun(42, 42, c, s.level, p, 1.25);
  } else if (name === 'zoom') {
    const t = clamp((s.zoom - s.zoomMin) / Math.max(0.01, s.zoomMax - s.zoomMin), 0, 1), half = 34 - 15 * t;
    const sway = s.follow ? 4 * Math.sin(a) : 0, white = s.follow ? '#ffffff' : '#7c8499';
    body = circle(42 + sway, 38, 7 + 4 * t, white) + path(`M${n(28 + sway - 3 * t)} 62 Q${n(42 + sway)} ${n(44 - 4 * t)} ${n(56 + sway + 3 * t)} 62`, white, 4.5);
    [[-1, -1], [1, -1], [1, 1], [-1, 1]].forEach(([dx, dy]) => {
      const x = 42 + dx * half, y = 42 + dy * half * 0.86;
      body += path(`M${n(x)} ${n(y - dy * 9)} L${n(x)} ${n(y)} L${n(x - dx * 9)} ${n(y)}`, s.follow ? c : '#7c8499', 4);
    });
  } else if (name === 'soft') {
    const size = s.blur ? 5 + 12 * s.blurStrength : 4.5;
    [[20 + 3 * Math.sin(a), 26, 0], [64 + 3 * Math.cos(a), 30, 1], [52, 14 + 2 * Math.sin(a + 1), 2], [22, 58, 3]].forEach(([x, y, i]) =>
      body += s.blur ? circle(x, y, size * (0.8 + 0.1 * i), c, 0.26 + 0.1 * Math.sin(a + i)) : circle(x, y, size, 'none', 0.8, '#7c8499', 2.2));
    body += circle(42, 38, 9, '#ffffff') + path('M22 68 Q42 44 62 68 Z', '#ffffff', 2, '#ffffff');
  } else if (name === 'deck') {
    // A lamp: a ring with a core and rays that turn; larger the brighter. A moon while the screen is dark.
    const lit = s.deck >= 0 ? s.deck : 0.5, ring = 10 + 5 * lit;
    if (s.dark) body = moon(42, 42, 17, '#cfd8ff', '#0c1220', -18 + 6 * Math.sin(a));
    else {
      body = circle(42, 42, ring, 'none', 1, c, 4.5) + circle(42, 42, 3.5 + 2.5 * lit, c);
      for (let i = 0; i < 8; i++) {
        const r = TAU * (i / 8 + p / 8);
        body += line(42 + Math.cos(r) * (ring + 7), 42 + Math.sin(r) * (ring + 7), 42 + Math.cos(r) * (ring + 12 + 6 * lit), 42 + Math.sin(r) * (ring + 12 + 6 * lit), c, 4);
      }
    }
  } else {
    // The day's arc with the sun or the moon on it, where the clock says it is.
    const now = s.at ? new Date(s.at) : new Date(), hours = now.getHours() + now.getMinutes() / 60;
    const along = clamp(s.isDay ? (hours - 7) / 14 : ((hours + 3) % 24) / 10, 0.06, 0.94), angle = Math.PI * (1 - along);
    const x = 42 + Math.cos(angle) * 30, y = 60 - Math.sin(angle) * 34;
    body = path('M12 60 Q42 -8 72 60', mix(c, '#0c1220', 0.45), 3) + line(8, 62, 76, 62, mix(c, '#0c1220', 0.3), 3) +
      (s.isDay ? sun(x, y, '#ffd36b', 0.25, p, 0.62) : moon(x, y, 9, '#cfd8ff', '#0c1220', -18));
  }
  return `<svg xmlns="http://www.w3.org/2000/svg" width="84" height="84" viewBox="0 0 84 84">` +
    `<g opacity="${state ? 1 : 0.4}">${body}</g></svg>`;
}

function words(name, state) {
  const s = state;
  if (!s) return {device: name === 'deck' ? 'DECK' : 'DISPLAY', reading: 'NO APP', level: 0};
  if (name === 'level') {
    const label = s.dark ? 'SCREEN OFF' : s.mode === 'auto' ? 'AUTO' : s.mode === 'schedule' ? 'CLOCK' : 'BY HAND';
    return {device: label, reading: s.connected ? Math.round(s.level * 100) + '%' : '--', level: Math.round(s.level * 100)};
  }
  if (name === 'zoom') {
    const t = clamp((s.zoom - s.zoomMin) / Math.max(0.01, s.zoomMax - s.zoomMin), 0, 1);
    return {device: 'ZOOM', reading: s.follow ? s.zoom.toFixed(1) + 'x' : 'OFF', level: s.follow ? Math.round(t * 100) : 0};
  }
  if (name === 'deck')
    return {device: 'DECK', reading: !s.deckFound ? '--' : s.dark ? 'DARK' : s.deck < 0 ? 'TURN' : Math.round(s.deck * 100) + '%', level: s.deck > 0 && !s.dark ? Math.round(s.deck * 100) : 0};
  if (name === 'soft')
    return {device: 'BLUR', reading: s.blur ? Math.round(s.blurStrength * 100) + '%' : 'OFF', level: s.blur ? Math.round(s.blurStrength * 100) : 0};
  const level = s.isDay ? s.dayLevel : s.nightLevel;
  return {device: s.isDay ? 'DAY LEVEL' : 'NIGHT LEVEL', reading: Math.round(level * 100) + '%', level: Math.round(level * 100)};
}

const uri = svg => 'data:image/svg+xml;base64,' + Buffer.from(svg, 'utf8').toString('base64');

module.exports = {KEYS, DIALS, FRAMES, key, dial, words, uri};
