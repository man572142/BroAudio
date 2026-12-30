// pack.js <out>: turns the recordings in <out>/rec/<label>/ into the page in <out>/page/.
// pack.js <out> preview: checks the page and writes it as one self-contained <out>/page/preview.html.
const fs = require('fs'), path = require('path');
const out = process.argv[2], page = path.join(out, 'page'), rec = path.join(out, 'rec');
const read = file => fs.readFileSync(file, 'utf8');
const inScript = text => text.replace(/<\/script/gi, '<\\/script');

if (process.argv[3] === 'preview') preview(); else pack();

function pack() {
  fs.mkdirSync(page, { recursive: true });
  // A label without a manifest is a recording that didn't finish.
  const labels = fs.readdirSync(rec).filter(label => fs.existsSync(path.join(rec, label, 'manifest.json')));
  if (!labels.length) throw new Error(`No finished recording in ${rec}`);
  for (const label of labels) if (!/^[\w.-]+$/.test(label)) throw new Error(`Use letters, digits, dots and dashes in the label "${label}"`);

  const recorded = {}, manifests = {};
  for (const label of labels) {
    const manifest = manifests[label] = JSON.parse(read(path.join(rec, label, 'manifest.json'))), runs = {};
    const halve = manifest.sampleRate >= 40000, peaks = [];
    manifest.cases.forEach((item, c) => item.runs.forEach((run, r) => {
      const { take, index } = typical(run.takes), key = `${c + 1}-${r}`, file = path.join(rec, label, `${key}-${index}.f32`);
      const entry = runs[key] = { r: take.result, n: run.takes.length, m: take.marks };
      if (!fs.existsSync(file)) return;
      const bytes = fs.readFileSync(file), heard = new Float32Array(bytes.buffer.slice(bytes.byteOffset, bytes.byteOffset + bytes.length));
      const samples = halve ? halfRate(heard) : heard, pcm = new Int16Array(samples.length);
      samples.forEach((s, i) => { pcm[i] = Math.round(Math.max(-1, Math.min(1, s)) * 32767); peaks[c] = Math.max(peaks[c] ?? 0, Math.abs(s)); });
      entry.a = Buffer.from(pcm.buffer).toString('base64');
      console.log(`${label} ${key} take ${index + 1} of ${run.takes.length}: ${take.result}`);
    }));
    const { unity, frameRate, sampleRate, bufferSize, fullLevel } = manifest;
    recorded[label] = { unity, frameRate, sampleRate, bufferSize, fullLevel, rate: halve ? sampleRate / 2 : sampleRate, peaks: Array.from(peaks, p => p ?? 0) };
    fs.writeFileSync(path.join(page, `rec-${label}.js`),
      `// Recorded from Unity: 16-bit mono, base64. Key: case-run. r: measured, n: takes, m: marks.\n(self.REC??={})[${JSON.stringify(label)}]={\n${Object.entries(runs).map(([k, v]) => `"${k}":${JSON.stringify(v)}`).join(',\n')}\n};\n`);
  }
  const first = manifests[labels[0]], shape = m => JSON.stringify(m.cases.map(item => item.runs.map(run => run.isIssue)));
  for (const label of labels) if (shape(manifests[label]) !== shape(first)) throw new Error(`${label} was recorded with other cases than ${labels[0]}. Record it again.`);

  fs.writeFileSync(path.join(page, 'versions.js'), `// Written by pack.js on every run.\nself.RECORDED=${JSON.stringify(recorded, null, 1)};\n`);
  // The text belongs to whoever writes the page, so it's only drafted once.
  if (!fs.existsSync(path.join(page, 'index.html'))) fs.copyFileSync(path.join(__dirname, 'index.html'), path.join(page, 'index.html'));
  if (!fs.existsSync(path.join(page, 'cases.js'))) fs.writeFileSync(path.join(page, 'cases.js'), draft(first, labels, manifests));
  console.log(`page: ${page}`);
}

// The middle take: the lower one of the two when the count is even.
function typical(takes) {
  const order = takes.map((take, index) => ({ take, index })).sort((a, b) => a.take.score - b.take.score);
  return order[Math.floor((order.length - 1) / 2)];
}

// Half-band low-pass, then every second sample.
function halfRate(x) {
  const taps = 31, half = (taps - 1) / 2;
  const h = Array.from({ length: taps }, (_, i) => {
    const m = i - half, window = 0.54 - 0.46 * Math.cos(2 * Math.PI * i / (taps - 1));
    return (m === 0 ? 0.5 : Math.sin(Math.PI * m / 2) / (Math.PI * m)) * window;
  });
  const gain = h.reduce((a, b) => a + b), y = new Float32Array(x.length >> 1);
  for (let i = 0; i < y.length; i++) for (let j = 0; j < taps; j++) y[i] += (x[2 * i + j - half] || 0) * h[j] / gain;
  return y;
}

function draft(manifest, labels, manifests) {
  const cases = manifest.cases.map((item, c) => ({
    title: item.title, when: item.when, hear: item.listen, see: item.look, why: item.why, status: item.status, workaround: '',
    code: item.runs.map(run => run.code).join('\n'), visual: !item.listen, zoom: null,
    runs: item.runs.map((run, r) => run.isIssue
      ? { name: run.name, cells: Object.fromEntries(labels.map(label => [label, `TODO: ${typical(manifests[label].cases[c].runs[r].takes).take.result}`])) }
      : { name: run.name }),
  }));
  return `// The page's text. pack.js drafted it from the demo and won't touch it again.
// versions: [label, name on the page]. reference: the version whose reference runs are shown. A case can override it.
// cells: the verdict per version in a few words, or exactly 'OK'. Leave a version out if it wasn't tested.
// zoom: null for the whole recording, {from,to} in seconds, or {mark,before,after} around a mark of the demo.
// Text in \`backticks\` becomes code.
self.PAGE=${JSON.stringify({ versions: labels.map(label => [label, `TODO: ${label}`]), reference: labels[labels.length - 1], cases }, null, 2)};
`;
}

function preview() {
  let html = read(path.join(page, 'index.html'));
  const text = html + read(path.join(page, 'cases.js')), left = text.split('\n').filter(line => line.includes('TODO'));
  if (left.length) { console.error(`Still to write:\n${left.map(line => line.trim()).join('\n')}`); process.exitCode = 1; }
  const names = fs.readdirSync(page), script = body => `<script>${inScript(body)}</script>`;
  html = html.replace(/<script src="([^"]+)"><\/script>/g, (_, name) => script(read(path.join(page, name))));
  const shots = Object.fromEntries(names.filter(n => /^shot-.*\.png$/.test(n)).map(n => [n, `data:image/png;base64,${fs.readFileSync(path.join(page, n)).toString('base64')}`]));
  const inline = script(`self.FILES=${JSON.stringify(shots)}`) + names.filter(n => /^rec-.*\.js$/.test(n)).map(n => script(read(path.join(page, n)))).join('\n');
  html = html.replace('<!-- recordings -->', () => inline);
  fs.writeFileSync(path.join(page, 'preview.html'), html);
  console.log(path.join(page, 'preview.html'));
}
