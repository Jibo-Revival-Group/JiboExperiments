'use strict';

var waitingHook = require('./stock-startup-waiting-hook.js');
var waitingRecovery = require('./stock-startup-waiting-recovery.js');

// Run from the trusted SSM waiting process after the operator observes the
// ready screen. Start one trial and restore the baseline after a short hold.
function run(config, packet, observationMs, report) {
    if (!Number.isInteger(observationMs) || observationMs < 0 || observationMs > 30000 ||
        typeof report !== 'function') {
        return Promise.reject(new TypeError('Expected an attended observation window and receipt reporter.'));
    }
    var controller = waitingRecovery.open(config);
    return waitingHook.awaitInitialWaiting(config.timeoutMs).then(function (isCurrent) {
        if (!isCurrent()) throw new Error('The stock waiting document is no longer current.');
        return controller.run(packet, function (result, restore) {
            if (result.state !== 'confirmed') {
                report({ trial: result.state, candidateConfirmed: false });
                return result;
            }
            // A receipt write failure must not leave the confirmed skill running.
            try { report({ trial: 'confirmed', candidateConfirmed: true }); }
            catch (_) { observationMs = 0; }
            return new Promise(function (resolve) { setTimeout(resolve, observationMs); })
                .then(restore)
                .then(function (rollback) {
                    report({ rollback: rollback.state, baselineRestored: rollback.state === 'baseline-restored' });
                    return rollback;
                });
        });
    });
}

function rollback(config) {
    return waitingRecovery.open(config).rollback();
}

module.exports = { run: run, rollback: rollback };
