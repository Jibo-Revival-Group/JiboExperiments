import { createHash } from 'node:crypto';
import { readFile, writeFile } from 'node:fs/promises';
import { Script } from 'node:vm';

const stockSha256 = '758343d9f4d44cf67e18557cce0c945c7fdd88b80360e263dfcde5ac8e7cb8fc';
const windowCreation = /^([ \t]+)this\.window = new electron_1\.BrowserWindow\(\{$/gm;
const initialNavigation = /^([ \t]+)this\.window\.loadURL\('file:\/\/' \+ this\.indexPath\);$/gm;

function prepare(source) {
    if (createHash('sha256').update(source).digest('hex') !== stockSha256) {
        throw new Error('Stock skill host SHA-256 does not match the reviewed SSM 3.8.3 build.');
    }
    const text = source.toString('utf8');
    if (Array.from(text.matchAll(windowCreation)).length !== 1 ||
        Array.from(text.matchAll(initialNavigation)).length !== 1) {
        throw new Error('Expected one stock skill window and one initial navigation.');
    }
    const candidate = text.replace(windowCreation, (original, indent) => [
        indent + 'var otaDescriptor = process.env.OPENJIBO_STARTUP_OTA_OWNER;',
        indent + 'delete process.env.OPENJIBO_STARTUP_OTA_OWNER;',
        original
    ].join('\n')).replace(initialNavigation, (original, indent) => [
        'if (!otaDescriptor) {',
        '    ' + original.trim(),
        '} else {',
        '    var otaWindow = this.window;',
        '    var otaHost = this;',
        '    var otaIndexPath = this.indexPath;',
        '    var otaDescriptorData = JSON.parse(otaDescriptor);',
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
    new Script(candidate);
    return candidate;
}

const [input, output, ...extra] = process.argv.slice(2);
if (!input || !output || extra.length) {
    console.error('Usage: node prepare-stock-startup-skill-host.mjs DETACHED_STOCK_JS NEW_CANDIDATE_JS');
    process.exitCode = 2;
} else {
    try {
        const candidate = prepare(await readFile(input));
        await writeFile(output, candidate, { flag: 'wx', mode: 0o600 });
        console.log('Prepared one detached stock skill-host candidate.');
    } catch (error) {
        console.error(error.message);
        process.exitCode = 1;
    }
}
