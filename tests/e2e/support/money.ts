const formatter = new Intl.NumberFormat('pt-BR', { style: 'currency', currency: 'BRL' });

/** Igual ao pipe brl do front: 1234.5 → "R$ 1.234,50" (com espaço não separável depois do R$). */
export function brl(value: number): string {
  return formatter.format(value);
}

/**
 * Casa o valor em qualquer texto, com espaço comum ou não separável depois do "R$": o front formata com
 * Intl (U+00A0) e a Notifications API monta a mensagem no servidor (espaço comum).
 */
export function brlPattern(value: number): RegExp {
  const digits = brl(value)
    .replace(/^R\$\s*/, '')
    .replace(/\./g, '\\.');
  return new RegExp(`R\\$\\s${digits}`);
}

/** "R$ 1.234,50" → 1234.5 */
export function parseBrl(text: string): number {
  const digits = text.replace(/[^\d,-]/g, '').replace(',', '.');
  return Number(digits);
}

/** O campo de dinheiro recebe só dígitos, que entram pela direita: 12.34 → "1234". */
export function moneyDigits(value: number): string {
  return String(Math.round(value * 100));
}

/**
 * Valor com centavos aleatórios: identifica o lançamento DESTE teste no extrato e na notificação, mesmo com
 * os lançamentos de execuções anteriores (o banco local não é zerado entre execuções).
 */
export function uniqueAmount(min: number, max: number): number {
  // Tudo em centavos inteiros: 5000.01 * 100 = 500001.00000000006 em ponto flutuante
  const minCents = Math.round(min * 100);
  const maxCents = Math.round(max * 100);
  return (minCents + Math.floor(Math.random() * (maxCents - minCents))) / 100;
}

/** Soma em centavos (0.1 + 0.2 = 0.30000000000000004 em ponto flutuante). */
export function addMoney(a: number, b: number): number {
  return (Math.round(a * 100) + Math.round(b * 100)) / 100;
}
