(function () {
    'use strict';

    // Keep the display handshake independent so a broken asset remains visible as a failure.
    if (typeof document === 'object' && document) {
        var artwork = document.getElementById('hero-art');
        var imageStatus = document.getElementById('image-status');
        if (artwork && imageStatus) {
            var reportImage = function () {
                var decoded = artwork.naturalWidth === 460 && artwork.naturalHeight === 460;
                imageStatus.textContent = decoded ? 'Image loaded · 460 × 460 PNG' : 'Image failed to load';
            };
            artwork.addEventListener('load', reportImage);
            artwork.addEventListener('error', reportImage);
            if (artwork.complete) reportImage();
        }
    }

    if (typeof require !== 'function' || typeof process !== 'object' ||
        !process || !process.versions || !process.versions.electron ||
        typeof WebSocket !== 'function') {
        return;
    }

    var ipc = require('electron').ipcRenderer;
    var http = require('http');
    var request;
    var socket;
    var state = 'context';
    var timer = setTimeout(stop, 5000);

    function stop() {
        if (state === 'ready' || state === 'stopped') return;
        state = 'stopped';
        clearTimeout(timer);
        ipc.removeListener('set-context', onContext);
        if (request) request.abort();
        if (socket) socket.close();
    }

    function portNumber(value) {
        if (typeof value !== 'number' && typeof value !== 'string') return 0;
        if (!/^[0-9]{1,5}$/.test(String(value))) return 0;
        var port = Number(value);
        return port > 0 && port <= 65535 ? port : 0;
    }

    function connectToSkillService(port) {
        try {
            socket = new WebSocket('ws://127.0.0.1:' + port);
        } catch (_) {
            stop();
            return;
        }
        state = 'connecting';
        socket.onerror = stop;
        socket.onclose = stop;
        socket.onopen = function () {
            if (state !== 'connecting') return;
            state = 'awaiting-show';
            try {
                socket.send('{"command":"initDone"}');
            } catch (_) {
                stop();
            }
        };
        socket.onmessage = function (event) {
            if (state !== 'awaiting-show' || typeof event.data !== 'string' || event.data.length > 4096) return;
            var message;
            try {
                message = JSON.parse(event.data);
            } catch (_) {
                return;
            }
            if (!message || message.command !== 'show') return;
            state = 'ready';
            clearTimeout(timer);
            ipc.send('init-done');
        };
    }

    function onRegistry(response) {
        if (state !== 'registry') return;
        if (response.statusCode !== 200) {
            stop();
            return;
        }
        var body = '';
        response.setEncoding('utf8');
        response.on('error', stop);
        response.on('data', function (text) {
            if (state !== 'registry') return;
            body += text;
            if (body.length > 65536) stop();
        });
        response.on('end', function () {
            request = null;
            if (state !== 'registry') return;
            var registry;
            try {
                registry = JSON.parse(body);
            } catch (_) {
                stop();
                return;
            }
            var records = Array.isArray(registry) ? registry : registry && registry.records;
            var matches = Array.isArray(records) && records.filter(function (record) {
                return record && record.name === 'skills-service';
            });
            var port = matches && matches.length === 1 && portNumber(matches[0].port);
            if (port) connectToSkillService(port);
            else stop();
        });
    }

    function onContext(_event, context) {
        if (state !== 'context') return;
        var address = typeof context === 'string' ? context : context && context.registryHost;
        var match = typeof address === 'string' && /^http:\/\/(?:127\.0\.0\.1|localhost):([0-9]{1,5})\/registry\/?$/.exec(address);
        var port = match && portNumber(match[1]);
        if (!port) {
            stop();
            return;
        }
        state = 'registry';
        request = http.get({ hostname: '127.0.0.1', port: port, path: '/registry' }, onRegistry);
        request.on('error', stop);
    }

    ipc.once('set-context', onContext);
    ipc.send('get-context');
}());
