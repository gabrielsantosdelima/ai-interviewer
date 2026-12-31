import { screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { FixtureApiClient } from './api/FixtureApiClient';
import { fixtureSession } from './api/fixtures';
import { renderApp } from './test/renderApp';

describe('App shell', () => {
  it('has a skip link first, the product name and the three sections in the navigation', async () => {
    renderApp(new FixtureApiClient(), '/history');
    const links = screen.getAllByRole('link');
    expect(links[0]).toHaveTextContent('Skip to content');
    expect(links[0]).toHaveAttribute('href', '#main');
    expect(screen.getByRole('link', { name: 'ai-interviewer' })).toBeInTheDocument();
    const nav = screen.getByRole('navigation', { name: 'Main' });
    expect(nav).toHaveTextContent('SetupAttemptHistory');
    expect(screen.getByRole('link', { name: 'History' })).toHaveAttribute('aria-current', 'page');
    expect(screen.getByRole('main')).toHaveAttribute('id', 'main');
    expect(await screen.findByRole('heading', { level: 1, name: 'Interview practice history' })).toBeInTheDocument();
  });

  it('starts an attempt from the home screen and opens its pitch room', async () => {
    const client = new FixtureApiClient();
    renderApp(client, '/');
    await userEvent.type(await screen.findByLabelText('Label'), 'Payments JD');
    await userEvent.click(screen.getByRole('button', { name: 'Start an attempt' }));
    // The heading is mounted again when the question replaces the loading state: wait for the question first.
    expect(await screen.findByTestId('question')).toHaveTextContent('Tell me about yourself');
    expect(screen.getByRole('heading', { level: 1, name: 'Pitch' })).toBeInTheDocument();
    expect(client.state.current?.session.label).toBe('Payments JD');
  });

  it('shows an unfinished attempt with Resume and Abandon', async () => {
    const client = new FixtureApiClient();
    client.state.current = fixtureSession();
    renderApp(client, '/');

    expect(await screen.findByRole('link', { name: 'Resume the attempt' })).toHaveAttribute(
      'href',
      '/sessions/20261210-1000-e5/pitch',
    );
    await userEvent.click(screen.getByRole('button', { name: 'Abandon it' }));
    await userEvent.click(screen.getByRole('button', { name: 'Abandon the attempt' }));
    expect(await screen.findByRole('button', { name: 'Start an attempt' })).toBeInTheDocument();
    expect(client.state.current).toBeNull();
  });

  it('opens Setup instead of the attempt while the workspace is not ready', async () => {
    renderApp(new FixtureApiClient('new-workspace'), '/');
    expect(await screen.findByRole('heading', { level: 1, name: 'Interview practice setup' })).toBeInTheDocument();
    expect(await screen.findByText(/an attempt needs every check ready/)).toBeInTheDocument();
    expect(screen.queryByRole('link', { name: 'Go to the attempt' })).not.toBeInTheDocument();
  });

  it('opens Setup when only the interviewer is missing, and lets the attempt start after Check again', async () => {
    const client = new FixtureApiClient();
    const claude = { id: 'judgment-claude', ok: false, message: 'claude (Claude Code) not found', fix: 'install Claude Code' };
    client.state.doctor = [...client.state.doctor, claude];
    renderApp(client, '/');

    expect(await screen.findByText('claude (Claude Code) not found')).toBeInTheDocument();
    client.state.doctor = client.state.doctor.map((item) => ({ ...item, ok: true }));
    await userEvent.click(screen.getByRole('button', { name: 'Check again' }));
    await userEvent.click((await screen.findAllByRole('link', { name: 'Go to the attempt' }))[0]!);
    expect(await screen.findByRole('button', { name: 'Start an attempt' })).toBeInTheDocument();
  });

  it('keeps an unfinished attempt reachable when a check fails', async () => {
    const client = new FixtureApiClient();
    client.state.current = fixtureSession();
    client.state.doctor = [{ id: 'judgment-claude', ok: false, message: 'claude not found', fix: null }];
    renderApp(client, '/');
    expect(await screen.findByRole('link', { name: 'Resume the attempt' })).toBeInTheDocument();
    expect(await screen.findByText(/A setup check is failing/)).toBeInTheDocument();
  });

  it('switches the theme and remembers it', async () => {
    renderApp(new FixtureApiClient(), '/history');
    await userEvent.click(screen.getByRole('button', { name: 'Switch to dark mode' }));
    expect(document.documentElement.dataset.theme).toBe('dark');
    expect(localStorage.getItem('theme')).toBe('dark');
    await userEvent.click(screen.getByRole('button', { name: 'Switch to light mode' }));
    expect(document.documentElement.dataset.theme).toBe('light');
    delete document.documentElement.dataset.theme;
    localStorage.clear();
  });
});
