'use strict';

var ownerSocket = require('./ssm-startup-owner-socket.js');
var bindStartupSkillOwner = require('./ssm-startup-waiting-rollback-ipc.js').bindStartupSkillOwner;

// Called by the trusted skill main process in place of its first loadURL.
// The launch descriptor belongs to the local supervisor. The renderer does
// not supply the socket address, expected identity, or navigation callback.
function armPausedStartup(descriptor, options) {
    var began = process.hrtime();
    var timeout = descriptor.timeoutMs;
    var released = false;
    var finished = false;
    var channel;

    function finish() {
        if (finished) return;
        finished = true;
        if (channel) channel.close();
        if (!released) options.abandon();
    }

    return Promise.resolve().then(function () {
        return ownerSocket.connect(descriptor.address, timeout);
    }).then(function (connected) {
        channel = connected;
        var span = process.hrtime(began);
        var remaining = timeout - Math.ceil(span[0] * 1000 + span[1] / 1000000);
        if (remaining < 1 || !channel.connected) throw new Error('Paused Startup owner expired before arming.');
        bindStartupSkillOwner(channel, {
            expected: descriptor.expected,
            timeoutMs: remaining,
            ipcMain: options.ipcMain,
            getSkillWindow: options.getSkillWindow,
            navigate: function () {
                options.navigate();
                released = true;
            },
            onStopped: finish
        });
    }).catch(function (error) {
        finish();
        throw error;
    });
}

module.exports = { armPausedStartup: armPausedStartup };
