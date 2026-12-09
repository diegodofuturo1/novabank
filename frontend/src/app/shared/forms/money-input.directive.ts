import { Directive, ElementRef, forwardRef, inject } from '@angular/core';
import { ControlValueAccessor, NG_VALUE_ACCESSOR } from '@angular/forms';

const MAX_CENTS = 99_999_999_999; // R$ 999.999.999,99

const formatter = new Intl.NumberFormat('pt-BR', {
  minimumFractionDigits: 2,
  maximumFractionDigits: 2,
});

/**
 * Campo de dinheiro no estilo "app de banco": os dígitos entram pela direita.
 *   digita 1 → 0,01 · 12 → 0,12 · 123 → 1,23 · 12345 → 123,45
 *
 * Trabalhar em CENTAVOS inteiros evita o erro clássico de ponto flutuante (0.1 + 0.2 !== 0.3).
 * O FormControl recebe um number em reais (123.45) ou null quando vazio.
 */
@Directive({
  selector: 'input[appMoneyInput]',
  host: {
    inputmode: 'numeric',
    autocomplete: 'off',
    '(input)': 'onInput()',
    '(blur)': 'onTouched()',
  },
  providers: [
    { provide: NG_VALUE_ACCESSOR, useExisting: forwardRef(() => MoneyInputDirective), multi: true },
  ],
})
export class MoneyInputDirective implements ControlValueAccessor {
  private readonly input = inject<ElementRef<HTMLInputElement>>(ElementRef).nativeElement;

  private onChange: (value: number | null) => void = () => undefined;
  protected onTouched: () => void = () => undefined;

  writeValue(value: number | null): void {
    this.input.value = value === null || value === undefined ? '' : formatter.format(value);
  }

  registerOnChange(fn: (value: number | null) => void): void {
    this.onChange = fn;
  }

  registerOnTouched(fn: () => void): void {
    this.onTouched = fn;
  }

  setDisabledState(disabled: boolean): void {
    this.input.disabled = disabled;
  }

  protected onInput(): void {
    const raw = this.input.value;
    const digits = raw.replace(/\D/g, '').replace(/^0+/, '');
    if (!digits) {
      this.input.value = '';
      this.onChange(null);
      return;
    }

    const cents = Math.min(Number(digits), MAX_CENTS);
    const value = cents / 100;
    this.input.value = formatter.format(value);
    this.onChange(value);
  }
}
