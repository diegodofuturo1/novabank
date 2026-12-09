import { TestBed } from '@angular/core/testing';
import { FakeOidc, provideFakeOidc } from '../../testing/fake-oidc';
import { AuthStore, safeInternalUrl } from './auth.store';

describe('AuthStore', () => {
  let oidc: FakeOidc;
  let auth: InstanceType<typeof AuthStore>;

  beforeEach(() => {
    sessionStorage.clear();
    oidc = new FakeOidc();
    TestBed.configureTestingModule({ providers: provideFakeOidc(oidc) });
    auth = TestBed.inject(AuthStore);
  });

  it('começa sem sessão', () => {
    expect(auth.isAuthenticated()).toBe(false);
    expect(auth.session()).toBeNull();
  });

  it('monta a sessão a partir das claims do Keycloak', () => {
    oidc.signIn({ username: 'carla', name: 'Carla Admin', roles: ['customer', 'admin'] });

    expect(auth.session()).toEqual({
      username: 'carla',
      name: 'Carla Admin',
      cpf: '52998224725',
      roles: ['customer', 'admin'],
    });
    expect(auth.isAdmin()).toBe(true);
    expect(auth.firstName()).toBe('Carla');
    expect(auth.hasRole('admin')).toBe(true);
  });

  it('descarta papéis desconhecidos e CPF fora do formato', () => {
    // offline_access e default-roles-novabank também vêm na claim roles do Keycloak
    oidc.signIn({ roles: ['offline_access', 'customer', 'default-roles-novabank'], cpf: '123' });

    expect(auth.session()?.roles).toEqual(['customer']);
    expect(auth.session()?.cpf).toBe('');
    expect(auth.isAdmin()).toBe(false);
  });

  it('usa o username quando o nome não vem', () => {
    oidc.signIn({ username: 'bruno', name: '  ' });

    expect(auth.firstName()).toBe('bruno');
  });

  it('login guarda o destino (só interno) e vai ao Keycloak', () => {
    auth.login('/contas/nova');

    expect(oidc.authorize).toHaveBeenCalled();
    expect(auth.consumeReturnUrl()).toBe('/contas/nova');
    expect(auth.consumeReturnUrl()).toBe('/inicio'); // consumido: só vale uma vez
  });

  it('logout revoga os tokens e limpa a sessão', () => {
    oidc.signIn();

    auth.logout();

    expect(oidc.logoffAndRevokeTokens).toHaveBeenCalled();
    expect(auth.isAuthenticated()).toBe(false);
  });

  it.each([
    ['/contas/1', '/contas/1'],
    ['//site-malicioso.com', '/inicio'],
    ['/\\site-malicioso.com', '/inicio'],
    ['https://site-malicioso.com', '/inicio'],
    [null, '/inicio'],
  ])('safeInternalUrl(%s) = %s', (url, expected) => {
    expect(safeInternalUrl(url)).toBe(expected);
  });
});
