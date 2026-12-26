import assert from 'node:assert/strict';
import { execFile, execFileSync } from 'node:child_process';
import { createHash } from 'node:crypto';
import { mkdirSync, mkdtempSync, readFileSync, realpathSync, rmSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import test from 'node:test';
import { fileURLToPath } from 'node:url';
import { promisify } from 'node:util';
import { runInNewContext } from 'node:vm';
import { prepareWaiting } from '../../scripts/bootstrap/prepare-stock-startup-skill-host.mjs';
import attended from '../../robot/startup-launcher/stock-startup-attended.js';
import ota from '../../robot/startup-launcher/stock-startup-ota.js';
import runner from '../../robot/startup-launcher/stock-startup-study-runner.js';
import supervisor from '../../robot/startup-launcher/stock-startup-supervisor.js';

const stockFixture = `
function ready() {
    if (!electron_1.app.isReady()) {
        events.push('stock-ready-handler');
    }
}
function createWaiting(indexPath) {
    this.skillWindow.loadURL('file://' + indexPath);
    this.skillWindow.once('did-finish-load', () => {
        this.skillWindow.show();
    });
}
ready();
`;

test('the generated waiting entry starts an opted-in operator endpoint before stock readiness', () => {
    const events = [];
    const env = { OPENJIBO_STARTUP_OTA_RECOVERY: '1' };
    const options = { attended: true };
    runInNewContext(prepareWaiting(stockFixture), {
        events, process: { env }, __dirname: '/fixture',
        electron_1: { app: { isReady: () => false } },
        log: { error: msg => assert.fail(msg) },
        require(name) {
            switch (name) {
            case 'path': return { join };
            case 'fs': return { existsSync: () => true };
            case join('/fixture', 'openjibo-startup-ota/waiting-recovery-config.js'): return options;
            case './openjibo-startup-ota/stock-startup-attended.js':
                return { start: config => {
                    assert.equal(config, options);
                    events.push('operator-entry');
                    return Promise.resolve();
                } };
            default: throw new Error('Unexpected module: ' + name);
            }
        }
    });
    assert.deepEqual(events, ['operator-entry', 'stock-ready-handler']);
    assert.equal(env.OPENJIBO_STARTUP_OTA_RECOVERY, undefined);
});

test('without attended config, stock readiness continues and the operator endpoint stays off', () => {
    const events = [];
    runInNewContext(prepareWaiting(stockFixture), {
        events, process: { env: {} }, __dirname: '/fixture',
        electron_1: { app: { isReady: () => false } },
        log: { error: msg => assert.fail(msg) },
        require(name) {
            if (name === 'path') return { join };
            if (name === 'fs') return { existsSync: () => false };
            throw new Error('Unexpected module: ' + name);
        }
    });
    assert.deepEqual(events, ['stock-ready-handler']);
});

test('the local operator entry verifies the packet, serializes commands, and invokes rollback', {
    skip: process.platform !== 'linux',
    timeout: 10000
}, async t => {
    const dir = mkdtempSync(join(realpathSync.native(tmpdir()), 'oj-attended-'));
    t.after(() => rmSync(dir, { recursive: true, force: true }));
    for (const name of ['ota', 'control', 'packet', 'packet/candidate']) mkdirSync(join(dir, name), { mode: 0o700 });
    const fixturePath = process.env.OPENJIBO_STOCK_OTA_FIXTURE;
    const fixtureSource = fileURLToPath(new URL('./stock-startup-ota.test.mjs', import.meta.url));
    const fixtureBytes = fixturePath ? readFileSync(fixturePath, 'utf8') :
        execFileSync(process.execPath, [fixtureSource, '--fixture-only'], { encoding: 'utf8' });
    const parsed = JSON.parse(fixtureBytes,
        (_, v) => v?.type === 'Buffer' ? Buffer.from(v.data) : v);
    const source = parsed.packets[0];
    const sha = value => createHash('sha256').update(value).digest('hex');
    const metadata = JSON.parse(source.metadata);
    const config = {
        ota: { root: join(dir, 'ota'), device: metadata.device, profile: metadata.profile, optedIn: true,
            converted: true, publicKey: parsed.publicKey, publicKeySha256: sha(parsed.publicKey),
            baselineHashes: parsed.baselineHashes },
        attended: { controlDirectory: join(dir, 'control'), packetDirectory: join(dir, 'packet'),
            expectedFloor: 0, observationMs: 8, approvalSha256: sha(source.metadata) },
    };
    const approval = join(dir, 'packet', 'approval.json');
    const journal = join(dir, 'ota', 'ota-state.json');
    const write = (name, value) => writeFileSync(name, value, { mode: 0o600 });
    write(approval, source.metadata);
    write(join(dir, 'packet', 'approval.sig'), source.signature);
    for (const [name, bytes] of Object.entries(source.files)) write(join(dir, 'packet', 'candidate', name), bytes);
    ota.initialize(config.ota, parsed.baselineFiles);
    const baselineJournal = readFileSync(journal);
    const change = (fields) => write(journal, JSON.stringify({ ...JSON.parse(baselineJournal), ...fields }));
    const disabled = supervisor.open({ ...config.ota, authorizeTrial() { throw new Error('disabled'); } }, {}, 20);
    await assert.rejects(disabled.run(source), /disabled/);
    assert.deepEqual(readFileSync(journal), baselineJournal);
    const oldRun = runner.run;
    const oldRollback = runner.rollback;
    t.after(() => { runner.run = oldRun; runner.rollback = oldRollback; });

    let release, active;
    const running = new Promise(resolve => { active = resolve; });
    const hold = new Promise(resolve => { release = resolve; });
    const calls = [];
    const rollbackEvidence = {
        sequence: metadata.sequence,
        launchId: 'fixture-launch',
        launchBootId: 'fixture-boot',
        recoveryBootId: 'fixture-boot',
        rendererExitVerified: true,
        waitingScreenRecheckedAfterExitProof: true,
    };
    runner.run = async (options, packet, observationMs, report) => {
        assert.equal(options, config);
        assert.deepEqual(packet, source);
        assert.equal(observationMs, 8);
        calls.push('run');
        active();
        await hold;
        report({ candidateConfirmed: true });
        change({ floor: metadata.sequence });
        return { state: 'baseline-restored', rollbackEvidence, directory: '/private/fixture' };
    };
    runner.rollback = async (options) => {
        assert.equal(options, config);
        calls.push('rollback');
        change({ floor: JSON.parse(readFileSync(journal, 'utf8')).floor });
        return { state: 'baseline-restored' };
    };

    change({ phase: 'rollback', floor: 0, launch: { fixture: true } });
    const server = await attended.start(config);
    t.after(async () => new Promise(resolve => server.close(resolve)));
    const cli = fileURLToPath(new URL('../../robot/startup-launcher/stock-startup-attended.js', import.meta.url));
    const command = async name => (await promisify(execFile)(process.execPath, [cli, config.attended.controlDirectory, name])).stdout;
    assert.match(await command('status'), /"phase":"baseline","sequenceFloor":0/);
    write(approval, Buffer.concat([source.metadata, Buffer.from(' ')]));
    await assert.rejects(command('run'), error => /approval pin does not match/.test(error.stdout));
    assert.deepEqual(calls, ['rollback']);
    write(approval, source.metadata);
    const live = promisify(execFile)(process.execPath, [cli, config.attended.controlDirectory, 'run']);
    const liveCue = new Promise((resolve, reject) => {
        let output = '';
        live.child.stdout.setEncoding('utf8').on('data', chunk => {
            output += chunk;
            if (output.includes('\n')) resolve(JSON.parse(output.split('\n')[0]));
        });
        live.then(() => reject(new Error('The trial ended before a cue was read.')), reject);
    });
    try {
        await running;
        assert.deepEqual(await liveCue, { watchScreen: true, observationMs: 8 });
        await assert.rejects(command('run'), error => /already running/.test(error.stdout));
    } finally { release(); }
    const output = (await live).stdout.trim().split('\n');
    const completed = JSON.parse(output[output.length - 1]).result;
    assert.equal(completed.state, 'baseline-restored');
    assert.deepEqual(completed.rollbackEvidence, rollbackEvidence);
    assert.equal(completed.directory, undefined);
    await assert.rejects(command('run'), error => /sequence floor/.test(error.stdout));
    change({ phase: 'rollback', floor: metadata.sequence, launch: { fixture: true } });
    assert.match(await command('rollback'), /"state":"baseline-restored"/);
    assert.deepEqual(calls, ['rollback', 'run', 'rollback']);
});
