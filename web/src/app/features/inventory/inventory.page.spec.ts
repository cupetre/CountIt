import { item } from '../../testing/samples';
import { render } from '../../testing/setup';
import { InventoryPage } from './inventory.page';
import { FridgeCheckPage } from './fridge-check.page';

describe('InventoryPage', () => {
  it('ate it then confirm posts consume with full remaining quantity', async () => {
    const { find, http, settle } = render(InventoryPage);
    http.expectOne('/api/inventory').flush([item()]);
    await settle();

    find('button', 'Ate it').click();
    await settle();
    find('button', 'Ate 534 g').click();

    const req = http.expectOne('/api/inventory/i1/consume');
    expect(req.request.body).toEqual({ quantity: 534, kind: 'Eaten' });
  });

  it('eating can be undone from the message that follows', async () => {
    const { find, http, settle } = render(InventoryPage);
    http.expectOne('/api/inventory').flush([item()]);
    await settle();
    find('button', 'Ate it').click();
    await settle();
    find('button', 'Ate 534 g').click();
    http.expectOne('/api/inventory/i1/consume').flush({ quantityLeft: 0, status: 'Finished', eventId: 'e1' });
    await settle();
    http.expectOne('/api/inventory').flush([]);
    await settle();

    const undo = [...document.querySelectorAll('button')].find((b) => b.textContent?.includes('Undo'))!;
    undo.click();
    http.expectOne({ method: 'DELETE', url: '/api/inventory/eaten/e1' }).flush(null);
    await settle();
    http.expectOne('/api/inventory');
  });

  it.each([
    [1, 'urgent'],
    [3, 'soon'],
    [4, 'fine'],
  ])('badge with %s days left is %s', async (daysLeft, level) => {
    const { el, http, settle } = render(InventoryPage);
    http.expectOne('/api/inventory').flush([item({ daysLeft })]);
    await settle();
    expect(el.querySelector('.days')!.classList).toContain(level);
  });

  it('shows only the chosen place', async () => {
    const { el, find, http, settle } = render(InventoryPage);
    http.expectOne('/api/inventory').flush([item(), item({ id: 'i2', name: 'Rice', location: 'Pantry' })]);
    await settle();
    find('button', 'Pantry').click();
    await settle();
    expect(el.textContent).toContain('Rice');
    expect(el.textContent).not.toContain('Chicken');
  });
});

describe('FridgeCheckPage', () => {
  it.each([
    ['Gone', 0],
    ['Half left', 267],
  ])('fridge check "%s" patches quantityLeft %s', async (button, quantityLeft) => {
    const { find, http, settle } = render(FridgeCheckPage);
    http.expectOne('/api/inventory').flush([item()]);
    await settle();
    find('button', button).click();
    const req = http.expectOne({ method: 'PATCH', url: '/api/inventory/i1' });
    expect(req.request.body).toEqual({ quantityLeft });
  });

  it('starts with the oldest purchase', async () => {
    const { el, http, settle } = render(FridgeCheckPage);
    http.expectOne('/api/inventory').flush([item(), item({ id: 'i2', name: 'Old rice', purchasedOn: '2026-11-01' })]);
    await settle();
    expect(el.textContent).toContain('Old rice');
  });
});
