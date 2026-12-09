import { TestBed } from '@angular/core/testing';
import { Route, Router, UrlSegment, UrlTree, provideRouter } from '@angular/router';
import type { CanMatchFn } from '@angular/router';
import { FakeOidc, provideFakeOidc } from '../../testing/fake-oidc';
import { authCallbackRedirect, authGuard, guestGuard, roleGuard } from './auth.guards';

/** Guards funcionais rodam dentro de um contexto de injeção: runInInjectionContext simula isso. */
function run(guard: CanMatchFn, path = 'contas/nova') {
  const segments = path.split('/').map((p) => new UrlSegment(p, {}));
  const snapshot = {} as Parameters<CanMatchFn>[2]; // novo no Angular 22: snapshot parcial da rota
  return TestBed.runInInjectionContext(() => guard({} as Route, segments, snapshot));
}

const urlOf = (result: unknown) =>
  typeof result === 'string' ? result : TestBed.inject(Router).serializeUrl(result as UrlTree);

describe('auth guards', () => {
  let oidc: FakeOidc;

  beforeEach(() => {
    sessionStorage.clear();
    oidc = new FakeOidc();
    TestBed.configureTestingModule({ providers: [provideRouter([]), provideFakeOidc(oidc)] });
  });

  it('authGuard manda para o login guardando o destino', () => {
    expect(urlOf(run(authGuard))).toBe('/login?returnUrl=%2Fcontas%2Fnova');
  });

  it('authGuard libera quem está logado', () => {
    oidc.signIn();
    expect(run(authGuard)).toBe(true);
  });

  it('guestGuard tira do login quem já entrou', () => {
    expect(run(guestGuard)).toBe(true);
    oidc.signIn();
    expect(urlOf(run(guestGuard))).toBe('/inicio');
  });

  it('roleGuard barra cliente na área admin', () => {
    oidc.signIn({ roles: ['customer'] });
    expect(urlOf(run(roleGuard('admin')))).toBe('/inicio');
  });

  it('roleGuard libera admin', () => {
    oidc.signIn({ roles: ['customer', 'admin'] });
    expect(run(roleGuard('admin'))).toBe(true);
  });

  describe('authCallbackRedirect (volta do Keycloak)', () => {
    const callback = () => urlOf(TestBed.runInInjectionContext(authCallbackRedirect));

    it('login concluído: vai para o destino guardado', () => {
      sessionStorage.setItem('novabank.returnUrl', '/admin');
      oidc.signIn();

      expect(callback()).toBe('/admin');
    });

    it('login falhou: volta ao login com aviso', () => {
      expect(callback()).toBe('/login?falha=1');
    });

    it('sem destino guardado: início', () => {
      oidc.signIn();

      expect(callback()).toBe('/inicio');
    });
  });
});
