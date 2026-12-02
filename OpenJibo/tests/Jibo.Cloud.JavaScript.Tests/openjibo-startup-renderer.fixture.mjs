import assert from 'node:assert/strict';
import { EventEmitter } from 'node:events';
import { runInNewContext } from 'node:vm';

export function startupRenderer(source, onIpc = () => {}) {
    const ipc = new EventEmitter();
    const signals = [];
    const requests = [];
    const sockets = [];
    const timers = new Map();
    ipc.send = (signal) => {
        signals.push(signal);
        onIpc(signal);
    };

    class Socket {
        constructor(url) {
            this.url = url;
            this.sent = [];
            this.closed = false;
            sockets.push(this);
        }

        send(message) { this.sent.push(JSON.parse(message)); }
        close() { this.closed = true; }
        open() { this.onopen(); }
        receive(data) { this.onmessage({ data }); }
    }

    const http = {
        get(options, onResponse) {
            const request = new EventEmitter();
            request.options = { ...options };
            request.abort = () => { request.aborted = true; };
            request.respond = (body, statusCode = 200) => {
                const response = new EventEmitter();
                response.statusCode = statusCode;
                response.setEncoding = (encoding) => assert.equal(encoding, 'utf8');
                onResponse(response);
                response.emit('data', body);
                response.emit('end');
            };
            requests.push(request);
            return request;
        },
    };

    runInNewContext(source, {
        process: { versions: { electron: 'fixture' } },
        WebSocket: Socket,
        require(name) {
            if (name === 'electron') return { ipcRenderer: ipc };
            assert.equal(name, 'http');
            return http;
        },
        setTimeout(handler, delay) {
            const handle = Symbol();
            assert.equal(delay, 5000);
            timers.set(handle, handler);
            return handle;
        },
        clearTimeout(handle) { timers.delete(handle); },
    });

    return {
        signals, requests, sockets,
        context(value) { ipc.emit('set-context', {}, value); },
        expire() { for (const handler of timers.values()) handler(); },
    };
}
