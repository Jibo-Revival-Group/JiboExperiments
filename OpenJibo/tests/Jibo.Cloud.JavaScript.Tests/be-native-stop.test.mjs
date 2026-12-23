import assert from 'node:assert/strict';
import test from 'node:test';
import vm from 'node:vm';
import patchBeBundle from '../../scripts/bootstrap/patch-be-native-stop.js';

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
