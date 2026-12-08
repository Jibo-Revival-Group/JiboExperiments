import { execFileSync } from 'node:child_process';
import { createHash } from 'node:crypto';
import { lstatSync, mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join } from 'node:path';
import { fileURLToPath } from 'node:url';
import { Script } from 'node:vm';
import transaction from './study-startup-hook-transaction.js';

const [stock, configuration, output, ...extra] = process.argv.slice(2);
const preparer = fileURLToPath(new URL('./prepare-stock-startup-skill-host.mjs', import.meta.url));
const hooks = fileURLToPath(new URL('../../robot/startup-launcher/', import.meta.url));
const digest = bytes => createHash('sha256').update(bytes).digest('hex');
const configName = 'waiting-recovery-config.js';

function read(file) {
    const meta = lstatSync(file);
    if (!meta.isFile() || meta.nlink !== 1 || meta.size < 1 || meta.size > 1024 * 1024) {
        throw new Error('Expected a bounded regular local input.');
    }
    return readFileSync(file);
}

try {
    if (!output || extra.length) {
        throw new Error('Usage: prepare-study-startup-hook-bundle.mjs DETACHED_STOCK_LIB TRUSTED_CONFIG_JS NEW_PRIVATE_BUNDLE');
    }
    const config = read(configuration);
    if ((lstatSync(configuration).mode & 0o077) !== 0) throw new Error('Keep the trusted configuration owner-only.');
    new Script(config.toString('utf8'));
    transaction.names.forEach(name => read(join(stock, name)));
    mkdirSync(output, {mode: 0o700});
    const moduleDir = join(output, 'hooks');
    mkdirSync(moduleDir, {mode: 0o700});
    const manifest = { entries: {}, hooks: {} };
    for (const name of transaction.names) {
        const dest = join(output, name);
        const args = [preparer, ...(name === 'main-process.js' ? ['--waiting'] : []), join(stock, name), dest];
        execFileSync(process.execPath, args, {stdio: ['ignore', 'ignore', 'inherit'], timeout: 10000});
        manifest.entries[name] = digest(read(dest));
    }
    for (const name of transaction.hooks) {
        const data = name === configName ? config : read(join(hooks, name));
        writeFileSync(join(moduleDir, name), data, {flag: 'wx', mode: 0o600});
        manifest.hooks[name] = digest(data);
    }
    const bytes = Buffer.from(JSON.stringify(manifest) + '\n');
    writeFileSync(join(output, 'manifest.json'), bytes, {flag: 'wx', mode: 0o600});
    console.log(JSON.stringify({ detachedHookBundlePrepared: true, manifestSha256: digest(bytes) }));
} catch (error) {
    console.error('Study hook preparation stopped. ' + error.message);
    process.exitCode = 1;
}
