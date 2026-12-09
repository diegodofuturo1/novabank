import { TestBed } from '@angular/core/testing';
import { Route, Router, UrlSegment, UrlTree, provideRouter } from '@angular/router';
import { AuthStore } from './auth.store';
import { authGuard, guestGuard, roleGuard } from './auth.guards';
import type { CanMatchFn } from '@angular/router';

/** Guards funcionais rodam dentro de um contexto de injeção: runInInjectionContext simula isso. */
function run(guard: CanMatchFn, path = 'contas/nova') {
  const segments = path.split('/').map((p) => new UrlSegment(p, {}));
  const snapshot = {} as Parameters<CanMatchFn>[2]; // novo no Angular 22: snapshot parcial da rota
  return TestBed.runInInjectionContext(() => guard({} as Route, segments, snapshot));
}

const urlOf = (result: unknown) => TestBed.inject(Router).serializeUrl(result as UrlTree);

describe('auth guards', () => {
  let auth: InstanceType<typeof AuthStore>;

  beforeEach(() => {
    sessionStorage.clear();
    TestBed.configureTestingModule({ providers: [provideRouter([])] });
    auth = TestBed.inject(AuthStore);
  });

  it('authGuard manda para o login guardando o destino', () => {
    expect(urlOf(run(authGuard))).toBe('/login?returnUrl=%2Fcontas%2Fnova');
  });

  it('authGuard libera quem está logado', () => {
    auth.login({ name: 'Ana', cpf: '52998224725', role: 'customer' });
    expect(run(authGuard)).toBe(true);
  });

  it('guestGuard tira do login quem já entrou', () => {
    auth.login({ name: 'Ana', cpf: '52998224725', role: 'customer' });
    expect(urlOf(run(guestGuard))).toBe('/inicio');
  });

  it('roleGuard bloqueia cliente na área admin', () => {
    auth.login({ name: 'Ana', cpf: '52998224725', role: 'customer' });
    expect(urlOf(run(roleGuard('admin')))).toBe('/inicio');
  });

  it('roleGuard libera admin', () => {
    auth.login({ name: 'Ana', cpf: '52998224725', role: 'admin' });
    expect(run(roleGuard('admin'))).toBe(true);
  });
});
