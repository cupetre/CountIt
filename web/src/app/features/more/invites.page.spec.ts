import { render } from '../../testing/setup';
import { InvitesPage } from './invites.page';

describe('InvitesPage', () => {
  it('lists invites, adds one, and takes back one nobody used', async () => {
    const { el, find, http, settle } = render(InvitesPage);
    await settle();
    http.expectOne('/api/invites').flush([
      { email: 'ana@example.com', invitedAt: '2026-12-01T10:00:00Z', joined: true },
      { email: 'bo@example.com', invitedAt: '2026-12-02T10:00:00Z', joined: false },
    ]);
    await settle();
    expect(el.textContent).toContain('Joined');
    expect(el.querySelectorAll('button[aria-label^="Take back"]').length).toBe(1);

    const input = el.querySelector<HTMLInputElement>('[name=email]')!;
    input.value = 'cy@example.com';
    input.dispatchEvent(new Event('input'));
    await settle();
    find('button', 'Invite').click();
    const add = http.expectOne({ method: 'POST', url: '/api/invites' });
    expect(add.request.body).toEqual({ email: 'cy@example.com' });
    add.flush({ email: 'cy@example.com', invitedAt: '2026-12-07T10:00:00Z', joined: false });
    await settle();
    expect(el.textContent).toContain('cy@example.com');

    el.querySelector<HTMLButtonElement>('button[aria-label="Take back the invite for bo@example.com"]')!.click();
    http.expectOne({ method: 'DELETE', url: '/api/invites/bo%40example.com' }).flush(null, { status: 204, statusText: 'No Content' });
    await settle();
    expect(el.textContent).not.toContain('bo@example.com');
  });

  it('explains a refused invite', async () => {
    const { el, find, http, settle } = render(InvitesPage);
    await settle();
    http.expectOne('/api/invites').flush([]);
    await settle();
    expect(el.textContent).toContain('Nobody invited yet.');
    const input = el.querySelector<HTMLInputElement>('[name=email]')!;
    input.value = 'ana@example.com';
    input.dispatchEvent(new Event('input'));
    await settle();
    find('button', 'Invite').click();
    http.expectOne({ method: 'POST', url: '/api/invites' })
      .flush({ detail: 'That email is already invited.' }, { status: 409, statusText: 'Conflict' });
    await settle();
    expect(el.querySelector('[role=alert]')!.textContent).toContain('already invited');
  });
});
