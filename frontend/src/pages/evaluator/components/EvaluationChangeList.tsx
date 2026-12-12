import type {
  ChangedValue,
  VersionChange,
} from '../../../utils/evaluationHistory';

/** Broj i datum kao „3 → 4“, a tekst ceo: raniji precrtan, novi ispod njega. */
function ChangedValueRow({ label, before, after, isText }: ChangedValue) {
  return (
    <div className="evaluation-history__change">
      {label && (
        <span className="evaluation-history__change-label">
          {label.endsWith('?') ? label : `${label}:`}{' '}
        </span>
      )}
      {isText ? (
        <>
          {before && (
            <del className="evaluation-history__earlier">{before}</del>
          )}
          {after && <span>{after}</span>}
        </>
      ) : (
        `${before} → ${after}`
      )}
    </div>
  );
}

/** Šta je tačno izmenjeno u jednoj verziji, po stavkama ocene. */
export function EvaluationChangeList({
  changes,
}: {
  changes: VersionChange[];
}) {
  return (
    <ul className="evaluation-history__changes">
      {changes.map(({ item, values }) => (
        <li key={item}>
          <strong>{item}</strong>
          {values.map((value, index) => (
            <ChangedValueRow key={index} {...value} />
          ))}
        </li>
      ))}
    </ul>
  );
}
