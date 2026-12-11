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
    expect(await screen.findByRole('heading', { level: 1, name: 'Pitch' })).toBeInTheDocument();
    expect(await screen.findByTestId('question')).toHaveTextContent('Tell me about yourself');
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
});
