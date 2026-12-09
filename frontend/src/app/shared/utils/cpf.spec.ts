import { formatCpf, isValidCpf, onlyDigits } from './cpf';

describe('cpf utils', () => {
  describe('isValidCpf', () => {
    it.each(['52998224725', '529.982.247-25', '11144477735'])('aceita CPF válido %s', (cpf) => {
      expect(isValidCpf(cpf)).toBe(true);
    });

    it.each([
      ['dígito verificador errado', '52998224724'],
      ['todos os dígitos iguais', '11111111111'],
      ['tamanho menor', '5299822472'],
      ['vazio', ''],
      ['nulo', null],
    ])('rejeita %s', (_caso, cpf) => {
      expect(isValidCpf(cpf)).toBe(false);
    });
  });

  it('onlyDigits remove pontuação', () => {
    expect(onlyDigits('529.982.247-25')).toBe('52998224725');
  });

  it.each([
    ['529', '529'],
    ['5299', '529.9'],
    ['5299822', '529.982.2'],
    ['52998224725', '529.982.247-25'],
    ['529982247251234', '529.982.247-25'],
  ])('formatCpf formata progressivamente %s → %s', (input, expected) => {
    expect(formatCpf(input)).toBe(expected);
  });
});
