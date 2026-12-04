'use strict';

var http = require('http');

function request(port, method, route, body, remaining) {
    return new Promise(function (resolve, reject) {
        var timeout = remaining();
        if (timeout < 1) { reject(new Error('Stock SSM dispatch expired.')); return; }
        var timer;
        var req = http.request({ hostname: '127.0.0.1', port: port, method: method, path: route, agent: false,
            headers: body ? { 'Content-Type': 'text/plain', 'Content-Length': Buffer.byteLength(body) } : {} },
        function (response) {
            var chunks = [];
            var size = 0;
            response.on('data', function (chunk) {
                size += chunk.length;
                if (size > 64 * 1024) abort('Stock SSM response is too large.');
                else chunks.push(chunk);
            });
            response.on('error', fail);
            response.on('aborted', function () { fail(new Error('Stock SSM response was interrupted.')); });
            response.on('end', function () {
                clearTimeout(timer);
                if (response.statusCode !== 200) {
                    var error = new Error('Stock SSM request returned HTTP ' + response.statusCode + '.');
                    if (response.statusCode === 503) error.code = 'SSM_STARTING';
                    reject(error);
                    return;
                }
                try { resolve(JSON.parse(Buffer.concat(chunks).toString('utf8'))); }
                catch (error) { reject(error); }
            });
        });
        function fail(error) { clearTimeout(timer); reject(error); }
        function abort(message) { fail(new Error(message)); req.abort(); }
        req.on('error', fail);
        timer = setTimeout(function () { abort('Stock SSM dispatch expired.'); }, timeout);
        req.end(body);
    });
}

function launchConfirmed(port, selection, timeoutMs, verify) {
    if (!Number.isInteger(port) || port < 1 || port > 65535 ||
        !Number.isInteger(timeoutMs) || timeoutMs < 1 || timeoutMs > 30000) {
        throw new TypeError('Expected a local stock skills-service port and a bounded dispatch.');
    }
    var began = process.hrtime();
    var skillName = 'openjibo-startup';
    function remaining() {
        var span = process.hrtime(began);
        return timeoutMs - Math.ceil(span[0] * 1000 + span[1] / 1000000);
    }
    function list() {
        return request(port, 'GET', '/skill/list', undefined, remaining).catch(function (error) {
            if ((error.code !== 'ECONNREFUSED' && error.code !== 'SSM_STARTING') || remaining() <= 50) throw error;
            return new Promise(function (resolve) { setTimeout(resolve, 50); }).then(list);
        });
    }
    return list().then(function (record) {
        if (!record || !Array.isArray(record.skills)) throw new Error('Stock SSM refused the registered skill list.');
        var matches = record.skills.filter(function (skill) { return skill && skill.name === skillName; });
        if (matches.length !== 1 || matches[0].path !== selection.directory || matches[0].version !== '0.3.1' ||
            matches[0].running !== false || record.skills.some(function (skill) { return skill && skill.running === true; })) {
            throw new Error('Stock SSM must be idle with the exact confirmed Startup package registered.');
        }
        verify();
        return request(port, 'POST', '/launch-dev', JSON.stringify({ command: skillName }), remaining);
    }).then(function (response) {
        if (!response || response.Status !== 'OK') throw new Error('Stock SSM did not acknowledge Startup launch.');
        return Object.assign({}, selection, { launchAcknowledged: true });
    });
}

module.exports = { launchConfirmed: launchConfirmed };
