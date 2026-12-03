import { formatDaysLeft, formatQuantity } from './format';

describe('format', () => {
  it.each([
    [534, 'G', '534 g'],
    [1500, 'G', '1.5 kg'],
    [2000, 'Ml', '2 l'],
    [1, 'Pcs', '1 pc'],
    [10, 'Pcs', '10 pcs'],
  ] as const)('shows %s %s as %s', (quantity, unit, text) => expect(formatQuantity(quantity, unit)).toBe(text));

  it.each([
    [-2, '2 days over'],
    [-1, '1 day over'],
    [0, 'Today'],
    [1, '1 day'],
    [12, '12 days'],
    [120, '4 months'],
    [730, '2 years'],
  ])('shows %s days left as %s', (days, text) => expect(formatDaysLeft(days)).toBe(text));
});
