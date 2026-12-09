import { Pipe, PipeTransform } from '@angular/core';
import { formatBrl } from '../utils/money';

/**
 * {{ 1234.5 | brl }} → "R$ 1.234,50"
 * O CurrencyPipe do Angular faria o mesmo com LOCALE_ID pt-BR; este pipe deixa a intenção explícita.
 * Pipes são "pure" por padrão: só recalculam quando o valor de entrada muda.
 */
@Pipe({ name: 'brl' })
export class BrlPipe implements PipeTransform {
  transform(value: number | null | undefined): string {
    return value === null || value === undefined ? '—' : formatBrl(value);
  }
}
