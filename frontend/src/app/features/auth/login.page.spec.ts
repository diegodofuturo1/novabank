import { TestBed } from '@angular/core/testing';
import { Router, provideRouter } from '@angular/router';
import { render, screen } from '@testing-library/angular';
import userEvent from '@testing-library/user-event';
import { AuthStore } from '../../core/auth/auth.store';
import LoginPage from './login.page';

async function setup(inputs: { returnUrl?: string } = {}) {
  sessionStorage.clear();
  await render(LoginPage, { providers: [provideRouter([])], inputs });
  const router = TestBed.inject(Router);
  const navigate = vi.spyOn(router, 'navigateByUrl').mockResolvedValue(true);
  return { user: userEvent.setup(), navigate, auth: TestBed.inject(AuthStore) };
}

describe('LoginPage', () => {
  it('mostra erros ao enviar vazio', async () => {
    const { user, auth } = await setup();

    await user.click(screen.getByRole('button', { name: 'Entrar' }));

    expect(screen.getAllByText('Campo obrigatório.')).toHaveLength(2);
    expect(auth.isAuthenticated()).toBe(false);
  });

  it('rejeita CPF inválido', async () => {
    const { user } = await setup();

    await user.type(screen.getByLabelText('CPF'), '12345678900');
    await user.tab();

    expect(await screen.findByText('CPF inválido.')).toBeTruthy();
  });

  it('entra como admin e vai para o destino guardado', async () => {
    const { user, navigate, auth } = await setup({ returnUrl: '/admin' });

    await user.type(screen.getByLabelText('Nome completo'), '  Ana Souza ');
    await user.type(screen.getByLabelText('CPF'), '52998224725');
    await user.click(screen.getByLabelText('Administrador'));
    await user.click(screen.getByRole('button', { name: 'Entrar' }));

    expect(auth.session()).toEqual({ name: 'Ana Souza', cpf: '52998224725', role: 'admin' });
    expect(navigate).toHaveBeenCalledWith('/admin');
  });

  it('ignora returnUrl externo (open redirect)', async () => {
    const { user, navigate } = await setup({ returnUrl: '//site-malicioso.com' });

    await user.type(screen.getByLabelText('Nome completo'), 'Ana');
    await user.type(screen.getByLabelText('CPF'), '52998224725');
    await user.click(screen.getByRole('button', { name: 'Entrar' }));

    expect(navigate).toHaveBeenCalledWith('/inicio');
  });
});
