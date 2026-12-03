import { TestBed } from '@angular/core/testing';
import { Router } from '@angular/router';
import { render } from '../../testing/setup';
import { ScanPage } from './scan.page';

async function upload(status: number, body: object) {
  const page = render(ScanPage);
  page.http.expectOne('/api/receipts').flush([]);
  const navigate = vi.spyOn(TestBed.inject(Router), 'navigate').mockResolvedValue(true);
  const input = page.el.querySelector<HTMLInputElement>('input[type=file]')!;
  Object.defineProperty(input, 'files', { value: [new File(['x'], 'r.jpg', { type: 'image/jpeg' })] });
  input.dispatchEvent(new Event('change'));
  await page.settle();
  page.http.expectOne({ method: 'POST', url: '/api/receipts' }).flush(body, { status, statusText: 'x' });
  await page.settle();
  return { ...page, navigate };
}

describe('ScanPage', () => {
  it('opens the new receipt after upload', async () => {
    const { navigate } = await upload(202, { id: 'new' });
    expect(navigate).toHaveBeenCalledWith(['/receipts', 'new'], {});
  });

  it('409 on upload navigates to existing receipt', async () => {
    const { navigate } = await upload(409, { existingId: 'old' });
    expect(navigate).toHaveBeenCalledWith(['/receipts', 'old'], { queryParams: { seen: true } });
  });

  it('shows why an upload was refused', async () => {
    const { el } = await upload(415, { detail: 'Upload a photo or a PDF.' });
    expect(el.textContent).toContain('Upload a photo or a PDF.');
  });
});
