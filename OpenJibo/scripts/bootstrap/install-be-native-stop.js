'use strict';

var fs = require('fs');
var vm = require('vm');
var patchBeBundle = require('./patch-be-native-stop');

var installedBundle = '/opt/jibo/Jibo/Skills/@be/be/index.js';

function readBundle(filename) {
    var metadata = fs.lstatSync(filename);
    if (!metadata.isFile()) throw new Error('Expected a regular file at ' + filename);
    return { text: fs.readFileSync(filename, 'utf8'), metadata: metadata };
}

function replaceBundle(filename, text, metadata) {
    new vm.Script(text, { filename: filename });
    var staged = filename + '.openjibo-stop-' + process.pid;
    var fd = fs.openSync(staged, 'wx', 0o600);
    try {
        try {
            fs.writeFileSync(fd, text, 'utf8');
            fs.fchownSync(fd, metadata.uid, metadata.gid);
            fs.fchmodSync(fd, metadata.mode & 0o7777);
            fs.fsyncSync(fd);
        } finally {
            fs.closeSync(fd);
        }
        fs.renameSync(staged, filename);
    } finally {
        if (fs.existsSync(staged)) fs.unlinkSync(staged);
    }
}

function updateBundle(action, filename, patchBundle, suffix) {
    patchBundle = patchBundle || patchBeBundle;
    suffix = suffix || 'stop';
    if (['status', 'apply', 'rollback'].indexOf(action) < 0) {
        throw new Error('Expected status, apply, or rollback.');
    }
    var lock = filename + '.openjibo-' + suffix + '-lock';
    if (action !== 'status') fs.mkdirSync(lock, 0o700);
    try {
        var backupPath = filename + '.openjibo-' + suffix + '-original';
        var current = readBundle(filename);
        var patched = patchBundle(current.text);
        var hasBackup = fs.existsSync(backupPath);
        var backup = hasBackup ? readBundle(backupPath) : null;
        if (backup && (patchBundle(backup.text) === backup.text ||
            (current.text !== backup.text && current.text !== patchBundle(backup.text)))) {
            throw new Error('The installed bundle and saved original do not match. Review both before proceeding.');
        }
        if (action === 'status') {
            if (current.text !== patched) return 'compatible-unpatched';
            return hasBackup ? 'installed' : 'installed-without-package-backup';
        }
        if (action === 'apply') {
            if (current.text === patched) {
                return hasBackup ? 'already-installed' : 'installed-without-package-backup';
            }
            if (!hasBackup) {
                new vm.Script(patched, { filename: filename });
                replaceBundle(backupPath, current.text, current.metadata);
            }
            replaceBundle(filename, patched, current.metadata);
            return 'applied';
        }
        if (!backup) throw new Error('No original bundle was saved by this installer.');
        if (current.text === backup.text) return 'already-restored';
        replaceBundle(filename, backup.text, backup.metadata);
        return 'restored';
    } finally {
        if (action !== 'status') fs.rmdirSync(lock);
    }
}

if (require.main === module) {
    try {
        var result = updateBundle(process.argv[2], installedBundle);
        console.log(result);
        if (result === 'applied' || result === 'restored') {
            console.log('Reload the supervised skills runtime to activate this change.');
        }
    } catch (error) {
        console.error(error.message);
        process.exitCode = 1;
    }
}

module.exports = updateBundle;
