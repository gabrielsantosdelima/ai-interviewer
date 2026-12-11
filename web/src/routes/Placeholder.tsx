import { Link } from 'react-router-dom';
import { Section } from '../components/Section';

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
