import { Link, useParams } from 'react-router-dom';
import { Section } from '../components/Section';

/** Routes of later phases (pitch room, interview room, feedback): named, with the way back, and nothing else yet. */
export function RoomPlaceholder({ title }: { title: string }) {
  const { id } = useParams();
  return (
    <Section labelledBy="page-h" head>
      <h1 id="page-h">{title}</h1>
      <p className="lead">
        This screen is not in the web app yet. Continue attempt <code>{id}</code> from Claude Code or the{' '}
        <code>dotnet interviewer</code> CLI.
      </p>
      <Link to="/history" className="link link--block">
        See the history
      </Link>
    </Section>
  );
}

export function NotFound() {
  return (
    <Section labelledBy="page-h" head>
      <h1 id="page-h">Page not found</h1>
      <Link to="/" className="link link--block">
        Go to the attempt
      </Link>
    </Section>
  );
}
