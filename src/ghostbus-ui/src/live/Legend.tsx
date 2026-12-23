import { useState } from 'react';
import { ghostLook, statusLooks } from '../shared/statuses';
import { Shape } from './Shape';

const { onTime, early, late, veryLate, offRoute, notMatched } = statusLooks;

export function Legend() {
  const [isOpen] = useState(() => matchMedia('(width >= 700px)').matches); // On a phone it would hide the map.
  return (
    <details className="legend" open={isOpen}>
      <summary>Key</summary>
      <ul aria-label="What the shapes mean">
        {[onTime, early, late, veryLate, ghostLook, offRoute, notMatched].map((look) => (
          <li key={look.label}>
            <Shape look={look} />
            {look.label}
          </li>
        ))}
      </ul>
    </details>
  );
}
