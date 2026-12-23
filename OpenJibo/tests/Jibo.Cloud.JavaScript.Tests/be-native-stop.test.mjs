import assert from 'node:assert/strict';
import test from 'node:test';
import vm from 'node:vm';
import { mkdtemp, readFile, rm, writeFile } from 'node:fs/promises';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import patchBeBundle from '../../scripts/bootstrap/patch-be-native-stop.js';
import updateBundle from '../../scripts/bootstrap/install-be-native-stop.js';

const stockHandler = `
        jibo.globalEvents.skillRelaunch.on(data => {
            const skillName = data.match.skillID;
            this.redirect(new SkillSwitchData_1.default(this.skills[skillName], data));
        });
`;

function installHandler(bundle) {
    let relaunch;
    const requested = [];
    vm.runInNewContext(bundle, {
        jibo: { globalEvents: { skillRelaunch: { on: callback => { relaunch = callback; } } } },
        skills: { '@be/nimbus': 'nimbus', '@be/idle': 'idle', '@be/radio': 'radio' },
        log: { info() {} },
        redirect: data => requested.push(data.skill),
        SkillSwitchData_1: { default: class { constructor(skill) { this.skill = skill; } } },
    });
    return { relaunch, requested };
}

const stop = { intent: 'stop', domain: 'global_commands' };

test('global Stop queues native idle without the competing empty Nimbus relaunch', () => {
    const { relaunch, requested } = installHandler(patchBeBundle(stockHandler));
    for (const cloudSkill of [null, undefined]) {
        relaunch({ match: { skillID: '@be/nimbus', onRobot: null, cloudSkill }, nlu: stop });
    }
    relaunch({ match: { skillID: '@be/idle', onRobot: true }, nlu: stop });
    assert.deepEqual(requested, ['idle']);
});

test('valid cloud and local skill relaunches still reach the scheduler', () => {
    const { relaunch, requested } = installHandler(patchBeBundle(stockHandler));
    relaunch({ match: { skillID: '@be/nimbus', onRobot: false, cloudSkill: 'answer' }, nlu: stop });
    relaunch({ match: { skillID: '@be/nimbus', onRobot: false }, nlu: { intent: 'stop', domain: 'other' } });
    relaunch({ match: { skillID: '@be/radio', onRobot: true }, nlu: { intent: 'menu' } });
    assert.deepEqual(requested, ['nimbus', 'nimbus', 'radio']);
});

test('patch is repeatable and rejects an unrecognized relaunch handler', () => {
    const patched = patchBeBundle(stockHandler);
    assert.equal(patchBeBundle(patched), patched);
    assert.throws(() => patchBeBundle(stockHandler.replace('this.redirect', 'this.launch')));
});

test('installer applies and restores the original without overwriting later edits', async t => {
    const dir = await mkdtemp(join(tmpdir(), 'openjibo-native-stop-'));
    t.after(() => rm(dir, { recursive: true, force: true }));
    const filename = join(dir, 'index.js');
    await writeFile(filename, stockHandler);

    assert.equal(updateBundle('status', filename), 'compatible-unpatched');
    assert.equal(updateBundle('apply', filename), 'applied');
    const patched = await readFile(filename, 'utf8');
    assert.equal(patched, patchBeBundle(stockHandler));
    assert.equal(updateBundle('status', filename), 'installed');
    assert.equal(updateBundle('apply', filename), 'already-installed');
    assert.equal(await readFile(filename + '.openjibo-stop-original', 'utf8'), stockHandler);

    await writeFile(filename, patched + '// later edit\n');
    assert.throws(() => updateBundle('rollback', filename), /do not match/);
    assert.equal(await readFile(filename, 'utf8'), patched + '// later edit\n');
    await writeFile(filename, patched);
    assert.equal(updateBundle('rollback', filename), 'restored');
    assert.equal(await readFile(filename, 'utf8'), stockHandler);
    assert.equal(updateBundle('rollback', filename), 'already-restored');
});
