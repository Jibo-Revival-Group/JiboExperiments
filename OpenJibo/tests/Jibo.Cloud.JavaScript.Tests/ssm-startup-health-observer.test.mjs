import assert from 'node:assert/strict';
import { EventEmitter } from 'node:events';
import test from 'node:test';
import observer from '../../robot/startup-launcher/ssm-startup-health-observer.js';

const expected = {
    bootId: 'trial-boot',
    launchId: 'trial-launch',
    skillName: 'openjibo-startup',
    version: '0.3.1',
    loadedDirectory: '/opt/jibo/lab releases/selected'
};

function fixture() {
    const ipcMain = new EventEmitter();
    const waiting = { isVisible: () => waiting.visible, visible: true };
    const contents = Object.assign(new EventEmitter(), {
        getURL: () => contents.url,
        url: 'file:///opt/jibo/lab%20releases/selected/index.html',
        isCrashed: () => false,
        isLoadingMainFrame: () => contents.loading,
        loading: false
    });
    const skill = { webContents: contents, isVisible: () => skill.visible, visible: false };
    let current = skill;
    function observe(timeoutMs = 500, awaitNavigation = false) {
        let cancel;
        const receipt = new Promise((resolve) => {
            cancel = observer.observeStartupHealth({
                expected, ipcMain, getWaitingWindow: () => waiting, getSkillWindow: () => current, timeoutMs,
                awaitNavigation
            }, resolve);
        });
        return { receipt, cancel };
    }
    function show() {
        waiting.visible = false;
        skill.visible = true;
    }
    function observeSkill(timeoutMs = 500, overrides = {}) {
        let cancel;
        const reports = [];
        const receipt = new Promise((resolve) => {
            cancel = observer.observeStartupSkill({
                expected, ipcMain, getSkillWindow: () => current, timeoutMs, ...overrides
            }, (report) => { reports.push(report); resolve(report); });
        });
        return { receipt, cancel, reports };
    }
    return { ipcMain, contents, observe, observeSkill, show, showSkill: () => { skill.visible = true; },
        replace: () => { current = { ...skill }; } };
}

test('renderer PID from a replaced document is discarded before the owner can pin it', (t) => {
    const runtime = fixture();
    const url = runtime.contents.url;
    runtime.contents.url = 'about:blank';
    let channel;
    runtime.contents.send = (event, replyChannel, expectedUrl) => {
        assert.equal(event, 'openjibo-startup-renderer-identity');
        assert.equal(expectedUrl, url);
        channel = replyChannel;
    };
    const seen = [];
    const { cancel } = runtime.observeSkill(500, { awaitNavigation: true, onRendererPid: (pid) => seen.push(pid) });
    t.after(cancel);
    runtime.contents.emit('did-start-loading');
    runtime.contents.url = url;
    runtime.contents.emit('did-navigate', {}, url);
    runtime.ipcMain.emit('init-done', { sender: runtime.contents });
    assert.ok(channel);
    runtime.contents.emit('did-start-loading');
    runtime.ipcMain.emit(channel, { sender: runtime.contents }, 4321);
    assert.deepEqual(seen, []);
});

test('renderer PID requires the exact once-only challenge and WebContents sender', (t) => {
    const runtime = fixture();
    const url = runtime.contents.url;
    runtime.contents.url = 'about:blank';
    const reported = [];
    let channel;
    runtime.contents.send = (_, replyChannel) => {
        assert.match(replyChannel, /^openjibo-startup-renderer-pid-[0-9a-f]{32}$/);
        channel = replyChannel;
    };
    t.after(runtime.observeSkill(500, { awaitNavigation: true, onRendererPid: (pid) => reported.push(pid) }).cancel);
    runtime.contents.emit('did-start-loading');
    runtime.contents.url = url;
    runtime.contents.emit('did-navigate', {}, url);
    runtime.ipcMain.emit('init-done', { sender: runtime.contents });
    runtime.ipcMain.emit(channel, { sender: {} }, 1234);
    runtime.ipcMain.emit(channel + 'wrong', { sender: runtime.contents }, 1234);
    assert.deepEqual(reported, []);
    runtime.ipcMain.emit(channel, { sender: runtime.contents }, 4321);
    runtime.ipcMain.emit(channel, { sender: runtime.contents }, 5432);
    assert.deepEqual(reported, [4321]);
});

test('reports the skill independently and invalidates it if the same document reloads', async () => {
    const runtime = fixture();
    const { receipt, cancel, reports } = runtime.observeSkill();
    try {
        runtime.ipcMain.emit('init-done', { sender: runtime.contents });
        runtime.showSkill();
        const report = await receipt;
        const { isCurrent, ...values } = report;
        assert.deepEqual(values, { ...expected, initDone: true, rendererVisible: true });
        assert.equal(isCurrent(), true);
        runtime.contents.emit('did-start-loading');
        runtime.contents.emit('did-navigate', {}, runtime.contents.url);
        assert.equal(isCurrent(), false);
        assert.equal(reports.length, 1);
        assert.equal(runtime.ipcMain.listenerCount('init-done'), 0);
        assert.deepEqual(runtime.contents.eventNames(), []);
    } finally {
        cancel();
    }
});

test('waiting report requires the visible original window and is revoked on reappearance', () => {
    const waiting = Object.assign(new EventEmitter(), { visible: true, isVisible() { return this.visible; } });
    let current = waiting;
    const reports = [];
    const options = { expected, getWaitingWindow: () => current, timeoutMs: 500 };
    const cancel = observer.observeStartupWaiting(options, (report) => { reports.push(report); });
    try {
        assert.deepEqual(reports, []);
        waiting.visible = false;
        waiting.emit('hide');
        assert.deepEqual(reports.map(({ bootId, launchId, waitingScreenHidden }) => ({ bootId, launchId, waitingScreenHidden })),
            [{ bootId: expected.bootId, launchId: expected.launchId, waitingScreenHidden: true }]);
        assert.equal(reports[0].isCurrent(), true);

        current = { ...waiting };
        assert.equal(reports[0].isCurrent(), false);
        current = waiting;
        waiting.visible = true;
        waiting.emit('show');
        waiting.visible = false;
        waiting.emit('hide');
        assert.equal(reports[0].isCurrent(), false);
        assert.equal(reports.length, 1);
        assert.deepEqual(waiting.eventNames(), []);
    } finally {
        cancel();
    }
    observer.observeStartupWaiting(options, (report) => { reports.push(report); });
    assert.equal(reports.length, 2);
    assert.equal(reports[1], null);
    assert.deepEqual(waiting.eventNames(), []);
});


function rollbackWaitingFixture(timeoutMs = 500) {
    const settings = { bootId: 'old-boot', launchId: 'old-launch', systemBootId: 'system-boot' };
    const waitingDocumentUrl = 'file:///fixture/waiting/index.html';
    const contents = Object.assign(new EventEmitter(), {
        url: waitingDocumentUrl,
        getURL() { return this.url; },
        isCrashed: () => false,
        isLoadingMainFrame: () => false
    });
    const waiting = Object.assign(new EventEmitter(), {
        visible: false, webContents: contents,
        isVisible() { return this.visible; }
    });
    let current = waiting;
    const reports = [];
    function start(overrides) {
        return observer.observeRestoredStartupWaiting({
            expected: settings, waitingDocumentUrl, timeoutMs, getWaitingWindow: () => current, ...overrides
        }, (report) => reports.push(report));
    }
    function show() { waiting.visible = true; waiting.emit('show'); }
    return { settings, contents, waiting, reports, start, show, replace: () => { current = { ...waiting }; } };
}

test('rollback waiting observation requires the originally hidden document to show', () => {
    const fixture = rollbackWaitingFixture();
    const cancel = fixture.start();
    try {
        assert.deepEqual(fixture.reports, []);
        fixture.show();
        const { isCurrent, ...report } = fixture.reports[0];
        assert.deepEqual(report, { ...fixture.settings, waitingScreenVisible: true });
        assert.equal(isCurrent(), true);
        fixture.waiting.emit('show');
        assert.equal(fixture.reports.length, 1);
        fixture.waiting.emit('hide');
        fixture.show();
        assert.equal(isCurrent(), false);
        assert.deepEqual(fixture.waiting.eventNames(), []);
        assert.deepEqual(fixture.contents.eventNames(), []);
    } finally {
        cancel();
    }
});

test('rollback waiting observation refuses stale and substituted document or window state', () => {
    const alreadyVisible = rollbackWaitingFixture();
    alreadyVisible.show();
    alreadyVisible.start();
    assert.deepEqual(alreadyVisible.reports, [null]);

    const wrong = rollbackWaitingFixture();
    wrong.contents.url = 'file:///elsewhere/index.html';
    wrong.start();
    assert.deepEqual(wrong.reports, [null]);

    for (const invalidate of [
        (fixture) => fixture.replace(),
        (fixture) => fixture.contents.emit('did-start-loading'),
        (fixture) => fixture.waiting.emit('minimize')
    ]) {
        const fixture = rollbackWaitingFixture();
        fixture.start();
        fixture.show();
        invalidate(fixture);
        assert.equal(fixture.reports[0].isCurrent(), false);
        assert.deepEqual(fixture.waiting.eventNames(), []);
        assert.deepEqual(fixture.contents.eventNames(), []);
    }
});

test('rollback waiting observation times out even if visibility changes without a show event', async () => {
    const fixture = rollbackWaitingFixture(15);
    const receipt = new Promise((resolve) => {
        observer.observeRestoredStartupWaiting({
            expected: fixture.settings, waitingDocumentUrl: fixture.contents.url,
            timeoutMs: 15, getWaitingWindow: () => fixture.waiting
        }, resolve);
    });
    fixture.waiting.visible = true;
    assert.equal(await receipt, null);
    assert.deepEqual(fixture.waiting.eventNames(), []);
});

test('observes the exact sender and waits for the stock visibility changes', async () => {
    const runtime = fixture();
    const { receipt } = runtime.observe();
    runtime.ipcMain.emit('init-done', { sender: runtime.contents });
    runtime.show();
    assert.deepEqual(await receipt, {
        ...expected, initDone: true, rendererVisible: true, waitingScreenHidden: true
    });
    assert.equal(runtime.ipcMain.listenerCount('init-done'), 0);
    assert.deepEqual(runtime.contents.eventNames(), []);
});

test('keeps acknowledgement from the committed document while its first load finishes', async () => {
    const runtime = fixture();
    runtime.contents.loading = true;
    let finished = false;
    const { receipt } = runtime.observe();
    const result = receipt.then((value) => { finished = true; return value; });
    runtime.ipcMain.emit('init-done', { sender: runtime.contents });
    runtime.show();
    await new Promise((resolve) => setTimeout(resolve, 5));
    assert.equal(finished, false);
    runtime.contents.loading = false;
    assert.deepEqual(await result, {
        ...expected, initDone: true, rendererVisible: true, waitingScreenHidden: true
    });
    assert.equal(runtime.ipcMain.listenerCount('init-done'), 0);
});

test('arms a fresh window before its first navigation and observes the committed renderer', async () => {
    const runtime = fixture();
    const selectedUrl = runtime.contents.url;
    runtime.contents.url = 'about:blank';
    const { receipt } = runtime.observe(500, true);
    runtime.contents.emit('did-start-loading');
    runtime.contents.url = selectedUrl;
    runtime.contents.emit('did-navigate', {}, selectedUrl);
    runtime.ipcMain.emit('init-done', { sender: runtime.contents });
    runtime.show();
    assert.deepEqual(await receipt, {
        ...expected, initDone: true, rendererVisible: true, waitingScreenHidden: true
    });
    assert.deepEqual(runtime.contents.eventNames(), []);
});

test('does not carry an acknowledgement from before the selected document committed', async () => {
    const runtime = fixture();
    const selectedUrl = runtime.contents.url;
    runtime.contents.url = '';
    const { receipt } = runtime.observe(25, true);
    runtime.contents.emit('did-start-loading');
    runtime.ipcMain.emit('init-done', { sender: runtime.contents });
    runtime.contents.url = selectedUrl;
    runtime.contents.emit('did-navigate', {}, selectedUrl);
    runtime.show();
    assert.equal(await receipt, null);
    assert.equal(runtime.ipcMain.listenerCount('init-done'), 0);
});

test('refuses an unexpected first navigation and a restart of provisional loading', async () => {
    for (const navigate of [
        (contents) => contents.emit('did-navigate', {}, 'file:///unselected/index.html'),
        (contents) => contents.emit('did-start-loading')
    ]) {
        const runtime = fixture();
        runtime.contents.url = '';
        const { receipt } = runtime.observe(500, true);
        runtime.contents.emit('did-start-loading');
        navigate(runtime.contents);
        assert.equal(await receipt, null);
        assert.deepEqual(runtime.contents.eventNames(), []);
    }
});

test('requires both init-done from the selected renderer and the display handoff', async () => {
    const wrongSender = fixture();
    const visible = wrongSender.observe(25);
    wrongSender.show();
    wrongSender.ipcMain.emit('init-done', { sender: new EventEmitter() });
    assert.equal(await visible.receipt, null);

    const hidden = fixture();
    const notShown = hidden.observe(25);
    hidden.ipcMain.emit('init-done', { sender: hidden.contents });
    assert.equal(await notShown.receipt, null);
    assert.equal(hidden.ipcMain.listenerCount('init-done'), 0);
});

test('rejects a replacement window and a reload, even if their document URL matches', async () => {
    for (const mutate of [
        (runtime) => runtime.replace(),
        (runtime) => runtime.contents.emit('did-start-loading')
    ]) {
        const runtime = fixture();
        const { receipt } = runtime.observe();
        runtime.ipcMain.emit('init-done', { sender: runtime.contents });
        mutate(runtime);
        runtime.show();
        assert.equal(await receipt, null);
        assert.deepEqual(runtime.contents.eventNames(), []);
    }
});

test('refuses the wrong document and stops observing when cancelled', async () => {
    const wrong = fixture();
    wrong.contents.url = 'file:///elsewhere/index.html';
    assert.equal(await wrong.observe().receipt, null);

    const runtime = fixture();
    const { cancel } = runtime.observe();
    cancel();
    assert.equal(runtime.ipcMain.listenerCount('init-done'), 0);
    assert.deepEqual(runtime.contents.eventNames(), []);
});
