import { NavLink } from 'react-router';
import { isRecorded } from './recorded';

type Props = { title: string; subtitle?: string | undefined };

/** The city as a destination blind, with the places to go. */
export function PageHeader({ title, subtitle }: Props) {
  return (
    <header className="blind">
      <h1>{title}</h1>
      {subtitle && <p>{subtitle}</p>}
      <nav aria-label="Pages">
        <NavLink to="/" end>
          {isRecorded ? 'Replay' : 'Now'}
        </NavLink>
        {!isRecorded && <NavLink to="/replay">Replay</NavLink>}
        <NavLink to="/routes">Routes</NavLink>
      </nav>
    </header>
  );
}
