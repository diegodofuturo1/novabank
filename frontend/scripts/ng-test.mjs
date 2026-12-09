// Contorna um bug do Vitest no Windows: se o diretório atual começa com a letra do drive em minúscula
// ("c:\..." — comum no terminal do VS Code), o Vitest carrega o mesmo módulo duas vezes e falha com
// "Vitest failed to find the runner". Normalizamos para "C:\..." e repassamos os argumentos ao ng test.
import { spawnSync } from 'node:child_process';

const cwd = process.cwd().replace(/^[a-z]:/, (drive) => drive.toUpperCase());
const result = spawnSync('npx', ['ng', 'test', ...process.argv.slice(2)], {
  cwd,
  stdio: 'inherit',
  shell: process.platform === 'win32',
});
process.exit(result.status ?? 1);
