'use strict';

var EventEmitter = require('events').EventEmitter;
var fs = require('fs');
var net = require('net');
var path = require('path');
var randomBytes = require('crypto').randomBytes;
var limit = 4096;

function privateDirectory(directory) {
    if (process.platform !== 'linux' || !path.isAbsolute(directory) || fs.realpathSync(directory) !== directory) {
        throw new Error('Expected a private Linux owner socket directory.');
    }
    var info = fs.lstatSync(directory);
    if (!info.isDirectory() || info.uid !== process.getuid() || (info.mode & 63) !== 0) {
        throw new Error('Expected a private Linux owner socket directory.');
    }
}

function deadline(timeoutMs) {
    if (!Number.isInteger(timeoutMs) || timeoutMs < 1 || timeoutMs > 30000) {
        throw new TypeError('Expected one bounded owner connection.');
    }
}

function channelFor(socket) {
    var channel = new EventEmitter();
    var partial = Buffer.alloc(0);
    channel.connected = true;
    channel.close = function () { socket.destroy(); };
    channel.send = function (message, done) {
        if (!channel.connected || socket.destroyed) { done(new Error('Owner socket disconnected.')); return; }
        var body = Buffer.from(JSON.stringify(message) + '\n');
        if (body.length > limit || socket.bufferSize + body.length > limit * 2) {
            done(new Error('Owner socket message exceeds the limit.'));
            channel.close();
            return;
        }
        socket.write(body, done);
    };
    socket.on('error', channel.close);
    socket.on('close', function () {
        channel.connected = false;
        channel.emit('disconnect');
    });
    socket.pause();
    channel.on('newListener', function start(event) {
        if (event !== 'message') return;
        channel.removeListener('newListener', start);
        socket.resume();
    });
    socket.on('data', function (chunk) {
        var offset = 0;
        while (offset < chunk.length && !socket.destroyed) {
            var end = chunk.indexOf(10, offset);
            var next = end < 0 ? chunk.length : end;
            if (partial.length + next - offset >= limit) { channel.close(); return; }
            var bytes = Buffer.concat([partial, chunk.slice(offset, next)]);
            if (end < 0) { partial = bytes; return; }
            partial = Buffer.alloc(0);
            var message;
            try { message = JSON.parse(bytes.toString('utf8')); }
            catch (_) { channel.close(); return; }
            if (!message || typeof message !== 'object' || Array.isArray(message)) { channel.close(); return; }
            channel.emit('message', message);
            offset = end + 1;
        }
    });
    return channel;
}

// The caller gives each trusted SSM owner a different address within a private
// directory. The endpoint accepts one peer and unlinks immediately thereafter.
function listen(directory, timeoutMs, name) {
    privateDirectory(directory);
    deadline(timeoutMs);
    if (name !== undefined && (typeof name !== 'string' || !/^[a-z0-9-]+\.sock$/.test(name))) {
        throw new TypeError('Expected a local owner socket name.');
    }
    var address = path.join(directory, name || randomBytes(8).toString('hex') + '.sock');
    if (Buffer.byteLength(address) > 107) throw new Error('Owner socket path is too long.');
    var resolvePeer;
    var peer = new Promise(function (resolve) { resolvePeer = resolve; });
    var stopped = false;
    var channel;
    var timer;
    var server = net.createServer(function (socket) {
        if (stopped || channel) { socket.destroy(); return; }
        channel = channelFor(socket);
        server.close();
        resolvePeer(channel);
    });

    function close() {
        if (stopped) return;
        stopped = true;
        clearTimeout(timer);
        if (channel) channel.close();
        if (server.listening) server.close();
        resolvePeer(null);
    }

    return new Promise(function (resolve, reject) {
        server.on('error', function (error) { close(); reject(error); });
        timer = setTimeout(close, timeoutMs);
        server.listen(address, function () {
            if (stopped) {
                server.close();
                reject(new Error('Owner listener expired before binding.'));
                return;
            }
            resolve({ address: address, peer: peer, close: close });
        });
    });
}

function connect(address, timeoutMs) {
    deadline(timeoutMs);
    if (typeof address !== 'string') throw new TypeError('Expected a private owner socket address.');
    privateDirectory(path.dirname(address));
    var info = fs.lstatSync(address);
    if (!info.isSocket() || info.uid !== process.getuid()) throw new Error('Expected an owned owner socket.');
    return new Promise(function (resolve, reject) {
        var socket = net.createConnection(address);
        var timer = setTimeout(function () { fail(new Error('Owner socket connection timed out.')); }, timeoutMs);
        function fail(error) {
            clearTimeout(timer);
            socket.destroy();
            reject(error);
        }
        socket.once('error', fail);
        socket.once('connect', function () {
            clearTimeout(timer);
            socket.removeListener('error', fail);
            resolve(channelFor(socket));
        });
    });
}

module.exports = { listen: listen, connect: connect };
