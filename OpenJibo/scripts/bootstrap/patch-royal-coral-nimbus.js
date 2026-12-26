'use strict';

var fs = require('fs');
var vm = require('vm');
var marker = '            // OpenJibo Royal Coral test\n';

function insertOnce(source, anchor, code) {
    var index = source.indexOf(anchor);
    if (index === -1 || source.indexOf(anchor, index + anchor.length) !== -1) {
        throw new Error('Unsupported Nimbus bundle.');
    }
    return source.slice(0, index) + code + source.slice(index);
}

function patch(source) {
    if (source.indexOf(marker) !== -1) return source;
    var action = '            const options = {\n' +
        '                assetPack: this.nimbus.assetPack,\n' +
        '                mimConfig: mim,\n';
    var stop = '            this.nimbus.stopListeningForNextAction();\n' +
        '            if (this.mimRunner) {\n';
    source = insertOnce(source, action, marker + [
        '            if (!isError && knownAdditionalMims) data.royalCoralMultiple = true;',
        '            if (!isError && !isQuestion && !data.royalCoralMultiple &&',
        "                require('fs').existsSync('/run/openjibo-coral/token')) {",
        '                let alternate;',
        '                try {',
        "                    alternate = require('/run/openjibo-coral/royal-coral-playback').start(mim, this.nimbus.log, this.nimbus.jibo, data.listenResult);",
        '                } catch (e) {',
        "                    this.nimbus.log.warn('Royal Coral test: unavailable');",
        '                }',
        '                if (alternate) {',
        '                    this.royalCoral = alternate;',
        '                    const wake = this.nimbus.jibo.jetstream.events.hjHeard;',
        '                    const interrupt = () => alternate.stop(true);',
        '                    let result;',
        '                    wake.on(interrupt);',
        '                    try {',
        '                        result = yield alternate.result;',
        '                    } finally {',
        '                        wake.off(interrupt);',
        '                    }',
        '                    if (this.royalCoral !== alternate) return;',
        '                    this.royalCoral = null;',
        "                    if (result === 'stopped') return;",
        "                    if (result !== 'fallback') return this.transitionTo(this._completeState, data);",
        '                }',
        '            }',
        ''
    ].join('\n'));
    return insertOnce(source, stop, [
        '            if (this.royalCoral) {',
        '                const alternate = this.royalCoral;',
        '                this.royalCoral = null;',
        '                alternate.stop();',
        '            }',
        ''
    ].join('\n'));
}

if (require.main === module) {
    var input = process.argv[2];
    var output = process.argv[3];
    if (process.argv.length !== 4) throw new Error('Expected input and output Nimbus bundle paths.');
    var source = patch(fs.readFileSync(input, 'utf8'));
    new vm.Script(source, { filename: input });
    fs.writeFileSync(output, source, { flag: 'wx' });
}
module.exports = patch;
