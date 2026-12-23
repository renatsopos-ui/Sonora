'use strict';

const net = require('node:net');
const fs = require('node:fs');
const path = require('node:path');
const WebSocket = require('./vendor/ws');
const action = 'com.renatsopos.sonora.toggle';
const pipe = '\\\\.\\pipe\\Sonora.LiveDSP.Control.v1';
const icons = ['off', 'live', 'mute', 'offline'].map(name =>
  'data:image/png;base64,' + fs.readFileSync(path.join(__dirname, '../static', name + '.png')).toString('base64'));

function ask(command, address) {
  return new Promise(resolve => {
    const client = net.createConnection(address);
    function done(value) {
      client.destroy();
      resolve(value);
    }
    client.setTimeout(command === 2 ? 11000 : 2000, () => done(3));
    client.once('connect', () => client.write(Buffer.from([command])));
    client.once('data', data => done(data[0]));
    client.once('error', () => done(3));
    client.once('close', () => resolve(3));
  });
}

function start(args, address = pipe) {
  const port = Number(args.port);
  if (!Number.isInteger(port) || port < 1 || port > 65535 || !args.pluginUUID || !args.registerEvent)
    throw new Error('Missing FIFINE Control Deck registration data');
  const ws = new WebSocket('ws://127.0.0.1:' + port, { maxPayload: 1048576, perMessageDeflate: false });
  const keys = new Map();
  let active = false;
  let queued = null;
  let lastPress = 0;

  function send(event, context, payload) {
    if (ws.readyState === WebSocket.OPEN) ws.send(JSON.stringify({ event, action, context, payload }));
  }

  async function refresh(key) {
    if (!keys.size) return;
    if (active) {
      if (key) queued = key;
      return;
    }
    active = true;
    try {
      const result = await ask(key ? 2 : 1, address);
      const state = result & 3;
      for (const [context, previous] of keys) {
        if (previous === state) continue;
        keys.set(context, state);
        send('setState', context, { state: state === 1 || state === 2 ? 1 : 0 });
        send('setImage', context, { image: icons[state], target: 0 });
      }
      if (key && (state === 3 || (result & 128))) send('showAlert', key, {});
    } finally {
      active = false;
      if (queued) {
        const next = queued;
        queued = null;
        if (keys.has(next)) void refresh(next);
      }
    }
  }

  ws.on('open', () => ws.send(JSON.stringify({ event: args.registerEvent, uuid: args.pluginUUID })));
  ws.on('message', raw => {
    let msg;
    try { msg = JSON.parse(raw.toString()); } catch { return; }
    if (!msg || msg.action !== action || !msg.context) return;
    const key = msg.context;
    if (msg.event === 'willAppear') {
      keys.set(key, -1);
      void refresh();
    } else if (msg.event === 'willDisappear') {
      keys.delete(key);
    } else if (msg.event === 'keyDown' && Date.now() - lastPress > 250) {
      lastPress = Date.now();
      if (!keys.has(key)) keys.set(key, -1);
      void refresh(key);
    }
  });
  const heartbeat = setInterval(() => { if (keys.size) void refresh(); }, 750);
  ws.on('close', () => clearInterval(heartbeat));
  ws.on('error', () => ws.terminate());
  return ws;
}

if (require.main === module) {
  const args = Object.create(null);
  for (let i = 2; i + 1 < process.argv.length; i++) {
    if (process.argv[i].startsWith('-')) args[process.argv[i].slice(1)] = process.argv[i + 1];
  }
  start(args);
}
module.exports = { start };
