import { useState } from 'react';
import { allButProblems, nothingHidden, type Shown, shownLooks } from '../shared/filter';
import { Shape } from './Shape';

type Props = { hidden: ReadonlySet<Shown>; onChange: (hidden: ReadonlySet<Shown>) => void };

/** Says what each shape means, and chooses which ones the map shows. */
export function Legend({ hidden, onChange }: Props) {
  const [isOpen] = useState(() => matchMedia('(width >= 700px)').matches); // On a phone it would hide the map.
  const isFiltered = hidden.size > 0;

  function toggle(kind: Shown) {
    const next = new Set(hidden);
    if (!next.delete(kind)) {
      next.add(kind);
    }
    onChange(next);
  }

  return (
    <details className="legend" open={isOpen}>
      <summary>Key and filters{isFiltered && ` (${hidden.size} hidden)`}</summary>
      <fieldset>
        <legend className="visually-hidden">Show on the map</legend>
        {shownLooks.map(([kind, look]) => (
          <label key={kind}>
            <input type="checkbox" checked={!hidden.has(kind)} onChange={() => toggle(kind)} />
            <Shape look={look} />
            {look.label}
          </label>
        ))}
      </fieldset>
      <button type="button" className="link" onClick={() => onChange(isFiltered ? nothingHidden : allButProblems)}>
        {isFiltered ? 'Show everything' : 'Only late and missing'}
      </button>
    </details>
  );
}
