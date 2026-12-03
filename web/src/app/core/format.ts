import { Macros, Unit } from './api/api';

const number = (n: number) => String(Math.round(n * 10) / 10);

export function formatQuantity(quantity: number, unit: Unit): string {
  if (unit === 'Pcs') return `${number(quantity)} ${quantity === 1 ? 'pc' : 'pcs'}`;
  const [small, large] = unit === 'G' ? ['g', 'kg'] : ['ml', 'l'];
  return quantity >= 1000 ? `${String(Math.round(quantity / 10) / 100)} ${large}` : `${number(quantity)} ${small}`;
}

export function formatMacros(m: Macros): string {
  const values = `${Math.round(m.kcal)} kcal · ${Math.round(m.proteinG)} g protein`;
  return m.incomplete ? `At least ${values}` : `About ${values}`;
}

export function formatDaysLeft(days: number): string {
  const count = (n: number, word: string) => `${n} ${word}${n === 1 ? '' : 's'}`;
  if (days < 0) return `${count(-days, 'day')} over`;
  if (days === 0) return 'Today';
  if (days < 60) return count(days, 'day');
  return days < 365 ? count(Math.floor(days / 30), 'month') : count(Math.floor(days / 365), 'year');
}
