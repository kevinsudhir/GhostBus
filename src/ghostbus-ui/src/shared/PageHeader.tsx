import { NavLink } from 'react-router';

type Props = { title: string; subtitle?: string | undefined };

/** The city as a destination blind, with the three places to go. */
export function PageHeader({ title, subtitle }: Props) {
  return (
    <header className="blind">
      <h1>{title}</h1>
      {subtitle && <p>{subtitle}</p>}
      <nav aria-label="Pages">
        <NavLink to="/" end>
          Now
        </NavLink>
        <NavLink to="/replay">Replay</NavLink>
        <NavLink to="/routes">Routes</NavLink>
      </nav>
    </header>
  );
}
