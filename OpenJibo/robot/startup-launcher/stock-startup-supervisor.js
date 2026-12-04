'use strict';

var ota = require('./stock-startup-ota.js');
var proc = require('./stock-startup-process.js');
var owner = require('./ssm-startup-waiting-rollback-ipc.js');

// Only trusted SSM hooks may supply the dedicated owner channels.
// Each arm hook returns its coordinator channel after the owner has bound it.
// The skill host starts with its first navigation paused until its owner is armed.
function open(options, ssm, timeoutMs) {
    var service = ota.open(options);
    var busy = false;

    function dispatch(action) {
        if (busy) return Promise.reject(new Error('A Startup OTA operation is already active.'));
        busy = true;
        return Promise.resolve().then(action).then(function (result) {
            busy = false;
            return result;
        }, function (error) {
            busy = false;
            throw error;
        });
    }

    function requireActive(cancellation) {
        if (cancellation.cancelled) throw new Error('The Startup OTA operation expired.');
    }

    function activate(launch, pin, cancellation) {
        var expected = Object.freeze(Object.assign({}, launch, { systemBootId: launch.bootId }));
        return Promise.resolve(ssm.armLaunchWaiting(expected, cancellation)).then(function (channel) {
            requireActive(cancellation);
            var waiting = owner.observeStartupLaunchWaitingOwner(channel)(expected, cancellation.signal);
            var skill = Promise.resolve().then(function () {
                requireActive(cancellation);
                return ssm.startSkillPaused(expected, cancellation);
            }).then(function (prepared) {
                requireActive(cancellation);
                var observed = owner.observeStartupSkillOwner(prepared.channel)(expected, cancellation.signal, function (pid) {
                    requireActive(cancellation);
                    pin(proc.pin(launch, pid));
                });
                var navigation = Promise.resolve().then(function () {
                    requireActive(cancellation);
                    return prepared.navigate(cancellation);
                });
                return Promise.all([observed, navigation]).then(function (results) { return results[0]; });
            });
            return Promise.all([skill, waiting]);
        }).then(function (reports) { return { skill: reports[0], waiting: reports[1] }; });
    }

    function restore(pending, cancellation, systemBootId) {
        if (!pending.renderer) return null;
        var expected = Object.freeze(Object.assign({}, pending.invalidatedLaunch, { systemBootId: systemBootId }));
        return Promise.resolve(ssm.armRestoreWaiting(expected, cancellation)).then(function (channel) {
            requireActive(cancellation);
            var waiting = owner.observeStartupWaitingOwner(channel)(expected, cancellation.signal);
            var exit = proc.observeExit(pending, cancellation, systemBootId);
            return Promise.all([exit, waiting, ssm.restore(pending, cancellation)]);
        }).then(function (reports) { return { exit: reports[0], waiting: reports[1] }; });
    }

    return {
        run: function (packet) {
            return dispatch(function () {
                return service.runTrial(packet, proc.currentBootId(), { activate: activate, restore: restore }, timeoutMs);
            });
        },
        recover: function () {
            return dispatch(function () { return service.recover(proc.currentBootId(), restore, timeoutMs); });
        }
    };
}

module.exports = { open: open };
