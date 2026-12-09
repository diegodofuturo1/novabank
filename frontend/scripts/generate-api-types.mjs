// Gera src/app/core/api/<serviço>.schema.ts a partir de openapi/<serviço>-v1.json (openapi-typescript).
// Um arquivo por serviço: cada API é dona do seu contrato, e o compilador aponta onde uma mudança quebra o app.
import { execSync } from 'node:child_process';
import { readdirSync } from 'node:fs';
import { fileURLToPath } from 'node:url';

const root = fileURLToPath(new URL('..', import.meta.url));
const specs = readdirSync(`${root}/openapi`).filter((file) => /^[a-z-]+-v1\.json$/.test(file));

for (const spec of specs) {
  const service = spec.replace('-v1.json', '');
  // Nomes validados pela regex acima: seguros para montar a linha de comando
  execSync(
    `npx -y openapi-typescript@7.13.0 openapi/${spec} -o src/app/core/api/${service}.schema.ts`,
    { cwd: root, stdio: 'inherit' },
  );
}
