'use strict';

var ipc = require('electron').ipcRenderer;

ipc.on('openjibo-startup-renderer-identity', function (_event, replyChannel, expectedUrl) {
    if (typeof replyChannel !== 'string' || !/^openjibo-startup-renderer-pid-[a-f0-9]{32}$/.test(replyChannel) ||
        typeof expectedUrl !== 'string' || !/^file:\/\/\/.+\/index\.html$/.test(expectedUrl) ||
        window.top !== window || document.URL !== expectedUrl) return;
    ipc.send(replyChannel, process.pid);
});
