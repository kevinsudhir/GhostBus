import { ghostLook } from '../shared/statuses';

/** The same shape as on the map. The words next to it say what it means. */
export function Shape({ look }: { look: typeof ghostLook }) {
  const isHollow = look === ghostLook;
  return (
    <svg className="shape" viewBox="-11 -11 22 22" aria-hidden="true">
      <path
        d={look.path}
        fill={isHollow ? 'none' : look.colour}
        stroke={isHollow ? look.colour : 'none'}
        strokeWidth={2.5}
        opacity={isHollow ? 0.7 : 1}
      />
    </svg>
  );
}
