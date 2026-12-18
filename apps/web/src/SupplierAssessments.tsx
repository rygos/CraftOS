import { BadgePercent, ClipboardCheck, FilePenLine, Plus } from 'lucide-react';
import { EmptyState, Panel, Tag } from './design';
import { date } from './sales';
import { criteria, discount, evidenceTime, score, type Agreement, type Editor, type Profile, type Review,
  type SupplierIndex } from './suppliers';

type Props = {
  profile: Profile; index: SupplierIndex; busy: boolean; edit: (editor: Editor) => void;
};

function Rating({ review }: { review: Review }) {
  return <>
    <div className="supplier-highlight">
      <strong>{score(review)}</strong><span>von 5 Punkten</span>
      <time dateTime={review.ratedOn}>{date(review.ratedOn)}</time>
    </div>
    <dl className="supplier-scores">{criteria.map(([key, label]) => <div key={key}>
      <dt>{label}</dt>
      <dd>
        <span className="supplier-meter" aria-hidden="true">
          {[1, 2, 3, 4, 5].map(i => <span key={i} data-filled={i <= review[key]} />)}
        </span>
        {review[key]}<span className="sr-only"> von 5 Punkten</span>
      </dd>
    </div>)}</dl>
    <p>{review.note}</p>
  </>;
}

export function ReviewPanel({ profile, index, busy, edit }: Props) {
  const active = profile.versions[0].details.active;
  return <Panel titleId="supplier-score" title="Bewertung" icon={ClipboardCheck}
    actions={active && index.rights.rate && <button className="craft-action" disabled={busy}
      onClick={() => edit({ kind: 'rate' })}><Plus size={16} aria-hidden="true" />Bewerten</button>}>
    {profile.rating ? <Rating review={profile.rating} /> : <EmptyState icon={ClipboardCheck}>
      Bis zum {date(profile.on)} liegt keine Bewertung vor.</EmptyState>}
    {!!profile.reviews.length && <details className="supplier-history">
      <summary>Alle Bewertungen ({profile.reviews.length})</summary>
      <ol>{profile.reviews.map(review => <li key={review.revision}>
        <strong>{date(review.ratedOn)} · {score(review)} von 5</strong>
        <p>{criteria.map(([key, label]) => label + ' ' + review[key]).join(' · ')}</p>
        <p>{review.note}</p>
        <small>Nr. {review.revision} · erfasst am {evidenceTime(review.recordedAt)}</small>
      </li>)}</ol>
    </details>}
  </Panel>;
}

function contractState(row: Agreement, on: string, active: boolean) {
  if (row.withdrawn) return 'Aufgehoben';
  if (!active) return 'Gesperrt';
  if (row.validThrough < on) return 'Abgelaufen';
  if (row.validFrom > on) return 'Künftig';
  return 'Gültig';
}

function LatestTerms({ row }: { row: Agreement }) {
  return <>
    <div className="supplier-highlight"><strong>{discount(row)}</strong><span>Rabatt</span>
      <Tag tone="success">Gültig</Tag></div>
    <dl className="supplier-contract">
      <div><dt>Vertrag</dt><dd>{row.reference} · Fassung {row.revision}</dd></div>
      <div><dt>Laufzeit</dt><dd>{date(row.validFrom)} bis {date(row.validThrough)}</dd></div>
      <div><dt>Konditionen</dt><dd>{row.terms}</dd></div>
    </dl>
  </>;
}

export function AgreementPanel({ profile, index, busy, edit }: Props) {
  if (!profile.agreements || !index.rights.readAgreements) return null;
  const { effective, history } = profile.agreements;
  const active = !!profile.versions[0].details.active;
  const current = new Map<string, number>();
  for (const row of history) current.set(row.reference, Math.max(current.get(row.reference) ?? 0, row.revision));
  function actions(row: Agreement) {
    return index.rights.editAgreements && <div className="org-actions">
      {active && <button className="craft-action" disabled={busy}
        onClick={() => edit({ kind: 'agreement', current: row })}><FilePenLine size={16} aria-hidden="true" />
        {row.withdrawn ? 'Neu vereinbaren' : 'Vertrag ändern'}</button>}
      {!row.withdrawn && <button className="craft-action" disabled={busy}
        onClick={() => edit({ kind: 'withdraw', current: row })}>Aufheben</button>}
    </div>;
  }
  return <Panel titleId="supplier-terms" title="Rahmenvertrag" icon={BadgePercent}
    actions={active && index.rights.editAgreements && <button className="craft-action" disabled={busy}
      onClick={() => edit({ kind: 'agreement' })}><Plus size={16} aria-hidden="true" />Neuer Vertrag</button>}>
    {effective ? <><LatestTerms row={effective} />{actions(effective)}</> : <EmptyState icon={BadgePercent}>
      {active ? 'Am ' + date(profile.on) + ' gilt kein Rahmenvertrag.' : 'Für gesperrte Lieferanten gelten keine Rabatte.'}
    </EmptyState>}
    {!!history.length && <details className="supplier-history">
      <summary>Alle Vertragsfassungen ({history.length})</summary>
      <ol>{history.map(row => {
        const latest = current.get(row.reference) === row.revision;
        return <li key={row.reference + ':' + row.revision}>
          <div className="org-actions"><strong>{row.reference} · Fassung {row.revision}</strong>
            <Tag>{latest ? contractState(row, profile.on, active) : 'Ersetzt'}</Tag></div>
          <p>{date(row.validFrom)} bis {date(row.validThrough)} · {discount(row)} Rabatt</p>
          <p>{row.terms}</p><small>{row.reason} · {evidenceTime(row.recordedAt)}</small>
          {latest && row.reference !== effective?.reference && actions(row)}
        </li>;
      })}</ol>
    </details>}
  </Panel>;
}
