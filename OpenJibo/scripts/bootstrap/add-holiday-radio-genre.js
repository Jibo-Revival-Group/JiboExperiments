'use strict';

var fs = require('fs');

if (process.argv.length !== 4) {
    throw new Error('Usage: node add-holiday-radio-genre.js <stock-genres.json> <output-genres.json>');
}

var genres = JSON.parse(fs.readFileSync(process.argv[2], 'utf8'));
if (!genres.Pop || !genres.Pop.proactiveDance) {
    throw new Error('The installed radio package has no Pop dance configuration.');
}
// The iHeart player already maps Holiday to genre 97. The radio skill also needs an animation entry.
if (!Object.prototype.hasOwnProperty.call(genres, 'Holiday')) {
    genres.Holiday = genres.Pop;
}
fs.writeFileSync(process.argv[3], JSON.stringify(genres, null, 4) + '\n', { flag: 'wx' });
