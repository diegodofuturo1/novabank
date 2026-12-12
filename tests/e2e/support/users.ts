import path from 'node:path';

/** Usuários do realm de desenvolvimento (infra/k8s/helm/novabank/files/keycloak/novabank-realm.json). */
export interface User {
  readonly username: string;
  readonly password: string;
}

// Senha pública do realm de dev (está no README). Outro ambiente passa a sua por variável.
const password = process.env.E2E_PASSWORD ?? 'Senha@123';

export const users = {
  ana: { username: 'ana', password },
  bruno: { username: 'bruno', password },
} as const satisfies Record<string, User>;

/** Onde o auth.setup.ts guarda os cookies da sessão do Keycloak de cada usuário. */
export function storageStatePath(user: User): string {
  return path.join(import.meta.dirname, '..', '.auth', `${user.username}.json`);
}
