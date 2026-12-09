import { Component } from '@angular/core';
import { FormControl, ReactiveFormsModule } from '@angular/forms';
import { render, screen } from '@testing-library/angular';
import userEvent from '@testing-library/user-event';
import { CpfInputDirective } from './cpf-input.directive';
import { MoneyInputDirective } from './money-input.directive';

@Component({
  imports: [ReactiveFormsModule, CpfInputDirective, MoneyInputDirective],
  template: `
    <label for="cpf">CPF</label>
    <input id="cpf" appCpfInput [formControl]="cpf" />
    <label for="valor">Valor</label>
    <input id="valor" appMoneyInput [formControl]="amount" />
  `,
})
class HostComponent {
  readonly cpf = new FormControl<string | null>(null);
  readonly amount = new FormControl<number | null>(null);
}

async function setup() {
  const { fixture } = await render(HostComponent);
  return { host: fixture.componentInstance, user: userEvent.setup() };
}

describe('CpfInputDirective', () => {
  it('mostra formatado e guarda só dígitos', async () => {
    const { host, user } = await setup();
    const input = screen.getByLabelText<HTMLInputElement>('CPF');

    await user.type(input, '52998224725');

    expect(input.value).toBe('529.982.247-25');
    expect(host.cpf.value).toBe('52998224725');
  });

  it('formata valor vindo do modelo (writeValue)', async () => {
    const { host } = await setup();
    host.cpf.setValue('52998224725');
    expect(screen.getByLabelText<HTMLInputElement>('CPF').value).toBe('529.982.247-25');
  });

  it('marca como touched ao sair do campo', async () => {
    const { host, user } = await setup();
    await user.click(screen.getByLabelText('CPF'));
    await user.tab();
    expect(host.cpf.touched).toBe(true);
  });
});

describe('MoneyInputDirective', () => {
  it('dígitos entram pela direita, em centavos', async () => {
    const { host, user } = await setup();
    const input = screen.getByLabelText<HTMLInputElement>('Valor');

    await user.type(input, '123456');

    expect(input.value).toBe('1.234,56');
    expect(host.amount.value).toBe(1234.56);
  });

  it('apagar tudo volta para null', async () => {
    const { host, user } = await setup();
    const input = screen.getByLabelText<HTMLInputElement>('Valor');

    await user.type(input, '12');
    await user.clear(input);

    expect(host.amount.value).toBeNull();
    expect(input.value).toBe('');
  });

  it('ignora letras', async () => {
    const { host, user } = await setup();
    await user.type(screen.getByLabelText('Valor'), 'a1b0c0');
    expect(host.amount.value).toBe(1);
  });
});
