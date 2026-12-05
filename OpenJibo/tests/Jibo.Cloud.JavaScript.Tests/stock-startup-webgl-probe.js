'use strict';

var assert = require('assert');
var fs = require('fs');
var path = require('path');
var electron = require('electron');

assert(process.platform === 'linux' && process.arch === 'arm' && process.type === 'browser' &&
    process.versions.electron === '1.0.1' && process.versions.node === '5.10.0',
    'Expected stock ARMv7 Electron 1.0.1 with Node 5.10.0.');
var args = process.argv.slice(1);
assert(args.length >= 2 && args.slice(0, -2).every(function (arg) { return /^--/.test(arg); }) &&
    path.resolve(args[args.length - 2]) === __filename,
    'Supply Electron switches before the probe and one empty, private scratch directory after it.');
var scratch = fs.realpathSync(args[args.length - 1]);
var permissions = fs.statSync(scratch);
assert(permissions.isDirectory() && permissions.uid === process.getuid() && (permissions.mode & 63) === 0);
assert.strictEqual(fs.readdirSync(scratch).length, 0, 'Scratch directory must be empty.');

var profile = path.join(scratch, 'profile');
fs.mkdirSync(profile, 448);
electron.app.setPath('userData', profile);
var index = path.join(scratch, 'webgl.html');
var documentUrl = 'file://' + index.split('/').map(encodeURIComponent).join('/');
var channel = 'openjibo-webgl-probe';

function drawPixel() {
    var ipc = require('electron').ipcRenderer;
    var canvas = document.createElement('canvas');
    canvas.width = canvas.height = 1;
    var gl = canvas.getContext('webgl', { preserveDrawingBuffer: true }) ||
        canvas.getContext('experimental-webgl', { preserveDrawingBuffer: true });
    if (!gl) { ipc.send('openjibo-webgl-probe', 'context-unavailable'); return; }
    var pixel = new Uint8Array(4);
    gl.clearColor(1, 0, 0, 1);
    gl.clear(gl.COLOR_BUFFER_BIT);
    gl.readPixels(0, 0, 1, 1, gl.RGBA, gl.UNSIGNED_BYTE, pixel);
    var valid = gl.getError() === gl.NO_ERROR && !gl.isContextLost() &&
        pixel[0] === 255 && pixel[1] === 0 && pixel[2] === 0 && pixel[3] === 255;
    ipc.send('openjibo-webgl-probe', valid ? 'pixel-verified' : 'pixel-readback-failed');
}

fs.writeFileSync(index, '<!doctype html><title>Open Jibo WebGL probe</title><script>(' +
    'function () { window.addEventListener("load", ' + drawPixel.toString() + '); })();</script>',
    { flag: 'wx', mode: 384 });

electron.app.once('ready', function () {
    var window = new electron.BrowserWindow({ show: false, width: 320, height: 240 });
    var deadline = setTimeout(function () { finish('timeout'); }, 30000);
    var finished = false;

    function finish(result) {
        if (finished) return;
        finished = true;
        clearTimeout(deadline);
        electron.ipcMain.removeListener(channel, receive);
        console.log(JSON.stringify({ mode: 'stock-armv7-webgl', result: result,
            electron: process.versions.electron, arch: process.arch }));
        electron.app.exit(result === 'pixel-verified' ? 0 : 1);
    }

    function receive(event, result) {
        if (event.sender === window.webContents && window.webContents.getURL() === documentUrl) finish(result);
    }

    electron.ipcMain.on(channel, receive);
    window.webContents.once('crashed', function () { finish('renderer-crashed'); });
    window.webContents.once('did-fail-load', function () { finish('document-load-failed'); });
    window.loadURL(documentUrl);
});
