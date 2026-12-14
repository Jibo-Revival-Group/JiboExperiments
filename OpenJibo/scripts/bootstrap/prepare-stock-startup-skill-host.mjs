import { createHash } from 'node:crypto';
import { readFile, writeFile } from 'node:fs/promises';
import { Script } from 'node:vm';
import { pathToFileURL } from 'node:url';

const stockSha256 = '758343d9f4d44cf67e18557cce0c945c7fdd88b80360e263dfcde5ac8e7cb8fc';
const waitingSha256 = '5dcad186368b4034ae18d7a1276a3170dc721dccb4e7eb914d22c7df15305888';
const windowCreation = /^([ \t]+)this\.window = new electron_1\.BrowserWindow\(\{$/gm;
const initialNavigation = /^([ \t]+)this\.window\.loadURL\('file:\/\/' \+ this\.indexPath\);$/gm;
const waitingNavigation = /^([ \t]+)this\.skillWindow\.loadURL\('file:\/\/' \+ indexPath\);$/gm;
const waitingInitialShow = /(\.once\('did-finish-load', \(\) => \{\r?\n[ \t]+)this\.skillWindow\.show\(\);/g;
const waitingReady = /^([ \t]+)if \(!electron_1\.app\.isReady\(\)\) \{$/gm;

function prepareSkill(text) {
    if (Array.from(text.matchAll(windowCreation)).length !== 1 ||
        Array.from(text.matchAll(initialNavigation)).length !== 1) {
        throw new Error('Expected one stock skill window and one initial navigation.');
    }
    return text.replace(windowCreation, (original, indent) => [
        'var otaDescriptor = process.env.OPENJIBO_STARTUP_OTA_OWNER;',
        'delete process.env.OPENJIBO_STARTUP_OTA_OWNER;',
        'var otaDescriptorData;',
        'var otaIndexPath = this.indexPath;',
        'var otaConfigPath = require(\'path\').join(__dirname, \'openjibo-startup-ota/waiting-recovery-config.js\');',
        'if (require(\'fs\').existsSync(otaConfigPath)) {',
        '    var otaConfig = require(otaConfigPath);',
        '    if (otaConfig.developerSkillRoot) {',
        '        otaIndexPath = require(\'./openjibo-startup-ota/stock-startup-registration.js\').resolveIndex(',
        '            otaConfig.ota, otaConfig.developerSkillRoot, otaIndexPath);',
        '    }',
        '    otaDescriptorData = require(\'./openjibo-startup-ota/stock-startup-skill-launch.js\').forSkillHost(',
        '        otaConfig.ota, otaIndexPath, otaConfig.timeoutMs);',
        '} else if (otaDescriptor) {',
        '    otaDescriptorData = JSON.parse(otaDescriptor);',
        '}',
        original.trim(),
        '    webPreferences: otaDescriptorData ? {',
        '        preload: require(\'path\').join(__dirname, \'openjibo-startup-ota/stock-startup-renderer-preload.js\')',
        '    } : undefined,'
    ].map((line) => indent + line).join('\n')).replace(initialNavigation, (_original, indent) => [
        'if (!otaDescriptorData) {',
        '    this.window.loadURL(\'file://\' + otaIndexPath);',
        '} else {',
        '    var otaWindow = this.window;',
        '    var otaHost = this;',
        '    if (otaIndexPath !== otaDescriptorData.expected.loadedDirectory + \'/index.html\') {',
        '        throw new Error(\'Startup owner descriptor does not match the selected skill.\');',
        '    }',
        '    require(\'./openjibo-startup-ota/stock-startup-skill-hook.js\').armPausedStartup(otaDescriptorData, {',
        '        ipcMain: electron_1.ipcMain,',
        '        getSkillWindow: function () { return otaHost.window; },',
        '        navigate: function () { otaWindow.loadURL(\'file://\' + otaIndexPath); },',
        '        abandon: function () { if (!otaWindow.isDestroyed()) otaWindow.destroy(); }',
        '    }).catch(function () { electron_1.app.quit(); });',
        '}'
    ].map((line) => indent + line).join('\n'));
}

export function prepareWaiting(text) {
    if (Array.from(text.matchAll(waitingNavigation)).length !== 1 ||
        Array.from(text.matchAll(waitingInitialShow)).length !== 1 ||
        Array.from(text.matchAll(waitingReady)).length !== 1) {
        throw new Error('Expected one stock ready handler, waiting-window navigation, and initial show.');
    }
    return text.replace(waitingNavigation, (original, indent) => [
        indent + 'var otaWaitingHost = this;',
        indent + 'var otaWaitingWindow = this.skillWindow;',
        indent + 'var otaWaitingHook = require(\'./openjibo-startup-ota/stock-startup-waiting-hook.js\');',
        indent + 'otaWaitingHook.registerWaitingWindow(',
        indent + '    function () { return otaWaitingHost.skillWindow; }, \'file://\' + indexPath);',
        original
    ].join('\n')).replace(waitingInitialShow, '$1otaWaitingHook.showInitialWaitingWindow(otaWaitingWindow);')
        .replace(waitingReady, (original, indent) => [
            'var attendedConfigPath = require(\'path\').join(__dirname, \'openjibo-startup-ota/waiting-recovery-config.js\');',
            'try {',
            '    if (require(\'fs\').existsSync(attendedConfigPath)) {',
            '        var attendedConfig = require(attendedConfigPath);',
            '        if (attendedConfig.attended) {',
            '            delete process.env.OPENJIBO_STARTUP_OTA_RECOVERY;',
            '            require(\'./openjibo-startup-ota/stock-startup-attended.js\').start(attendedConfig).catch(function () {',
            '                log.error(\'Open Jibo attended Startup service could not start.\');',
            '            });',
            '        }',
            '    }',
            '} catch (_) { log.error(\'Open Jibo attended Startup settings were rejected.\'); }',
            'if (process.env.OPENJIBO_STARTUP_OTA_RECOVERY === \'1\') {',
            '    delete process.env.OPENJIBO_STARTUP_OTA_RECOVERY;',
            '    function reportRecoveryFailure() { log.error(\'Open Jibo Startup recovery could not run.\'); }',
            '    try {',
            '        var recovery = require(\'./openjibo-startup-ota/stock-startup-waiting-recovery.js\');',
            '        var recoveryConfig = require(\'./openjibo-startup-ota/waiting-recovery-config.js\');',
            '        recovery.start(recoveryConfig).then(function (result) {',
            '            if (result.state === \'rollback-pending\') log.error(\'Open Jibo Startup recovery remains pending.\');',
            '        }).catch(reportRecoveryFailure);',
            '    } catch (_) { reportRecoveryFailure(); }',
            '}',
            original.trim()
        ].map((line) => indent + line).join('\n'));
}

async function main(args) {
    const waiting = args[0] === '--waiting';
    const [input, output, ...extra] = waiting ? args.slice(1) : args;
    if (!input || !output || extra.length) {
        console.error('Usage: node prepare-stock-startup-skill-host.mjs [--waiting] DETACHED_STOCK_JS NEW_CANDIDATE_JS');
        process.exitCode = 2;
        return;
    }
    try {
        const source = await readFile(input);
        if (createHash('sha256').update(source).digest('hex') !== (waiting ? waitingSha256 : stockSha256)) {
            throw new Error('Stock entry SHA-256 does not match the reviewed SSM 3.8.3 build and role.');
        }
        const candidate = (waiting ? prepareWaiting : prepareSkill)(source.toString('utf8'));
        new Script(candidate);
        await writeFile(output, candidate, { flag: 'wx', mode: 0o600 });
        console.log('Prepared one detached stock ' + (waiting ? 'waiting-window' : 'skill-host') + ' candidate.');
    } catch (error) {
        console.error(error.message);
        process.exitCode = 1;
    }
}

if (process.argv[1] && import.meta.url === pathToFileURL(process.argv[1]).href) {
    await main(process.argv.slice(2));
}
