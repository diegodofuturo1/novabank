const brl = new Intl.NumberFormat('pt-BR', { style: 'currency', currency: 'BRL' });

/** 1234.5 → "R$ 1.234,50". Um único Intl.NumberFormat reaproveitado (criar um a cada chamada é caro). */
export function formatBrl(value: number): string {
  return brl.format(value);
}
