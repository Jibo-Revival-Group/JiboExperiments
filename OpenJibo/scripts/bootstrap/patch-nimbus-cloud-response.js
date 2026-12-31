'use strict';

var fs = require('fs');

function patchNimbusBundle(bundle) {
    var start = bundle.indexOf('class ProcessCloudState extends exports.State {');
    var end = bundle.indexOf('    processCloudResponse(data) {', start);
    if (start < 0 || end < 0) {
        throw new Error('Nimbus ProcessCloudState layout is unfamiliar.');
    }
    var state = bundle.slice(start, end);

    function replaceOnce(before, after) {
        var index = state.indexOf(before);
        if (index < 0 || state.indexOf(before, index + before.length) >= 0) {
            throw new Error('Unexpected Nimbus cloud wait layout.');
        }
        state = state.slice(0, index) + after + state.slice(index + before.length);
    }

    // The state object is reused. A stopped turn can still settle its promise after a new turn starts.
    replaceOnce('            this.stoppedOrComplete = false;',
        '            this.stoppedOrComplete = false;\n' +
        '            const cloudWait = this.cloudWait = {};');
    replaceOnce(
        "                data.cloudResponse = yield timeout(data.listenResult.cloudSkillResponse, CLOUD_SKILL_TIMEOUT, 'Cloud Skill Response Timeout');",
        "                const response = yield timeout(data.listenResult.cloudSkillResponse, CLOUD_SKILL_TIMEOUT, 'Cloud Skill Response Timeout');\n" +
        '                if (this.cloudWait !== cloudWait) return data;\n' +
        '                data.cloudResponse = response;');
    replaceOnce('                yield this.stopThinkingAnim();\n                throw error;',
        '                if (this.cloudWait !== cloudWait) return data;\n' +
        '                yield this.stopThinkingAnim();\n' +
        '                if (this.cloudWait !== cloudWait) return data;\n' +
        '                throw error;');
    replaceOnce('        this.onStop = () => {\n',
        '        this.onStop = () => {\n            this.cloudWait = null;\n');
    replaceOnce('        this.onExit = () => __awaiter(this, void 0, void 0, function* () {\n',
        '        this.onExit = () => __awaiter(this, void 0, void 0, function* () {\n' +
        '            this.cloudWait = null;\n');

    return bundle.slice(0, start) + state + bundle.slice(end);
}

if (require.main === module) {
    var args = process.argv.slice(2);
    if (args.length !== 2) {
        throw new Error('Usage: node patch-nimbus-cloud-response.js <stock-bundle> <output-bundle>');
    }
    fs.writeFileSync(args[1], patchNimbusBundle(fs.readFileSync(args[0], 'utf8')), { flag: 'wx' });
}

module.exports = patchNimbusBundle;
