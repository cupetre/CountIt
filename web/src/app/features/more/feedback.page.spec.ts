import { TestBed } from '@angular/core/testing';
import { PageHistory } from '../../core/page-history';
import { render } from '../../testing/setup';
import { FeedbackInboxPage } from './feedback-inbox.page';
import { FeedbackPage } from './feedback.page';

describe('FeedbackPage', () => {
  it('sends an idea with the page you came from, then thanks you', async () => {
    const { el, find, http, settle } = render(FeedbackPage);
    const history = TestBed.inject(PageHistory);
    history.visited('/scan');
    history.visited('/more'); // More itself doesn't count
    await settle();

    find('button', 'Idea').click();
    const box = el.querySelector<HTMLTextAreaElement>('[name=text]')!;
    box.value = '  Dark mode please ';
    box.dispatchEvent(new Event('input'));
    await settle();
    find('button', 'Send').click();

    const req = http.expectOne({ method: 'POST', url: '/api/feedback' });
    expect(req.request.body).toEqual({ kind: 'Idea', text: 'Dark mode please', page: '/scan' });
    req.flush(null, { status: 201, statusText: 'Created' });
    await settle();
    expect(el.querySelector('[role=status]')!.textContent).toContain('Thanks');
    expect(box.value).toBe('');
  });

  it('cannot send an empty message', async () => {
    const { find, settle } = render(FeedbackPage);
    await settle();
    expect((find('button', 'Send') as HTMLButtonElement).disabled).toBe(true);
  });
});

describe('FeedbackInboxPage', () => {
  const notes = [
    { id: 'n2', kind: 'Idea', text: 'Dark mode', page: null, from: 'bo@example.com', sentAt: '2026-12-07T10:00:00Z', done: false },
    { id: 'n1', kind: 'Bug', text: 'Scan froze', page: '/scan', from: 'ana@example.com', sentAt: '2026-12-06T10:00:00Z', done: true },
  ];

  it('shows what still needs a look, and marks one handled', async () => {
    const { el, find, http, settle } = render(FeedbackInboxPage);
    await settle();
    http.expectOne('/api/feedback').flush(notes);
    await settle();
    expect(el.textContent).toContain('Dark mode');
    expect(el.textContent).not.toContain('Scan froze');

    find('button', 'Handled').click();
    const req = http.expectOne({ method: 'PATCH', url: '/api/feedback/n2' });
    expect(req.request.body).toEqual({ done: true });
    req.flush(null, { status: 204, statusText: 'No Content' });
    await settle();
    expect(el.textContent).toContain('All caught up.');

    find('button', 'All (2)').click();
    await settle();
    expect(el.textContent).toContain('Scan froze');
    expect(el.textContent).toContain('ana@example.com');
    expect(el.textContent).toContain('on /scan');
  });
});
