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

  it.each([null, undefined])('mostra travessão para valor ausente (%s)', (value) => {
    expect(pipe.transform(value)).toBe('—');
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
  it('CPF incompleto passa sem formatar', () => expect(pipe.transform('5299822')).toBe('5299822'));
});

describe('AccountStatusPipe', () => {
  it.each([
    ['Active', 'Ativa'],
    ['Blocked', 'Bloqueada'],
    ['Closed', 'Encerrada'],
  ] as const)('%s → %s', (status, label) => {
    expect(new AccountStatusPipe().transform(status)).toBe(label);
  });
});
