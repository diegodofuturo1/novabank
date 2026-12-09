import { Component } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { render, screen } from '@testing-library/angular';
import { FakeOidc, provideFakeOidc } from '../../testing/fake-oidc';
import { HasRoleDirective } from './has-role.directive';

@Component({
  imports: [HasRoleDirective],
  template: `<a *appHasRole="'admin'" href="/admin">Backoffice</a>`,
})
class HostComponent {}

describe('HasRoleDirective', () => {
  let oidc: FakeOidc;

  async function setup() {
    oidc = new FakeOidc();
    return render(HostComponent, { providers: provideFakeOidc(oidc) });
  }

  it('mostra o conteúdo para quem tem o papel', async () => {
    await setup();
    oidc.signIn({ roles: ['customer', 'admin'] });

    expect(await screen.findByText('Backoffice')).toBeTruthy();
  });

  it('esconde para quem não tem', async () => {
    await setup();
    oidc.signIn({ roles: ['customer'] });
    TestBed.tick();

    expect(screen.queryByText('Backoffice')).toBeNull();
  });

  it('reage ao logout', async () => {
    const { fixture } = await setup();
    oidc.signIn({ roles: ['admin'] });
    await fixture.whenStable();
    expect(screen.queryByText('Backoffice')).toBeTruthy();

    oidc.signOut();
    await fixture.whenStable();

    expect(screen.queryByText('Backoffice')).toBeNull();
  });
});
