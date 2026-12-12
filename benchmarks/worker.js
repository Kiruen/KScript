const { performance } = require('node:perf_hooks');
const fs = require('node:fs');
const [path, checksum, samples, sampleMs] = process.argv.slice(2);
const workload = new Function(fs.readFileSync(path, 'utf8'))();
const expected = Number(checksum);
const target = Number(sampleMs);

function batch(milliseconds) {
  let iterations = 0, elapsed;
  const start = performance.now();
  do {
    if (workload() !== expected) throw new Error('Workload checksum mismatch');
    iterations++;
    elapsed = performance.now() - start;
  } while (elapsed < milliseconds);
  return { ns: elapsed * 1e6 / iterations, iterations };
}

batch(target * 4);
console.log(JSON.stringify({ samples: Array.from({ length: Number(samples) }, () => batch(target)) }));
process.stdin.resume();
