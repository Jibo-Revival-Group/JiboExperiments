'use strict';

var assert = require('assert');
var fs = require('fs');
var path = require('path');
var EventEmitter = require('events').EventEmitter;
var randomBytes = require('crypto').randomBytes;

assert(process.platform === 'linux' && process.arch === 'arm' && process.type === 'browser' &&
    process.versions.electron === '1.0.1' && process.versions.node === '5.10.0',
    'Expected the stock ARMv7 Electron 1.0.1 browser process with Node 5.10.0.');
assert.strictEqual(process.argv.length, 3, 'Supply one empty, private scratch directory.');
var scratch = fs.realpathSync(process.argv[2]);
var permissions = fs.statSync(scratch);
assert(permissions.isDirectory() && permissions.uid === process.getuid() && (permissions.mode & 63) === 0);
assert.strictEqual(fs.readdirSync(scratch).length, 0, 'Scratch directory must be empty.');

var electron = require('electron');
var profile = path.join(scratch, 'profile');
fs.mkdirSync(profile, 448);
electron.app.setPath('userData', profile);
var waitingOwner = require('../../robot/startup-launcher/stock-startup-waiting-hook.js');
var skillOwner = require('../../robot/startup-launcher/stock-startup-skill-hook.js');
var socket = require('../../robot/startup-launcher/ssm-startup-owner-socket.js');
var ipc = require('../../robot/startup-launcher/ssm-startup-waiting-rollback-ipc.js');
var stockProcess = require('../../robot/startup-launcher/stock-startup-process.js');

var timeout = 10000;
var waitingIndex = path.join(scratch, 'waiting.html');
var skillIndex = path.join(scratch, 'index.html');
var boot = stockProcess.currentBootId();
var expected = { bootId: boot, systemBootId: boot, launchId: randomBytes(16).toString('hex'),
    skillName: 'openjibo-startup', version: '0.3.1', loadedDirectory: scratch };
fs.writeFileSync(waitingIndex, '<!doctype html><title>Waiting fixture</title>', { flag: 'wx', mode: 384 });
fs.writeFileSync(skillIndex, '<!doctype html><title>Startup fixture</title><script>' +
    'window.addEventListener("load", function () { setTimeout(function () {' +
    'require("electron").ipcRenderer.send("init-done"); }, 100); });</script>', { flag: 'wx', mode: 384 });

function cancellation() {
    var events = new EventEmitter();
    var signal = { aborted: false, addEventListener: events.on.bind(events),
        removeEventListener: events.removeListener.bind(events) };
    return { signal: signal, cancel: function () { signal.aborted = true; events.emit('abort'); } };
}

function fileUrl(file) { return 'file://' + file.split('/').map(encodeURIComponent).join('/'); }

electron.app.once('ready', function () {
    var waiting = new electron.BrowserWindow({ show: false, width: 320, height: 240 });
    var skill = new electron.BrowserWindow({ show: false, width: 320, height: 240, webPreferences: {
        preload: require.resolve('../../robot/startup-launcher/stock-startup-renderer-preload.js')
    } });
    var waitingUrl = fileUrl(waitingIndex);
    var launch = cancellation();
    var restore = cancellation();
    var adapter = waitingOwner.createWaitingAdapter(scratch, timeout);
    var listener;
    var pin;
    var trace = [];
    var deadline = setTimeout(function () { finish(new Error('Electron acceptance probe expired.')); }, 2 * timeout);
    var finished = false;

    function showSkill(event) {
        if (event.sender !== skill.webContents) return;
        trace.push('init-done');
        waiting.hide();
        skill.show();
    }

    function finish(error) {
        if (finished) return;
        finished = true;
        clearTimeout(deadline);
        launch.cancel();
        restore.cancel();
        if (listener) listener.close();
        electron.ipcMain.removeListener('init-done', showSkill);
        if (error) console.error(error.stack);
        electron.app.exit(error ? 1 : 0);
    }

    electron.ipcMain.on('init-done', showSkill);
    ['did-start-loading', 'did-navigate', 'did-finish-load', 'did-fail-load', 'crashed'].forEach(function (event) {
        skill.webContents.on(event, function () { if (trace.length < 20) trace.push(event); });
    });
    skill.webContents.on('did-navigate', function (_event, url) {
        trace.push('commit-url-match=' + (url === fileUrl(skillIndex)) +
            ' current-url-match=' + (skill.webContents.getURL() === fileUrl(skillIndex)));
    });
    waitingOwner.registerWaitingWindow(function () { return waiting; }, waitingUrl);
    waiting.webContents.once('did-finish-load', function () { waitingOwner.showInitialWaitingWindow(waiting); });
    waiting.loadURL(waitingUrl);
    waitingOwner.awaitInitialWaiting(timeout).then(function () {
        return adapter.armLaunchWaiting(expected, launch);
    }).then(function (waitingPeer) {
        var hidden = ipc.observeStartupLaunchWaitingOwner(waitingPeer)(expected, launch.signal);
        return socket.listen(scratch, timeout).then(function (endpoint) {
            listener = endpoint;
            return skillOwner.armPausedStartup({ address: endpoint.address, expected: expected, timeoutMs: timeout }, {
                ipcMain: electron.ipcMain,
                getSkillWindow: function () { return skill; },
                navigate: function () { trace.push('release-navigation'); skill.loadURL(fileUrl(skillIndex)); },
                abandon: function () { if (!skill.isDestroyed()) skill.destroy(); }
            });
        }).then(function () { return listener.peer; }).then(function (peer) {
            assert(peer, 'The real Electron owner did not attach.');
            return Promise.all([hidden, ipc.observeStartupSkillOwner(peer)(expected, launch.signal, function (pid) {
                trace.push('renderer-pid-reported');
                assert.notStrictEqual(pid, process.pid, 'Expected a separate renderer process.');
                pin = stockProcess.pin(expected, pid);
            })]);
        });
    }).then(function (reports) {
        assert(pin && reports[0] && reports[1] && reports[1].initDone && reports[1].rendererVisible,
            'Startup display proof incomplete. Events: ' + trace.join(', '));
        return Promise.all([reports[0].isCurrent(), reports[1].isCurrent()]);
    }).then(function (current) {
        assert.deepStrictEqual(current, [true, true]);
        launch.cancel();
        return adapter.armRestoreWaiting(expected, restore);
    }).then(function (peer) {
        var restored = ipc.observeStartupWaitingOwner(peer)(expected, restore.signal);
        skill.destroy();
        waiting.show();
        return restored;
    }).then(function (restored) {
        assert(restored && restored.waitingScreenVisible);
        return restored.isCurrent();
    }).then(function (current) {
        assert.strictEqual(current, true);
        console.log(JSON.stringify({ mode: 'stock-armv7-electron', electron: process.versions.electron,
            node: process.versions.node, arch: process.arch, rendererPinned: true, initDone: true,
            waitingHidden: true, waitingRestored: true }));
        finish();
    }).catch(finish);
});
