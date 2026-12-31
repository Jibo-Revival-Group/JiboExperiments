'use strict';

var fs = require('fs');

var entry = '        jibo.globalEvents.skillRelaunch.on(data => {\n' +
    '            const skillName = data.match.skillID;\n';
var guard = '            // The native global command separately dispatches Stop to idle.\n' +
    "            if (skillName === '@be/nimbus' && !data.match.onRobot && data.match.cloudSkill == null &&\n" +
    "                data.nlu && data.nlu.domain === 'global_commands' && data.nlu.intent === 'stop') {\n" +
    "                this.log.info('Ignoring empty Nimbus launch for global Stop');\n" +
    '                return;\n' +
    '            }\n';

function patchBeBundle(bundle) {
    var index = bundle.indexOf(entry);
    if (index < 0 || bundle.indexOf(entry, index + entry.length) >= 0) {
        throw new Error('Expected one Be relaunch handler.');
    }
    var insert = index + entry.length;
    if (bundle.slice(insert, insert + guard.length) === guard) return bundle;
    if (bundle.indexOf('            this.redirect(new SkillSwitchData_1.default(this.skills[skillName], data));', insert) !== insert) {
        throw new Error('Unexpected Be relaunch handler.');
    }
    return bundle.slice(0, insert) + guard + bundle.slice(insert);
}

if (require.main === module) {
    var args = process.argv.slice(2);
    if (args.length !== 2) {
        throw new Error('Usage: node patch-be-native-stop.js <stock-be-index.js> <output-index.js>');
    }
    fs.writeFileSync(args[1], patchBeBundle(fs.readFileSync(args[0], 'utf8')), { flag: 'wx' });
}

module.exports = patchBeBundle;
