import { AbstractControl, ValidationErrors, ValidatorFn } from '@angular/forms';
import { isValidCpf, onlyDigits } from '../utils/cpf';

/** Validadores customizados. Rodam no navegador para dar feedback imediato; o backend valida de novo. */
export class AppValidators {
  /** { cpf: true } quando preenchido e inválido. Campo vazio é papel do Validators.required. */
  static cpf(control: AbstractControl<string | null>): ValidationErrors | null {
    const value = control.value;
    if (!value) return null;
    return isValidCpf(value) ? null : { cpf: { length: onlyDigits(value).length } };
  }

  /** Valor monetário: maior que `min` e no máximo 2 casas decimais. */
  static money(options: { min?: number; max?: number } = {}): ValidatorFn {
    const { min = 0, max } = options;
    return (control: AbstractControl<number | null>): ValidationErrors | null => {
      const value = control.value;
      // Mutante equivalente: sem o `=== undefined`, as comparações abaixo dão todas false com undefined (NaN) e
      // o resultado também é null. A checagem fica por clareza.
      // Stryker disable next-line ConditionalExpression
      if (value === null || value === undefined) return null;
      if (value <= min) return { moneyMin: { min, actual: value } };
      // Mutante equivalente: em JS, `value > undefined` é sempre false. O `max !== undefined` existe pelo tipo.
      // Stryker disable next-line ConditionalExpression
      if (max !== undefined && value > max) return { moneyMax: { max, actual: value } };
      // Tolerância: em ponto flutuante 0.29 * 100 = 28.999999999999996
      const cents = value * 100;
      // Mutante equivalente: `>` ou `>=` só diferem com a diferença EXATAMENTE igual a 1e-6, que não ocorre
      // Stryker disable next-line EqualityOperator
      if (Math.abs(cents - Math.round(cents)) > 1e-6) return { moneyScale: true };
      return null;
    };
  }

  /** Impede nome só com espaços (o required aceita "   "). */
  static notBlank(control: AbstractControl<string | null>): ValidationErrors | null {
    const value = control.value;
    return value && value.trim().length === 0 ? { blank: true } : null;
  }
}
