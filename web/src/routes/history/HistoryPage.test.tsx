import { screen, within, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { FixtureApiClient } from '../../api/FixtureApiClient';
import { emptyHistory, fixtureHistory } from '../../api/fixtures';
import type { HistoryResponse } from '../../api/types';
import { renderApp } from '../../test/renderApp';

function clientWith(history: HistoryResponse) {
  const client = new FixtureApiClient();
  client.state.history = history;
  return client;
}

describe('History', () => {
  it('renders exactly the scores and changes the API sent, without recomputing them', async () => {
    // Deliberately inconsistent numbers: the UI must print them as given (it never derives one score from another).
    const history = fixtureHistory();
    history.entries[1] = { ...history.entries[1]!, combinedScore: 91, pitchScore: 13, interviewScore: 7, overallDelta: -2, pitchDelta: 0, interviewDelta: 44 };
    renderApp(clientWith(history), '/history');

    const id = history.entries[1]!.id;
    expect(await screen.findByTestId(`overall-${id}`)).toHaveTextContent(/^91−2$/);
    expect(screen.getByTestId(`pitch-${id}`)).toHaveTextContent(/^13±0$/);
    expect(screen.getByTestId(`interview-${id}`)).toHaveTextContent(/^7\+44$/);

    const first = history.entries[0]!;
    expect(screen.getByTestId(`overall-${first.id}`)).toHaveTextContent(/^48$/);
  });

  it('shows "not scored" for a missing score', async () => {
    const history = fixtureHistory();
    history.entries[0] = { ...history.entries[0]!, interviewScore: null, combinedScore: null, interviewDelta: null, overallDelta: null };
    renderApp(clientWith(history), '/history');
    expect(await screen.findByTestId(`interview-${history.entries[0].id}`)).toHaveTextContent('not scored');
  });

  it('lists questions, the weakest criterion and links each attempt to its feedback', async () => {
    renderApp(new FixtureApiClient(), '/history');
    const link = await screen.findByRole('link', { name: 'Payments JD, second run' });
    expect(link).toHaveAttribute('href', '/sessions/20261201-2005-d4/feedback');
    const row = link.closest('tr')!;
    expect(within(row).getByText('precision')).toBeInTheDocument();
    expect(row).toHaveTextContent('26 (minimum 20)');

    await userEvent.click(link);
    await waitFor(() => expect(screen.getByRole('heading', { level: 1, name: 'Interview feedback' })).toBeInTheDocument());
  });

  it('draws the overall trend from the API values only', async () => {
    renderApp(new FixtureApiClient(), '/history');
    const chart = await screen.findByRole('img', { name: /Overall score by attempt/ });
    const values = [...chart.querySelectorAll('text')].map((t) => t.textContent);
    for (const point of fixtureHistory().trends.overall) {
      expect(values).toContain(String(point.value));
    }
    expect(chart.querySelectorAll('circle')).toHaveLength(4);
  });

  it('shows the empty state with "Start an attempt" when there is no attempt', async () => {
    renderApp(clientWith(emptyHistory()), '/history');
    expect(await screen.findByRole('heading', { name: 'No interview attempts yet' })).toBeInTheDocument();
    expect(screen.queryByRole('table')).not.toBeInTheDocument();
    const starts = screen.getAllByRole('link', { name: 'Start an attempt' });
    expect(starts.length).toBeGreaterThan(0);
    for (const start of starts) expect(start).toHaveAttribute('href', '/');
  });
});
