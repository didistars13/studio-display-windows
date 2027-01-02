'use strict';
/* Writes the still pictures the Stream Deck program shows in its own lists (imgs\*.svg), the
   dials' layouts (layouts\*.json) and manifest.json, all from the one list in draw.js.

       node make-images.js            (Node 22 or newer; the Stream Deck program brings its own) */
const fs = require('fs'), path = require('path'), draw = require('./draw.js');
const here = f => path.join(__dirname, f);
const UUID = 'local.studio.display';
const still = {connected: true, level: 0.6, nits: 150, mode: '', dark: false, lux: -1, lid: true, awake: true, follow: true,
  zoom: 1.5, zoomMin: 1, zoomMax: 2.2, blur: true, blurStrength: 0.55, camera: 'waiting', cameraOpen: false, mic: true,
  isDay: true, dayLevel: 0.6, nightLevel: 0.35, deck: 0.8, deckFound: true,
  at: '2026-01-01T10:10:00'};          // the stills show ten past ten, whenever they are made
fs.mkdirSync(here('imgs'), {recursive: true});
fs.mkdirSync(here('layouts'), {recursive: true});

const KEY = {
  dark:   ['Screen off', 'Makes the screen black and as dim as it goes while the computer keeps working. Any key on the keyboard, or this one, brings it back.'],
  auto:   ['Auto', 'Brightness by the screen\'s own light sensor.'],
  clock:  ['Clock', 'Brightness by the clock: a day level and a night level.'],
  manual: ['Manual', 'Brightness by hand.'],
  follow: ['Follow', 'The camera follows you and zooms: on or off.'],
  blur:   ['Blur', 'The room behind you goes soft in the camera\'s picture: on or off.'],
  camera: ['Camera', 'Opens or closes the window that shows the camera\'s picture.'],
  lid:    ['Lid', 'Stay awake with the lid closed while the screen is attached: on or off.']
};
const DIAL = {
  level: ['Brightness', {Rotate: 'Brightness, by hand', Push: 'Auto / by hand', Touch: 'Screen off'}],
  zoom:  ['Zoom', {Rotate: 'Wide / close', Push: 'Follow on / off', Touch: 'Show the camera'}],
  soft:  ['Blur strength', {Rotate: 'Soft / strong', Push: 'Blur on / off', Touch: 'Blur on / off'}],
  day:   ['Clock level', {Rotate: 'This time of day\'s brightness', Push: 'By the clock on / off', Touch: 'By the clock'}],
  deck:  ['Deck light', {Rotate: 'The Stream Deck\'s own light', Push: 'Screen off'}, 'DECK', '#79a7ff']
};

const actions = [];
for (const [name, [title, tip]] of Object.entries(KEY)) {
  fs.writeFileSync(here(`imgs/${name}.svg`), draw.key(name, still, 4));
  fs.writeFileSync(here(`imgs/${name}Icon.svg`), draw.key(name, still, 4, true));
  actions.push({UUID: `${UUID}.${name}`, Name: title, Tooltip: tip, Icon: `imgs/${name}Icon`, Controllers: ['Keypad'],
    States: [{Image: `imgs/${name}`, ShowTitle: false}]});
}
for (const [name, [title, triggers, label, labelColour]] of Object.entries(DIAL)) {
  const art = draw.dial(name, still, 4), c = draw.DIALS[name].c;
  fs.writeFileSync(here(`imgs/${name}.svg`), art);
  fs.writeFileSync(here(`imgs/${name}Icon.svg`), art);
  fs.writeFileSync(here(`layouts/${name}.json`), JSON.stringify({id: 'studiodisplay-' + name, items: [
    {key: 'art', type: 'pixmap', rect: [3, 8, 84, 84], value: `imgs/${name}.svg`},
    {key: 'device', type: 'text', rect: [89, 12, 108, 25], color: labelColour || c, alignment: 'center', font: {size: 15, weight: 600}, value: label || title.toUpperCase()},
    {key: 'reading', type: 'text', rect: [89, 37, 108, 36], color: '#edf8ff', alignment: 'center', font: {size: 28, weight: 600}, value: '--'},
    {key: 'level', type: 'bar', rect: [96, 79, 94, 6], bar_bg_c: '#26324b', bar_fill_c: c, bar_border_c: '#26324b', value: 0}
  ]}));
  actions.push({UUID: `${UUID}.${name}`, Name: title, Icon: `imgs/${name}Icon`, Controllers: ['Encoder'],
    States: [{Image: `imgs/${name}`, ShowTitle: false}],
    Encoder: {layout: `layouts/${name}.json`, TriggerDescription: triggers}});
}
fs.writeFileSync(here('manifest.json'), JSON.stringify({
  UUID, Name: 'Studio Display', Version: '1.0.0.0', Author: 'Studio',
  Description: 'Apple Studio Display on Windows: screen off, brightness, the camera that follows you, blur.',
  Icon: 'imgs/logo', Category: 'Studio Display', CategoryIcon: 'imgs/category',
  SDKVersion: 2, CodePath: 'main.js', Nodejs: {Version: '24'},
  Software: {MinimumVersion: '7.1'}, OS: [{Platform: 'windows', MinimumVersion: '10'}],
  Actions: actions
}, null, 1));
console.log('written:', actions.length, 'actions,', fs.readdirSync(here('imgs')).length, 'pictures');
