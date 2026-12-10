import { Pipe, PipeTransform } from '@angular/core';
import { formatCpf, onlyDigits } from '../utils/cpf';

/**
 * {{ '52998224725' | cpf }}           → "529.982.247-25"
 * {{ '52998224725' | cpf: 'masked' }} → "***.982.247-**"  (LGPD: exibir só o miolo)
 * Valor que não tem os 11 dígitos passa sem alteração. Isso inclui o que já veio mascarado do backend
 * ("***.982.247-**" tem só 6): um `if (value.includes('*'))` aqui seria código morto, e o teste de mutação
 * mostrou isso (o mutante que o apagava sobrevivia).
 */
@Pipe({ name: 'cpf' })
export class CpfPipe implements PipeTransform {
  // Stryker disable next-line StringLiteral: equivalente, qualquer modo diferente de 'masked' formata inteiro
  transform(value: string | null | undefined, mode: 'full' | 'masked' = 'full'): string {
    if (!value) return '';

    const digits = onlyDigits(value);
    if (digits.length !== 11) return value;
    return mode === 'masked'
      ? `***.${digits.slice(3, 6)}.${digits.slice(6, 9)}-**`
      : formatCpf(digits);
  }
}
