#!/bin/sh
# Read-only metadata collector for the reviewed study Jibo profile.
set -eu
root=
scope=study-observation
if [ "$#" -ne 0 ]; then
    [ "$#" -eq 2 ] && [ "$1" = --fixture ] && [ -d "$2" ] || exit 2
    root=$2
    scope=fixture
fi

# The retained image uses Node 4.1.2 and BusyBox without a stat applet.
exec node -e '
var fs = require("fs");
var flags = require("constants");
var sha256 = require("crypto").createHash;
var root = require("path").resolve(process.argv[1] || "/");
var scope = process.argv[2];

function at(path) { return root === "/" ? path : root + path; }
function read(path, maximum) {
    var fd = fs.openSync(at(path), flags.O_RDONLY | flags.O_NOFOLLOW | flags.O_NONBLOCK);
    try {
        var first = fs.fstatSync(fd);
        if (!first.isFile() || first.size <= 0 || first.size > maximum) return null;
        var bytes = new Buffer(first.size);
        var offset = 0;
        while (offset < bytes.length) {
            var count = fs.readSync(fd, bytes, offset, bytes.length - offset, offset);
            if (!count) return null;
            offset += count;
        }
        var current = fs.lstatSync(at(path));
        if (current.isSymbolicLink() || current.dev !== first.dev || current.ino !== first.ino ||
            current.size !== first.size || current.mtime.getTime() !== first.mtime.getTime() ||
            current.ctime.getTime() !== first.ctime.getTime()) return null;
        return {bytes: bytes, executable: (first.mode & 73) !== 0};
    } finally {
        fs.closeSync(fd);
    }
}
function inspect(path, maximum) {
    try { return read(path, maximum); } catch (_) { return null; }
}
function json(path, maximum, key) {
    var file = inspect(path, maximum);
    try { return file && JSON.parse(file.bytes.toString("utf8"))[key]; } catch (_) { return null; }
}
function digest(file) {
    return file ? sha256("sha256").update(file.bytes).digest("hex") : "unverified";
}
function version(value) {
    return typeof value === "string" && /^[0-9]+\.[0-9]+\.[0-9]+$/.test(value) ? value : "unverified";
}
function registrationSlot() {
    try {
        fs.lstatSync(at("/opt/jibo/Skills/openjibo-startup-ota"));
        return "occupied";
    } catch (error) {
        return error.code === "ENOENT" ? "absent" : "unverified";
    }
}
function bootId() { return fs.readFileSync(at("/proc/sys/kernel/random/boot_id"), "utf8").trim(); }
if (!(flags.O_NOFOLLOW > 0 && flags.O_NONBLOCK > 0)) throw new Error("Missing read-only file flags");
var boot = bootId();
if (!/^[0-9a-f-]{36}$/.test(boot)) throw new Error("Unverified boot ID");
var ssm = "/usr/local/bin/jibo-ssm";
var mode = json("/var/jibo/mode.json", 4096, "mode");
var electron = inspect("/usr/local/electron/version", 32);
var writer = inspect("/usr/bin/flock", 262144);
var fields = {
    scope: scope,
    mode: mode === "int-developer" ? mode : typeof mode === "string" ? "other" : "unverified",
    ssmVersion: version(json(ssm + "/package.json", 65536, "version")),
    electronPackageVersion: version(electron && electron.bytes.toString("utf8").trim().replace(/^v/, "")),
    waitingEntrySha256: digest(inspect(ssm + "/lib/main-process.js", 1048576)),
    skillEntrySha256: digest(inspect(ssm + "/lib/skills-main-process.js", 1048576)),
    writerHelperSha256: digest(writer),
    writerHelperExecutable: !!writer && writer.executable,
    registrationSlot: registrationSlot(),
    deviceUtcEpoch: Math.floor(Date.now() / 1000),
    writesPerformed: false
};
if (bootId() !== boot) throw new Error("Study boot changed during observation");
Object.keys(fields).forEach(function (key) { console.log(key + "=" + fields[key]); });
' "$root" "$scope"
