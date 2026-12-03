import { InventoryItem, Receipt, ReceiptLine } from '../core/api/api';

export const item = (change: Partial<InventoryItem> = {}): InventoryItem => ({
  id: 'i1', productId: 'p1', name: 'Chicken breast', brand: null, category: 'Poultry', quantityLeft: 534, unit: 'G',
  location: 'Fridge', opened: false, expiresOn: '2026-12-04', daysLeft: 2, expirySource: 'Estimate', status: 'Active',
  purchasedOn: '2026-12-02', nutriScore: 'A', proteinPer100Kcal: 20.9, ...change,
});

export const line = (change: Partial<ReceiptLine> = {}): ReceiptLine => ({
  id: 'l1', rawText: 'PIŠČ. FILE', quantity: 534, unit: 'G', lineTotal: 5.33, isFood: true, category: 'Poultry',
  productId: 'p1', productName: 'Chicken breast', productBrand: null, matchSource: 'Usda', confirmed: true,
  location: 'Fridge', labelExpiry: null, ...change,
});

export const receipt = (lines: ReceiptLine[], change: Partial<Receipt> = {}): Receipt => ({
  id: 'r1', store: 'Lidl', purchasedAt: '2026-12-02T17:04:00Z', total: 9, status: 'NeedsReview', error: null, lines, ...change,
});
