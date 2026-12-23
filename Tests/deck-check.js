'use strict';
const assert = require('node:assert/strict');
const plugin = '../StreamDock/com.renatsopos.sonora.sdPlugin/plugin';
const { WebSocketServer } = require(plugin + '/vendor/ws');
const { start } = require(plugin + '/index.js');
const action = 'com.renatsopos.sonora.toggle';
const host = new WebSocketServer({ host: '127.0.0.1', port: 0 });
const timeout = setTimeout(() => { throw new Error('No response from Sonora action'); }, 12000);
host.on('listening', () => {
  start({ port: host.address().port, pluginUUID: 'fixture', registerEvent: 'registerPlugin' },
    '\\\\.\\pipe\\' + process.argv[2]);
});
host.on('connection', socket => {
  const send = event => socket.send(JSON.stringify({ event, action, context: 'key-7', payload: {} }));
  const states = [];
  let images = 0;
  socket.on('message', data => {
    const message = JSON.parse(data);
    switch (message.event) {
      case 'registerPlugin':
        assert.equal(message.uuid, 'fixture');
        send('willAppear');
        break;
      case 'showAlert':
        throw new Error('Plugin reported an error');
      case 'setState':
        assert.equal(message.context, 'key-7');
        states.push(message.payload.state);
        break;
      case 'setImage':
        assert.match(message.payload.image, /^data:image\/png;base64,/);
        images++;
        if (images < 3) {
          setTimeout(() => { send('keyDown'); send('keyUp'); }, 340);
        } else {
          assert.deepEqual(states, [0, 1, 0]);
          send('willDisappear');
          clearTimeout(timeout);
          socket.close();
          host.close();
          console.log('FIFINE plugin · registered, OFF > LIVE > OFF, 3 images');
        }
        break;
    }
  });
});
