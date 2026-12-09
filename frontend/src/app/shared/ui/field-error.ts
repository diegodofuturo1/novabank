import { Component, computed, input } from '@angular/core';
import { toObservable, toSignal } from '@angular/core/rxjs-interop';
import { AbstractControl } from '@angular/forms';
import { startWith, switchMap } from 'rxjs';

const DEFAULT_MESSAGES: Record<string, string> = {
  required: 'Campo obrigatório.',
  blank: 'Campo obrigatório.',
  cpf: 'CPF inválido.',
  maxlength: 'Texto muito longo.',
  minlength: 'Texto muito curto.',
  moneyMin: 'Informe um valor maior que zero.',
  moneyMax: 'Valor acima do limite permitido.',
  moneyScale: 'Use no máximo 2 casas decimais.',
};

/**
 * Exibe a primeira mensagem de erro do controle, depois que o usuário interagiu com ele.
 *   <app-field-error id="cpf-error" [control]="form.controls.cpf" />
 *
 * Com OnPush (padrão no Angular 22) o componente só é verificado quando um signal que ele lê muda.
 * O estado do FormControl não é signal, então convertemos o stream `control.events` em signal.
 * Erros vindos do servidor chegam como { server: 'mensagem' } (ver setServerErrors).
 */
@Component({
  selector: 'app-field-error',
  template: `
    @if (message(); as message) {
      <span class="field-error" role="alert">{{ message }}</span>
    }
  `,
  styles: `
    .field-error {
      color: var(--color-danger);
      font-size: 0.875rem;
    }
  `,
})
export class FieldError {
  readonly control = input.required<AbstractControl>();
  readonly messages = input<Record<string, string>>({});

  private readonly changes = toSignal(
    toObservable(this.control).pipe(switchMap((control) => control.events.pipe(startWith(null)))),
  );

  protected readonly message = computed(() => {
    this.changes(); // dependência: recalcula a cada evento do controle
    const control = this.control();
    if (!control.errors || !(control.touched || control.dirty)) return null;

    const [key, value] = Object.entries(control.errors)[0];
    if (typeof value === 'string') return value; // { server: 'CPF já cadastrado' }
    return this.messages()[key] ?? DEFAULT_MESSAGES[key] ?? 'Valor inválido.';
  });
}
