'use strict';
const fs = require('node:fs');
const path = require('node:path');
const rate = 44100;
const phrase = new Float64Array(rate * 1.5);

// Match the three bell strikes and partial envelopes in src/chime.js.
function strike(start, hz, length, power) {
  for (const [ratio, strength, decay] of [[1, .28, 1], [2.003, .063, .57], [3.01, .021, .34]]) {
    const peak = strength * power, end = length * decay, bend = end * .27;
    for (let i = Math.ceil(start * rate); i < (start + end) * rate; i++) {
      const t = i / rate - start;
      const gain = t < .007 ? peak * t / .007
        : t < bend ? peak * .44 ** ((t - .007) / (bend - .007))
        : peak * .44 * (.0001 / (peak * .44)) ** ((t - bend) / (end - bend));
      phrase[i] += Math.sin(2 * Math.PI * hz * ratio * t) * gain;
    }
  }
}
strike(.015, 783.99, .36, .94);
strike(.255, 783.99, .38, 1);
strike(.585, 1046.50, .91, .88);
const scale = .72 * 32767 / phrase.reduce((p, x) => Math.max(p, Math.abs(x)), 0);

function write(name, count) {
  const gap = Math.round(rate * 2.1);
  const size = (phrase.length + (count - 1) * gap) * 2;
  const wav = Buffer.alloc(44 + size);
  wav.write('RIFF', 0); wav.writeUInt32LE(size + 36, 4); wav.write('WAVEfmt ', 8);
  wav.writeUInt32LE(16, 16); wav.writeUInt16LE(1, 20); wav.writeUInt16LE(1, 22);
  wav.writeUInt32LE(rate, 24); wav.writeUInt32LE(rate * 2, 28);
  wav.writeUInt16LE(2, 32); wav.writeUInt16LE(16, 34);
  wav.write('data', 36); wav.writeUInt32LE(size, 40);
  for (let n = 0; n < count; n++) {
    phrase.forEach((sample, i) => wav.writeInt16LE(Math.round(sample * scale), 44 + 2 * (n * gap + i)));
  }
  fs.writeFileSync(path.join(__dirname, name), wav);
}
write('full.wav', 3);
write('sample.wav', 1);
