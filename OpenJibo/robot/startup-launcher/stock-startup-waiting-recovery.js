'use strict';

var waitingHook = require('./stock-startup-waiting-hook.js');
var supervisor = require('./stock-startup-supervisor.js');
var stockProcess = require('./stock-startup-process.js');
var stockOta = require('./stock-startup-ota.js');
var dispatch = require('./stock-startup-ssm-dispatch.js');

// Called by the trusted waiting process before its ready handler runs.
function start(config) {
    var adapter = waitingHook.createWaitingAdapter(config.socketDirectory, config.timeoutMs);
    adapter.restore = function (pending) {
        if (pending.invalidatedLaunch.bootId === stockProcess.currentBootId()) {
            throw new Error('Automatic startup recovery requires a new Linux boot.');
        }
        // The new stock process owns the baseline waiting display. Its first
        // show is released by the arm hook. The supervisor verifies that show
        // and the previous boot's renderer exit independently.
    };
    return supervisor.open(config.ota, adapter, config.timeoutMs).recover().then(function (selection) {
        if (selection.state !== 'confirmed' || config.skillsServicePort === undefined) return selection;
        return waitingHook.awaitInitialWaiting(config.timeoutMs).then(function (isCurrent) {
            return dispatch.launchConfirmed(config.skillsServicePort, selection, config.timeoutMs, function () {
                if (!isCurrent() || stockOta.open(config.ota).verifySkillLaunch(
                    selection.directory, stockProcess.currentBootId()) !== 'confirmed') {
                    throw new Error('Confirmed Startup or the waiting display changed before dispatch.');
                }
            });
        });
    });
}

module.exports = { start: start };
