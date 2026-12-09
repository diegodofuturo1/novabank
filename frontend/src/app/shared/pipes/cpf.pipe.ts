import { Pipe, PipeTransform } from '@angular/core';
import { formatCpf, onlyDigits } from '../utils/cpf';

/**
 * {{ '52998224725' | cpf }}           → "529.982.247-25"
 * {{ '52998224725' | cpf: 'masked' }} → "***.982.247-**"  (LGPD: exibir só o miolo)
 * Valor que já veio mascarado do backend ("***.982.247-**") passa sem alteração.
 */
@Pipe({ name: 'cpf' })
export class CpfPipe implements PipeTransform {
  transform(value: string | null | undefined, mode: 'full' | 'masked' = 'full'): string {
    if (!value) return '';
    if (value.includes('*')) return value;

    const digits = onlyDigits(value);
    if (digits.length !== 11) return value;
    return mode === 'masked'
      ? `***.${digits.slice(3, 6)}.${digits.slice(6, 9)}-**`
      : formatCpf(digits);
  }
}
