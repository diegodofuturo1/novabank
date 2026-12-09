import { FormGroup } from '@angular/forms';
import { ApiError } from '../../core/api/api-error';

/**
 * Leva os erros de validação do backend (ProblemDetails.errors, chaves em camelCase)
 * para os campos do formulário, como { server: 'mensagem' }. O <app-field-error> exibe.
 * Retorna true se algum erro foi associado a um campo.
 */
export function applyServerErrors(form: FormGroup, error: ApiError): boolean {
  let applied = false;
  for (const [field, messages] of Object.entries(error.fieldErrors)) {
    const control = form.get(field);
    if (control && messages.length > 0) {
      control.setErrors({ ...control.errors, server: messages[0] });
      control.markAsTouched();
      applied = true;
    }
  }
  return applied;
}
