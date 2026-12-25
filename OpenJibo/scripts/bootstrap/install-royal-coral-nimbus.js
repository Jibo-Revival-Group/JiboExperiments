'use strict';

var fs = require('fs');
var updateBundle = require('./install-be-native-stop');
var patch = require('./patch-royal-coral-nimbus');
var bundle = '/opt/jibo/Jibo/Skills/@be/be/node_modules/@be/nimbus/index.js';

try {
    var action = process.argv[2];
    if (action !== 'status' && fs.existsSync('/run/openjibo-coral/token')) {
        throw new Error('End the current opt-in session before changing the installed bundle.');
    }
    var result = updateBundle(action, bundle, patch, 'coral');
    console.log(result);
    if (result === 'applied' || result === 'restored') {
        console.log('Reload the supervised skills runtime to activate this change.');
    }
} catch (error) {
    console.error(error.message);
    process.exitCode = 1;
}
