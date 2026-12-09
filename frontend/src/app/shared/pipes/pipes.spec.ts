import { AccountStatusPipe } from './account-status.pipe';
import { BrlPipe } from './brl.pipe';
import { CpfPipe } from './cpf.pipe';

// Intl usa espaço não separável (U+00A0) entre "R$" e o número
const nbsp = (text: string) => text.replace(/ /g, String.fromCharCode(0xa0));

describe('BrlPipe', () => {
  const pipe = new BrlPipe();

  it.each([
    [0, 'R$ 0,00'],
    [1234.5, 'R$ 1.234,50'],
    [1000000, 'R$ 1.000.000,00'],
  ])('%s → %s', (value, expected) => {
    expect(pipe.transform(value)).toBe(nbsp(expected));
  });

  it('mostra travessão para valor ausente', () => {
    expect(pipe.transform(null)).toBe('—');
  });
});

describe('CpfPipe', () => {
  const pipe = new CpfPipe();

  it('formata', () => expect(pipe.transform('52998224725')).toBe('529.982.247-25'));
  it('mascara (LGPD)', () =>
    expect(pipe.transform('52998224725', 'masked')).toBe('***.982.247-**'));
  it('mantém valor já mascarado pelo backend', () =>
    expect(pipe.transform('***.982.247-**')).toBe('***.982.247-**'));
  it('vazio vira string vazia', () => expect(pipe.transform(null)).toBe(''));
});

describe('AccountStatusPipe', () => {
  it('traduz o status', () => {
    expect(new AccountStatusPipe().transform('Blocked')).toBe('Bloqueada');
  });
});
