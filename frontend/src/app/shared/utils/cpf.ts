/** Regras de CPF espelhando o value object Cpf do backend (mesmo algoritmo módulo 11). */

export function onlyDigits(value: string | null | undefined): string {
  // Mutante equivalente: qualquer texto sem dígito no lugar do '' vira '' depois do replace
  // Stryker disable next-line StringLiteral
  return (value ?? '').replace(/\D/g, '');
}

export function isValidCpf(value: string | null | undefined): boolean {
  const cpf = onlyDigits(value);
  // Mutante equivalente: com o tamanho já travado em 11, tirar o ^ ou o $ da regex não muda o resultado.
  // Nenhum teste consegue distinguir; por isso a mutação de regex fica desligada só nesta linha.
  // Stryker disable next-line Regex
  if (cpf.length !== 11 || /^(\d)\1{10}$/.test(cpf)) return false;

  const digits = [...cpf].map(Number);
  const checkDigit = (length: number): number => {
    const sum = digits
      .slice(0, length)
      .reduce((acc, digit, i) => acc + digit * (length + 1 - i), 0);
    const rest = (sum * 10) % 11;
    return rest === 10 ? 0 : rest;
  };

  return checkDigit(9) === digits[9] && checkDigit(10) === digits[10];
}

/** Formata progressivamente enquanto o usuário digita: 5299822 → 529.982.2 */
export function formatCpf(value: string | null | undefined): string {
  const d = onlyDigits(value).slice(0, 11);
  if (d.length <= 3) return d;
  if (d.length <= 6) return `${d.slice(0, 3)}.${d.slice(3)}`;
  if (d.length <= 9) return `${d.slice(0, 3)}.${d.slice(3, 6)}.${d.slice(6)}`;
  return `${d.slice(0, 3)}.${d.slice(3, 6)}.${d.slice(6, 9)}-${d.slice(9)}`;
}
