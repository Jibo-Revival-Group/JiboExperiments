import assert from 'node:assert/strict';
import { spawn } from 'node:child_process';
import { randomUUID } from 'node:crypto';
import { EventEmitter, once } from 'node:events';
import { readFile } from 'node:fs/promises';
import test from 'node:test';
import observer from '../../robot/startup-launcher/ssm-startup-health-observer.js';
import { observeStartupRollback } from '../../scripts/bootstrap/startup-ota-lab-installer.mjs';
import { pinLinuxStartupProcess } from '../../scripts/bootstrap/startup-ota-lab-linux-exit.mjs';

test('Linux pins the original Startup process and proves its exit before rollback acceptance',
    { skip: process.platform !== 'linux' }, async (t) => {
        const child = spawn(process.execPath, ['-e', "process.title = 'Startup ) lab'; process.stdin.resume(); process.stdout.write('ready');"],
            { stdio: ['pipe', 'pipe', 'inherit'] });
        const exited = once(child, 'exit');
        t.after(async () => {
            if (child.exitCode === null && child.signalCode === null) child.kill();
            await exited;
        });
        const [ready] = await once(child.stdout, 'data');
        assert.equal(String(ready), 'ready');
        assert.match(await readFile('/proc/' + child.pid + '/comm', 'utf8'), /Startup \) lab/u);
        const invalidatedLaunch = { bootId: randomUUID(), launchId: randomUUID() };
        const { renderer, observeExit } = await pinLinuxStartupProcess({ ...invalidatedLaunch, pid: child.pid });
        assert.match(renderer.startTicks, /^[0-9]{1,20}$/u);
        assert.equal(renderer.pid, child.pid);
        const baselineSha256 = '1'.repeat(64);
        const observations = {
            invalidatedLaunch, renderer, baselineSha256, observeExit,
            observeWaiting: () => ({ ...renderer, waitingScreenVisible: true, isCurrent: () => true }),
            verifySelection: () => ({ packageSha256: baselineSha256 })
        };
        assert.deepEqual(await observeStartupRollback({ ...observations, timeoutMs: 65 }), { rollbackVerified: false });

        const waitingDocumentUrl = 'file:///fixture/stock-waiting/index.html';
        const waiting = Object.assign(new EventEmitter(), {
            visible: false,
            isVisible() { return this.visible; },
            webContents: Object.assign(new EventEmitter(), {
                getURL: () => waitingDocumentUrl,
                isCrashed: () => false,
                isLoadingMainFrame: () => false
            })
        });
        let stopWaiting;
        const waitingReceipt = new Promise((resolve) => {
            stopWaiting = observer.observeRestoredStartupWaiting({
                expected: renderer, waitingDocumentUrl, getWaitingWindow: () => waiting, timeoutMs: 5000
            }, resolve);
        });
        t.after(stopWaiting);
        const check = observeStartupRollback({
            ...observations,
            observeWaiting: (_, signal) => {
                signal.addEventListener('abort', stopWaiting, { once: true });
                return waitingReceipt;
            }
        });
        waiting.visible = true;
        waiting.emit('show');
        child.stdin.end();
        assert.deepEqual(await exited, [0, null]);
        assert.deepEqual(await check, { rollbackVerified: true });
        assert.deepEqual(waiting.eventNames(), []);
        await assert.rejects(pinLinuxStartupProcess({ ...invalidatedLaunch, pid: child.pid }), /could not pin/i);
        for (const stale of [
            { launchId: randomUUID() },
            { bootId: randomUUID() },
            { systemBootId: randomUUID() },
            { startTicks: renderer.startTicks + '0' }
        ]) {
            assert.equal(await observeExit({ ...renderer, ...stale }, new AbortController().signal), null);
        }
        assert.equal(await observeExit(renderer, AbortSignal.abort()), null);
        assert.deepEqual(await observeStartupRollback({ ...observations,
            observeWaiting: () => ({ ...renderer, waitingScreenVisible: true, isCurrent: () => false })
        }), { rollbackVerified: false });
    });
