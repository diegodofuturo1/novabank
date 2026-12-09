// Baixa o contrato OpenAPI de cada API (precisam estar rodando) e salva uma cópia versionada.
// Os arquivos salvos são a "fonte da verdade" para gerar os tipos TypeScript (npm run api:types).
//
//   npm run api:fetch                 → todas
//   npm run api:fetch -- statement    → só uma
//
// A porta de cada serviço pode ser trocada por variável de ambiente (ex.: STATEMENT_OPENAPI_URL).
import { writeFile } from 'node:fs/promises';

export const SERVICES = {
  accounts: 'http://localhost:5101/openapi/v1.json',
  transfers: 'http://localhost:5102/openapi/v1.json',
  statement: 'http://localhost:5103/openapi/v1.json',
  notifications: 'http://localhost:5104/openapi/v1.json',
};

const wanted = process.argv.slice(2);
const names = wanted.length > 0 ? wanted : Object.keys(SERVICES);

let failed = false;
for (const name of names) {
  if (!(name in SERVICES)) {
    console.error(`Serviço desconhecido: ${name}. Opções: ${Object.keys(SERVICES).join(', ')}`);
    process.exit(1);
  }

  const url = process.env[`${name.toUpperCase()}_OPENAPI_URL`] ?? SERVICES[name];
  const output = new URL(`../openapi/${name}-v1.json`, import.meta.url);

  try {
    const response = await fetch(url);
    if (!response.ok) throw new Error(`respondeu ${response.status}`);
    const document = await response.json();
    await writeFile(output, JSON.stringify(document, null, 2) + '\n');
    console.log(`✔ openapi/${name}-v1.json (${Object.keys(document.paths).length} rotas)`);
  } catch (error) {
    console.error(`✘ ${name}: não consegui ler ${url}. A API está rodando? (${error.message})`);
    failed = true;
  }
}

process.exit(failed ? 1 : 0);
