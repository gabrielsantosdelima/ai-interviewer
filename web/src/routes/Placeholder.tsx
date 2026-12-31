import { Link } from 'react-router-dom';
import { Table } from '../components/Table';

export function NotFound() {
  return (
    <Table turn="opening" theirs={<h1>Page not found</h1>}>
      <p>There is nothing at this address.</p>
      <Link to="/" className="link link--block">
        Go to the attempt
      </Link>
    </Table>
  );
}
