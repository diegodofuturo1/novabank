import { render, screen } from '@testing-library/angular';
import userEvent from '@testing-library/user-event';
import { FakeOidc, provideFakeOidc } from '../../testing/fake-oidc';
import LoginPage from './login.page';

async function setup(inputs: { returnUrl?: string; falha?: string } = {}) {
  sessionStorage.clear();
  const oidc = new FakeOidc();
  await render(LoginPage, { providers: provideFakeOidc(oidc), inputs });
  return { user: userEvent.setup(), oidc };
}

describe('LoginPage', () => {
  it('não tem campo de senha: o login acontece no Keycloak', async () => {
    await setup();

    expect(screen.queryByLabelText(/senha/i)).toBeNull();
    expect(screen.getByRole('button', { name: 'Entrar' })).toBeTruthy();
  });

  it('Entrar redireciona ao Keycloak guardando o destino', async () => {
    const { user, oidc } = await setup({ returnUrl: '/admin' });

    await user.click(screen.getByRole('button', { name: 'Entrar' }));

    expect(oidc.authorize).toHaveBeenCalledOnce();
    expect(sessionStorage.getItem('novabank.returnUrl')).toBe('/admin');
  });

  it('ignora returnUrl externo (open redirect)', async () => {
    const { user } = await setup({ returnUrl: '//site-malicioso.com' });

    await user.click(screen.getByRole('button', { name: 'Entrar' }));

    expect(sessionStorage.getItem('novabank.returnUrl')).toBe('/inicio');
  });

  it('avisa quando a volta do Keycloak falhou', async () => {
    await setup({ falha: '1' });

    expect(screen.getByRole('alert').textContent).toContain('Não foi possível concluir o login');
  });

  it('em desenvolvimento lista os usuários de teste', async () => {
    await setup();

    expect(screen.getByLabelText('Usuários de teste').textContent).toContain('carla');
  });
});
