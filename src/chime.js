// A short double strike followed by a higher, longer bell note.
function playOfficeChime(audio, preview = false) {
  if (!audio || audio.state !== 'running') return () => {};
  const bus = audio.createGain();
  const voices = new Set();
  const origin = audio.currentTime + 0.015;
  let stopped = false;
  bus.connect(audio.destination);

  function strike(start, hz, length, power) {
    // Short, softer upper partials add definition without a harsh sustained tone.
    for (const [ratio, strength, decay] of [[1, 0.28, 1], [2.003, 0.063, 0.57], [3.01, 0.021, 0.34]]) {
      const osc = audio.createOscillator();
      const envelope = audio.createGain();
      const peak = strength * power;
      const end = start + length * decay;
      osc.type = 'sine';
      osc.frequency.setValueAtTime(hz * ratio, start);
      envelope.gain.setValueAtTime(0, start);
      envelope.gain.linearRampToValueAtTime(peak, start + 0.007);
      envelope.gain.exponentialRampToValueAtTime(peak * 0.44, start + length * decay * 0.27);
      envelope.gain.exponentialRampToValueAtTime(0.0001, end);
      osc.connect(envelope);
      envelope.connect(bus);
      voices.add(osc);
      osc.onended = () => {
        osc.disconnect();
        envelope.disconnect();
        voices.delete(osc);
        if (!voices.size) bus.disconnect();
      };
      osc.start(start);
      osc.stop(end + 0.005);
    }
  }

  for (let i = 0; i < (preview ? 1 : 3); i++) {
    const start = origin + i * 2.1;
    strike(start, 783.99, 0.36, 0.94);
    strike(start + 0.24, 783.99, 0.38, 1);
    strike(start + 0.57, 1046.50, 0.91, 0.88);
  }

  return function stopChime() {
    if (stopped || !voices.size || audio.state === 'closed') return;
    stopped = true;
    const now = audio.currentTime;
    // A fast fade avoids a click and also silences notes scheduled for later.
    bus.gain.setValueAtTime(1, now);
    bus.gain.linearRampToValueAtTime(0, now + 0.012);
    for (const osc of voices) osc.stop(now + 0.015);
  };
}
