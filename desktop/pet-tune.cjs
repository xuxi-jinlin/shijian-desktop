'use strict';

// Original four-bar music-box waltz for the companion's music interaction.
// Regenerate with node pet-tune.cjs. No samples, packages or audio device needed.
const fs = require('node:fs');
const path = require('node:path');
const rate = 44100, duration = 5.5, beat = .363;
const dry = new Float64Array(rate * duration);
const tau = Math.PI * 2;

function pluck(at, midi, velocity, decay) {
  const freq = 440 * Math.pow(2, (midi - 69) / 12);
  const first = Math.round((.018 + beat * at) * rate);
  const end = Math.min(dry.length, first + Math.round(decay * rate * 8));
  for (let i = first; i < end; i++) {
    const t = (i - first) / rate, p = tau * freq * t;
    const attack = Math.min(t / .004, 1);
    const env = Math.exp(-t / decay);
    // A slightly detuned resonator and short, inharmonic tine overtones.
    const body = .84 * Math.sin(p) + .16 * Math.sin(p * 1.0019);
    const glint = .20 * Math.sin(p * 2.002) + .07 * Math.sin(p * 3.008);
    const tine = .10 * Math.sin(p * 5.39) + .032 * Math.sin(p * 8.17);
    dry[i] += velocity * attack * (env * body + env * env * glint + Math.exp(-t / .046) * tine);
  }
}

// Melody, then the quieter rolling accompaniment. Times are in quarter notes.
for (const [at, note, gain] of [
  [0, 78, .86], [.54, 81, .62], [1.50, 76, .71], [2.02, 74, .82],
  [3.04, 78, .86], [4, 73, .60], [4.52, 71, .79],
  [6, 67, .73], [6.52, 71, .65], [7, 76, .84], [8.04, 73, .66],
  [8.74, 76, .40], [9, 74, .91], [10.06, 81, .25]
]) pluck(at, note, gain, at < 9 ? .324 : .45);
for (const [bar, notes] of [[0, [50,57,64,66]], [3, [47,54,62,66]],
                             [6, [43,55,57,64]], [9, [50,57,66,69]]]) {
  notes.forEach((note, i) => pluck(bar + [.02,.48,1.03,1.92][i], note, [.35,.23,.24,.17][i], .42));
}

const wet = dry.slice();
for (const [seconds, gain] of [[.047,.07], [.079,.054], [.141,.039], [.226,.03], [.331,.02]]) {
  const lag = Math.round(seconds * rate);
  for (let i = lag; i < wet.length; i++) wet[i] += gain * dry[i - lag];
}
const peak = wet.reduce((p, x) => Math.max(p, Math.abs(x)), 0);
const bytes = wet.length * 2, wav = Buffer.alloc(44 + bytes);
wav.write('RIFF'); wav.writeUInt32LE(36 + bytes, 4); wav.write('WAVEfmt ', 8);
wav.writeUInt32LE(16, 16); wav.writeUInt16LE(1, 20); wav.writeUInt16LE(1, 22);
wav.writeUInt32LE(rate, 24); wav.writeUInt32LE(rate * 2, 28);
wav.writeUInt16LE(2, 32); wav.writeUInt16LE(16, 34);
wav.write('data', 36); wav.writeUInt32LE(bytes, 40);
for (let i = 0; i < wet.length; ++i) {
  const fade = Math.min(1, (wet.length - 1 - i) / (rate * .58));
  const sample = wet[i] * (.5 - .5 * Math.cos(Math.PI * fade)) * .51 / peak;
  wav.writeInt16LE(Math.round(32767 * sample), 44 + 2 * i);
}
fs.writeFileSync(path.join(__dirname, 'pet-tune.wav'), wav);
