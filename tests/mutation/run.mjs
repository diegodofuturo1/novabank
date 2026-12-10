// Roda o teste de mutação (Stryker.NET) em todos os alvos desta pasta, um por vez, e resume no fim.
// Uso (na raiz): npm run mutation:dotnet            → todos
//                npm run mutation:dotnet -- fraud    → só os configs cujo nome contém "fraud"
// Falha (exit 1) se algum alvo ficar abaixo do "break" do seu config. Relatórios em StrykerOutput/<alvo>/.
import { spawnSync } from 'node:child_process';
import { readdirSync, readFileSync } from 'node:fs';
import path from 'node:path';

const here = import.meta.dirname;
const root = path.resolve(here, '..', '..');
const filter = process.argv[2] ?? '';
const configs = readdirSync(here).filter((f) => f.endsWith('.json') && f.includes(filter));

const results = [];
for (const file of configs) {
  const name = path.basename(file, '.json');
  const output = path.join(root, 'StrykerOutput', name);
  console.log(`\n=== ${name} ===`);
  const run = spawnSync(
    'dotnet',
    [
      'stryker',
      '--config-file',
      file,
      '--output',
      output,
      '--reporter',
      'cleartext',
      '--reporter',
      'html',
      '--reporter',
      'json',
    ],
    { cwd: here, stdio: 'inherit', shell: process.platform === 'win32' },
  );
  const { thresholds } = JSON.parse(readFileSync(path.join(here, file), 'utf8'))['stryker-config'];
  results.push({ name, score: readScore(output), break: thresholds.break, exit: run.status });
}

console.log('\nAlvo                  Score    Mínimo');
for (const r of results) {
  const score = r.score === null ? '   ?' : `${r.score.toFixed(1).padStart(5)}%`;
  console.log(`${r.name.padEnd(20)} ${score}   ${r.break}%${r.exit === 0 ? '' : '  ✘'}`);
}
process.exit(results.every((r) => r.exit === 0) ? 0 : 1);

/** Score = mortos / (mortos + sobreviventes + sem cobertura), como o Stryker calcula. */
function readScore(output) {
  try {
    const report = JSON.parse(
      readFileSync(path.join(output, 'reports', 'mutation-report.json'), 'utf8'),
    );
    let killed = 0;
    let total = 0;
    for (const file of Object.values(report.files)) {
      for (const m of file.mutants) {
        if (m.status === 'Killed' || m.status === 'Timeout') killed++;
        if (['Killed', 'Timeout', 'Survived', 'NoCoverage'].includes(m.status)) total++;
      }
    }
    return total === 0 ? 100 : (killed / total) * 100;
  } catch {
    return null;
  }
}
