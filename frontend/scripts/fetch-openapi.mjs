// Baixa o contrato OpenAPI da Accounts API (precisa estar rodando) e salva uma cópia versionada.
// O arquivo salvo é a "fonte da verdade" para gerar os tipos TypeScript (npm run api:types).
import { writeFile } from 'node:fs/promises';

const url = process.env.ACCOUNTS_OPENAPI_URL ?? 'http://localhost:5101/openapi/v1.json';
const output = new URL('../openapi/accounts-v1.json', import.meta.url);

const response = await fetch(url).catch((error) => {
  console.error(`Não consegui acessar ${url}. A Accounts API está rodando?\n${error.message}`);
  process.exit(1);
});

if (!response.ok) {
  console.error(`${url} respondeu ${response.status}`);
  process.exit(1);
}

const document = await response.json();
await writeFile(output, JSON.stringify(document, null, 2) + '\n');
console.log(
  `Contrato salvo em openapi/accounts-v1.json (${Object.keys(document.paths).length} rotas)`,
);
