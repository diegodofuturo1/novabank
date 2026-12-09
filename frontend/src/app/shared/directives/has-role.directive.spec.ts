import { Component } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { render, screen } from '@testing-library/angular';
import { AuthStore } from '../../core/auth/auth.store';
import { HasRoleDirective } from './has-role.directive';

@Component({
  imports: [HasRoleDirective],
  template: `<a *appHasRole="'admin'" href="/admin">Backoffice</a>`,
})
class HostComponent {}

describe('HasRoleDirective', () => {
  beforeEach(() => sessionStorage.clear());

  it('mostra o conteúdo para quem tem o papel', async () => {
    await render(HostComponent);
    TestBed.inject(AuthStore).login({ name: 'Ana', cpf: '52998224725', role: 'admin' });

    expect(await screen.findByText('Backoffice')).toBeTruthy();
  });

  it('esconde para quem não tem', async () => {
    await render(HostComponent);
    TestBed.inject(AuthStore).login({ name: 'Ana', cpf: '52998224725', role: 'customer' });
    TestBed.tick();

    expect(screen.queryByText('Backoffice')).toBeNull();
  });

  it('reage ao logout', async () => {
    const { fixture } = await render(HostComponent);
    const auth = TestBed.inject(AuthStore);
    auth.login({ name: 'Ana', cpf: '52998224725', role: 'admin' });
    await fixture.whenStable();
    expect(screen.queryByText('Backoffice')).toBeTruthy();

    auth.logout();
    await fixture.whenStable();

    expect(screen.queryByText('Backoffice')).toBeNull();
  });
});
