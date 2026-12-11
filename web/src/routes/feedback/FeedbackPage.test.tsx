import { screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { FixtureApiClient, type FixtureScenario } from '../../api/FixtureApiClient';
import { renderApp } from '../../test/renderApp';

const id = '20261210-1000-e5';
const route = `/sessions/${id}/feedback`;

function setup(scenario: FixtureScenario) {
  const client = new FixtureApiClient(scenario);
  client.state.jobStepMs = 1;
  return client;
}

afterEach(() => {
  vi.restoreAllMocks();
});

describe('Feedback', () => {
  it('shows exactly the numbers of the API, never recomputed', async () => {
    const client = setup('feedback');
    // Values no formula of the UI could produce from the weights: the screen must print them as sent.
    client.state.current!.session.scores = { pitch: 65, interview: 64, combined: 71 };
    client.state.history.entries.at(-1)!.overallDelta = 4;
    renderApp(client, route);

    expect(await screen.findByTestId('overall-score')).toHaveTextContent('71');
    expect(screen.getByTestId('interview-score')).toHaveTextContent('64');
    expect(screen.getByTestId('pitch-score')).toHaveTextContent('65');
    expect(screen.getByText(/Pitch 20% and interview 80%, \+4 vs last/)).toBeInTheDocument();
    expect(screen.getByText(/Weight 80%, −2 vs last/)).toBeInTheDocument();
    expect(screen.getByTestId('duration')).toHaveTextContent('25:00 of 30:00 target');
    const criteria = screen.getByRole('table', { name: 'Interview criteria' });
    expect(within(criteria).getByRole('row', { name: /Technical correctness/ })).toHaveTextContent('257/1017.5');
  });

  it('lists the top 5 fixes, the traps, the possible inconsistencies, the plan, each question and the alerts', async () => {
    renderApp(setup('feedback'), route);
    const fixes = (await screen.findByRole('heading', { name: 'Top 5 fixes' })).closest('section')!;
    expect(within(fixes).getAllByRole('listitem')).toHaveLength(5);
    expect(fixes).toHaveTextContent('Fix: Say at-least-once from the outbox');
    expect(fixes).toHaveTextContent('Yes, the outbox guarantees exactly-once');

    const traps = screen.getByRole('heading', { name: 'Trap questions' }).closest('section')!;
    expect(traps).toHaveTextContent('Is it true that the outbox pattern gives exactly-once delivery');
    expect(traps).toHaveTextContent('Better answer: No: the outbox gives at-least-once delivery');

    const incons = screen.getByRole('heading', { name: 'Possible inconsistencies with the CV and pitch' }).closest('section')!;
    expect(incons).toHaveTextContent('possibly inconsistent');
    expect(incons).toHaveTextContent('six years on dotnet services for logistics and payments');
    expect(incons).toHaveTextContent('Built the refund flow on Azure Service Bus with idempotent handlers.');
    expect(incons).toHaveTextContent('Which company was the refund flow built at');

    const plan = screen.getByRole('table', { name: 'Topic plan of the interviewer' });
    expect(within(plan).getByRole('row', { name: /Running .NET on Kubernetes/ })).toHaveTextContent('No');

    const questions = screen.getByRole('heading', { name: 'Question by question' }).closest('section')!;
    expect(within(questions).getAllByRole('heading', { level: 3 })).toHaveLength(5);
    expect(questions).toHaveTextContent('Trap, Outbox pattern and delivery guarantees, difficulty 3, score 3/10');

    expect(screen.getByTestId('alerts')).toHaveTextContent('5 questions were asked, below the minimum of 20');
  });

  it('shows the report path and the raw report on demand', async () => {
    renderApp(setup('feedback'), route);
    expect(await screen.findByText(`me/sessions/${id}/report.md`)).toBeInTheDocument();
    const toggle = screen.getByRole('button', { name: 'View raw report' });
    expect(toggle).toHaveAttribute('aria-expanded', 'false');
    await userEvent.click(toggle);
    expect(screen.getByText(/## Fix first/)).toBeInTheDocument();
  });

  it('does not start the evaluation on a plain visit; the button starts it and shows the progress', async () => {
    const client = setup('interview-ended');
    const evaluate = vi.spyOn(client, 'evaluate');
    renderApp(client, route);
    const start = await screen.findByRole('button', { name: 'Evaluate the interview' });
    expect(evaluate).not.toHaveBeenCalled();
    await userEvent.click(start);
    expect(evaluate).toHaveBeenCalledWith(id, 'interview');
    expect(await screen.findByTestId('overall-score', {}, { timeout: 3000 })).toHaveTextContent('64');
  });

  it('offers Retry evaluation when the evaluation does not converge', async () => {
    const client = setup('interview-ended');
    client.state.evaluateOutcome = 'not-converging';
    renderApp(client, route);
    await userEvent.click(await screen.findByRole('button', { name: 'Evaluate the interview' }));
    expect(await screen.findByText(/did not pass the Core's checks after 2 corrections/)).toBeInTheDocument();
    expect(screen.getByText(/quote not found in the answer of q2/)).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Retry evaluation' })).toBeInTheDocument();
  });
});
