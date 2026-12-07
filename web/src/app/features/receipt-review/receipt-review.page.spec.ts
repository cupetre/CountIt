import { line, receipt } from '../../testing/samples';
import { render } from '../../testing/setup';
import { ReceiptReviewPage } from './receipt-review.page';

const lines = [line(), line({ id: 'l2', rawText: 'BAR. RIŽ', productName: 'Rice', confirmed: false })];

async function open(data = receipt(lines)) {
  const page = render(ReceiptReviewPage, { id: 'r1' });
  page.http.expectOne('/api/receipts/r1').flush(data);
  await page.settle();
  return page;
}

describe('ReceiptReviewPage', () => {
  it('review shows unconfirmed lines expanded and confirmed collapsed', async () => {
    const { el } = await open();
    const cards = [...el.querySelectorAll('app-receipt-line')];
    expect(cards.map((c) => c.querySelector('form') !== null)).toEqual([false, true]);
  });

  it('add button disabled until all food lines confirmed', async () => {
    const { find, http, settle } = await open();
    const add = () => find('button', 'Add 2 items') as HTMLButtonElement;
    expect(add().disabled).toBe(true);

    find('button', 'Looks right').click();
    http.expectOne({ method: 'PUT', url: '/api/receipts/r1/lines/l2' }).flush(null);
    await settle();
    http.expectOne('/api/receipts/r1').flush(receipt([lines[0], { ...lines[1], confirmed: true }]));
    await settle();
    expect(add().disabled).toBe(false);
  });

  it('one tap confirms every unsure line', async () => {
    const { find, http, settle } = await open(receipt([line({ id: 'a', confirmed: false }), line({ id: 'b', confirmed: false })]));
    find('button', 'Everything looks right').click();
    for (const id of ['a', 'b']) {
      http.expectOne({ method: 'PUT', url: `/api/receipts/r1/lines/${id}` }).flush(null);
      await settle();
    }
    http.expectOne('/api/receipts/r1');
  });

  it('a receipt can be deleted after asking again', async () => {
    const { find, http, settle } = await open();
    find('button', 'Delete receipt').click();
    await settle();
    http.expectNone({ method: 'DELETE', url: '/api/receipts/r1' });
    find('button', 'Yes, delete it').click();
    http.expectOne({ method: 'DELETE', url: '/api/receipts/r1' });
  });

  it('a failed receipt can be tried again', async () => {
    const { find, http } = await open(receipt([], { status: 'ParseFailed', error: 'Busy.' }));
    find('button', 'Try again').click();
    http.expectOne({ method: 'POST', url: '/api/receipts/r1/retry' });
  });
});
