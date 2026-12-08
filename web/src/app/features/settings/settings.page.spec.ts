import { render } from '../../testing/setup';
import { SettingsPage } from './settings.page';

describe('SettingsPage', () => {
  it('saves the profile with how often you train and shows the disclaimer', async () => {
    const { el, find, http, settle } = render(SettingsPage);
    await settle();
    http.expectOne('/api/profile').flush(null, { status: 404, statusText: 'Not found' });
    await settle();
    expect(el.textContent).toContain('General sports-nutrition starting points, not medical advice.');
    for (const [name, value] of [['birthDate', '2001-12-02'], ['heightCm', '180'], ['weightKg', '80']]) {
      const input = el.querySelector<HTMLInputElement>(`[name=${name}]`)!;
      input.value = value;
      input.dispatchEvent(new Event('input'));
    }
    find('button', '5 days or more').click();
    await settle();
    find('button', 'Save profile').click();
    const req = http.expectOne({ method: 'PUT', url: '/api/profile' });
    expect(req.request.body).toMatchObject({ heightCm: 180, birthDate: '2001-12-02', gymFrequency: 'FiveOrMore' });
  });

  it('shows the saved profile', async () => {
    const { el, http, settle } = render(SettingsPage);
    await settle();
    http.expectOne('/api/profile').flush({
      sex: 'Female', birthDate: '1995-03-01', heightCm: 168, activity: 'Light', goal: 'Cut', gymFrequency: 'LessThan3', latestWeightKg: 61.5,
    });
    await settle();
    await settle();
    expect(el.querySelector<HTMLInputElement>('[name=heightCm]')!.value).toBe('168');
    expect(el.querySelector('[aria-pressed=true]')!.textContent).toContain('Female');
  });
});
