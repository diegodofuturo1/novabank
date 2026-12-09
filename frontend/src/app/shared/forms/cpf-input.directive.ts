import { Directive, ElementRef, forwardRef, inject } from '@angular/core';
import { ControlValueAccessor, NG_VALUE_ACCESSOR } from '@angular/forms';
import { formatCpf, onlyDigits } from '../utils/cpf';

/**
 * Máscara de CPF como ControlValueAccessor (CVA):
 * - o usuário VÊ "529.982.247-25";
 * - o FormControl GUARDA "52998224725" (só dígitos, pronto para enviar à API).
 *
 * CVA é a "ponte" entre um elemento de tela e o Angular Forms:
 * writeValue (modelo → tela), registerOnChange (tela → modelo), registerOnTouched, setDisabledState.
 */
@Directive({
  selector: 'input[appCpfInput]',
  host: {
    inputmode: 'numeric',
    autocomplete: 'off',
    maxlength: '14',
    '(input)': 'onInput()',
    '(blur)': 'onTouched()',
  },
  providers: [
    { provide: NG_VALUE_ACCESSOR, useExisting: forwardRef(() => CpfInputDirective), multi: true },
  ],
})
export class CpfInputDirective implements ControlValueAccessor {
  private readonly input = inject<ElementRef<HTMLInputElement>>(ElementRef).nativeElement;

  private onChange: (value: string) => void = () => undefined;
  protected onTouched: () => void = () => undefined;

  writeValue(value: string | null): void {
    this.input.value = formatCpf(value);
  }

  registerOnChange(fn: (value: string) => void): void {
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
    this.input.value = formatCpf(raw);
    this.onChange(onlyDigits(raw).slice(0, 11));
  }
}
