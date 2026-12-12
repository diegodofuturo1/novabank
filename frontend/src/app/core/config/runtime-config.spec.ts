import { RUNTIME_CONFIG_URL, loadRuntimeConfig, parseRuntimeConfig } from './runtime-config';

const AUTHORITY = 'https://login.novabank.dev/realms/novabank';

function fakeFetch(response: Response): typeof fetch & { calls: Parameters<typeof fetch>[] } {
  const calls: Parameters<typeof fetch>[] = [];
  const fn = (async (...args: Parameters<typeof fetch>) => {
    calls.push(args);
    return response;
  }) as typeof fetch & { calls: Parameters<typeof fetch>[] };
  fn.calls = calls;
  return fn;
}

describe('runtime config', () => {
  it('baixa /config.json sem cache e devolve a configuração', async () => {
    const fetchFn = fakeFetch(Response.json({ authAuthority: AUTHORITY }));

    const config = await loadRuntimeConfig(fetchFn);

    expect(config).toEqual({ authAuthority: AUTHORITY });
    expect(fetchFn.calls[0]).toEqual([RUNTIME_CONFIG_URL, { cache: 'no-store' }]);
  });

  it('falha quando o servidor não entrega o arquivo', async () => {
    const fetchFn = fakeFetch(new Response('', { status: 404 }));

    await expect(loadRuntimeConfig(fetchFn)).rejects.toThrow('HTTP 404');
  });

  it.each([
    ['sem a chave', {}],
    ['vazio', null],
    ['com valor que não é URL', { authAuthority: 'keycloak' }],
    ['com valor que não é texto', { authAuthority: 42 }],
  ])('recusa um arquivo %s', (_caso, raw) => {
    expect(() => parseRuntimeConfig(raw)).toThrow('authAuthority');
  });
});
