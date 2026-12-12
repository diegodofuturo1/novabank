/**
 * Configuração lida em TEMPO DE EXECUÇÃO, não de build.
 *
 * Por quê: a mesma imagem Docker do front roda em dev, homologação e produção ("build uma vez, roda em
 * qualquer lugar"). O que muda entre ambientes (o endereço do Keycloak, por exemplo) não pode estar
 * compilado no JavaScript. Antes de iniciar, o main.ts baixa /config.json:
 * - no `ng serve`, vem de public/config.json (valores de desenvolvimento);
 * - na imagem, o nginx gera a resposta a partir das variáveis de ambiente do container (frontend/nginx).
 */
export interface RuntimeConfig {
  /** Realm do Keycloak, o emissor (issuer) dos tokens. Ex.: http://localhost:8080/realms/novabank */
  readonly authAuthority: string;
}

export const RUNTIME_CONFIG_URL = '/config.json';

/** Baixa e valida a configuração. Sem ela a SPA não sabe onde fazer login: falha alto em vez de adivinhar. */
export async function loadRuntimeConfig(fetchFn: typeof fetch = fetch): Promise<RuntimeConfig> {
  // no-store: o arquivo muda por ambiente e não tem hash no nome, então nunca pode vir de cache
  const response = await fetchFn(RUNTIME_CONFIG_URL, { cache: 'no-store' });
  if (!response.ok) {
    throw new Error(`Não foi possível carregar ${RUNTIME_CONFIG_URL} (HTTP ${response.status}).`);
  }
  return parseRuntimeConfig(await response.json());
}

export function parseRuntimeConfig(raw: unknown): RuntimeConfig {
  const authAuthority = (raw as Partial<RuntimeConfig> | null)?.authAuthority;
  if (typeof authAuthority !== 'string' || !URL.canParse(authAuthority)) {
    throw new Error(`${RUNTIME_CONFIG_URL}: "authAuthority" ausente ou não é uma URL válida.`);
  }
  return { authAuthority };
}
