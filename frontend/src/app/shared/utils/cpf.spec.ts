import { formatCpf, isValidCpf, onlyDigits } from './cpf';

describe('cpf utils', () => {
  describe('isValidCpf', () => {
    it.each([
      '52998224725',
      '529.982.247-25',
      '11144477735',
      // O 1º dígito sai de um resto 10, que vira 0 (o caso especial do módulo 11)
      '10000000108',
    ])('aceita CPF válido %s', (cpf) => {
      expect(isValidCpf(cpf)).toBe(true);
    });

    it.each([
      ['2º dígito verificador errado', '52998224724'],
      // 1º dígito errado (3 em vez de 2) e o 2º calculado em cima dele: só a conferência do 1º pega
      ['1º dígito verificador errado', '52998224733'],
      // Passa no cálculo dos dígitos verificadores: só a regra dos repetidos recusa
      ['todos os dígitos iguais', '11111111111'],
      ['tamanho menor', '5299822472'],
      // Os 11 primeiros formam um CPF válido: só a checagem de tamanho recusa
      ['tamanho maior', '529982247250'],
      ['vazio', ''],
      ['nulo', null],
    ])('rejeita %s', (_caso, cpf) => {
      expect(isValidCpf(cpf)).toBe(false);
    });
  });

  it('onlyDigits remove pontuação', () => {
    expect(onlyDigits('529.982.247-25')).toBe('52998224725');
  });

  it.each([null, undefined])('onlyDigits de %s é texto vazio', (value) => {
    expect(onlyDigits(value)).toBe('');
  });

  // Os limites de cada faixa (3, 6 e 9 dígitos) são onde um <= trocado por < apareceria
  it.each([
    ['529', '529'],
    ['5299', '529.9'],
    ['529982', '529.982'],
    ['5299822', '529.982.2'],
    ['529982247', '529.982.247'],
    ['52998224725', '529.982.247-25'],
    ['529982247251234', '529.982.247-25'],
  ])('formatCpf formata progressivamente %s → %s', (input, expected) => {
    expect(formatCpf(input)).toBe(expected);
  });
});
