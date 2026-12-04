'use strict';

// Runs inside the selected Node runtime. The detached host creates the fixture.
var assert = require('assert');
var crypto = require('crypto');
var fs = require('fs');
var path = require('path');
var ota = require('../../robot/startup-launcher/stock-startup-ota.js');

var args = process.argv.slice(2);
var stock = args[0] === 'stock-armv7';
assert(args.length === 3 && (stock || args[0] === 'host-fixture'));
assert.strictEqual(process.platform, 'linux');
if (stock) {
    assert.strictEqual(process.arch, 'arm');
    assert(/^v6\./.test(process.version), 'Expected the qualified stock Node major version');
}

var fixture = JSON.parse(fs.readFileSync(args[1], 'utf8'), function (_, value) {
    return value && value.type === 'Buffer' ? Buffer.from(value.data) : value;
});
var scratch = fs.realpathSync(args[2]);
var packageConfig = {
    device: '123456789012345678901234567890ab',
    profile: 'ssm-3.8.3-int-developer',
    converted: true,
    optedIn: true,
    publicKey: fixture.publicKey,
    publicKeySha256: crypto.createHash('sha256').update(fixture.publicKey).digest('hex'),
    baselineHashes: fixture.baselineHashes,
    now: function () { return 1800000000000; }
};
var boot = '11111111-1111-4111-8111-111111111111';
var restartedBoot = '22222222-2222-4222-8222-222222222222';
function state(name) {
    var options = Object.assign({}, packageConfig, { root: path.join(scratch, name) });
    fs.mkdirSync(options.root, 448);
    ota.initialize(options, fixture.baselineFiles);
    return options;
}
function identity(launch) {
    return Object.assign({}, launch, { systemBootId: launch.bootId, pid: 123, startTicks: '429' });
}
function current() { return true; }
function restored(pending, cancellation, systemBootId) {
    var launch = pending.invalidatedLaunch;
    return {
        exit: Object.assign({}, launch, pending.renderer, { systemBootId: systemBootId, exitObserved: true }),
        waiting: Object.assign({}, launch, { systemBootId: systemBootId,
            waitingScreenVisible: true, isCurrent: current })
    };
}

function checkConfirmation() {
    var options = state('confirm');
    return ota.open(options).runTrial(fixture.packets[0], boot, {
        activate: function (launch, pin) {
            pin(identity(launch));
            return {
                skill: Object.assign({}, launch, { initDone: true, rendererVisible: true, isCurrent: current }),
                waiting: Object.assign({}, launch, { waitingScreenHidden: true, isCurrent: current })
            };
        },
        restore: function () { assert.fail('Healthy trial requested rollback'); }
    }, 3000).then(function (result) {
        assert.strictEqual(result.state, 'confirmed');
        assert.deepStrictEqual(ota.open(options).selection(), result);
    });
}

function checkTimeout() {
    var options = state('timeout');
    var service = ota.open(options);
    var cancellation;
    return service.runTrial(fixture.packets[0], boot, {
        activate: function (launch, pin, signal) {
            pin(identity(launch));
            cancellation = signal;
            return new Promise(function () {});
        },
        restore: restored
    }, 1000).then(function (result) {
        assert.strictEqual(cancellation.cancelled, true);
        assert.strictEqual(result.state, 'baseline-restored');
        assert.throws(function () { ota.open(options).begin(fixture.packets[0], boot); }, /already used/);
    });
}

function checkRestart() {
    var options = state('interrupted');
    var service = ota.open(options);
    var packet = fixture.packets[0];
    assert.throws(function () {
        service.begin(Object.assign({}, packet, { signature: Buffer.alloc(256) }), boot);
    }, /signature/);
    var launch = service.begin(packet, boot);
    service.pinRenderer(launch, identity(launch));
    var reopened = ota.open(options);
    assert.strictEqual(reopened.selection().state, 'rollback-pending');
    return reopened.recover(restartedBoot, restored, 3000).then(function (result) {
        assert.strictEqual(result.state, 'baseline-restored');
        assert.strictEqual(reopened.selection().state, 'baseline');
    });
}

Promise.resolve().then(checkConfirmation).then(checkTimeout).then(checkRestart).then(function () {
    console.log(JSON.stringify({ mode: args[0], arch: process.arch, node: process.version,
        signatureRefusal: true, confirmedOnReopen: true, timeoutRestored: true,
        replayRefused: true, interruptedBootRestored: true }));
}, function (error) {
    console.error(error.stack);
    process.exitCode = 1;
});
