import { AbstractControl, FormControl } from '@angular/forms';
import { AppValidators } from './validators';

describe('AppValidators', () => {
  describe('cpf', () => {
    it('ignora campo vazio (papel do required)', () => {
      expect(AppValidators.cpf(new FormControl(''))).toBeNull();
    });

    it('aceita CPF válido', () => {
      expect(AppValidators.cpf(new FormControl('52998224725'))).toBeNull();
    });

    it('rejeita CPF inválido', () => {
      expect(AppValidators.cpf(new FormControl('12345678900'))).toEqual({ cpf: { length: 11 } });
    });
  });

  describe('money', () => {
    const validate = (value: number | null) =>
      AppValidators.money({ max: 1000 })(new FormControl(value));

    it.each([0.01, 0.29, 10, 999.99, 1000])('aceita %s', (value) => {
      // 0.29 é o caso clássico de ponto flutuante: 0.29 * 100 = 28.999999999999996
      expect(validate(value)).toBeNull();
    });

    it('ignora vazio', () => expect(validate(null)).toBeNull());
    // FormControl troca undefined por null; um ControlValueAccessor próprio pode entregar undefined
    it('ignora undefined', () =>
      expect(
        AppValidators.money()({ value: undefined } as unknown as AbstractControl<number | null>),
      ).toBeNull());
    // Os detalhes (min, max, actual) alimentam a mensagem de erro: conferir só "tem erro" não basta
    it('rejeita zero', () => expect(validate(0)).toEqual({ moneyMin: { min: 0, actual: 0 } }));
    it('rejeita negativo', () =>
      expect(validate(-5)).toEqual({ moneyMin: { min: 0, actual: -5 } }));
    it('rejeita acima do máximo', () =>
      expect(validate(1000.01)).toEqual({ moneyMax: { max: 1000, actual: 1000.01 } }));
    it('sem máximo, aceita valor alto', () =>
      expect(AppValidators.money()(new FormControl(1_000_000))).toBeNull());
    it('rejeita 3 casas decimais', () => expect(validate(10.005)).toEqual({ moneyScale: true }));
  });

  describe('notBlank', () => {
    it('rejeita só espaços', () => {
      expect(AppValidators.notBlank(new FormControl('   '))).toEqual({ blank: true });
    });

    it('aceita texto', () => {
      expect(AppValidators.notBlank(new FormControl('Ana'))).toBeNull();
    });
  });
});
