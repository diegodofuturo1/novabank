// Lista os mutantes que sobreviveram (ou não tiveram cobertura) num relatório JSON do Stryker.
// Uso: node tests/mutation/survivors.mjs <caminho do mutation-report.json>
import { readFileSync } from 'node:fs';

const report = JSON.parse(readFileSync(process.argv[2], 'utf8'));
for (const [file, data] of Object.entries(report.files)) {
  const lines = data.source.split('\n');
  for (const m of data.mutants) {
    if (m.status !== 'Survived' && m.status !== 'NoCoverage') continue;
    const where = `${file.split(/[\/]/).slice(-2).join('/')}:${m.location.start.line}`;
    const code = lines[m.location.start.line - 1].trim().slice(0, 100);
    console.log(
      `${m.status.padEnd(10)} ${where.padEnd(45)} ${m.mutatorName.padEnd(22)} → ${JSON.stringify(m.replacement ?? '').slice(0, 50)}\n           ${code}`,
    );
  }
}
