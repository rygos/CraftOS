import { useLayoutEffect, useRef } from 'react';
import { ArrowLeft, ClipboardCheck, History, RefreshCw } from 'lucide-react';
import { countActions, countStatus, difference, type CountAction, type CountFile } from './counts';
import { ActionButton, Panel, Tag } from './design';
import { markings } from './material';
import { RecordTable } from './RecordTable';
import { decimalText } from './stock';
import { evidenceTime } from './suppliers';

type Props = {
  file: CountFile; caption: string; busy: boolean; back: () => void; refresh: () => void;
  choose: (action: CountAction) => void; earlier: () => void; journal: () => void;
};

export function CountDetail({ file, caption, busy, back, refresh, choose, earlier, journal }: Props) {
  const { row, stale, canReview, canRecount } = file;
  const { latest, article, unit } = row;
  const previous = useRef(file);
  const marker = useRef<HTMLParagraphElement>(null);
  useLayoutEffect(() => {
    if (previous.current !== file) marker.current?.focus();
    previous.current = file;
  }, [file]);
  const approve = canReview && !stale;
  return <>
    <div className="record-tools">
      <ActionButton disabled={busy} onClick={back}><ArrowLeft size={16} aria-hidden="true" />Zur Inventur</ActionButton>
      <ActionButton disabled={busy} onClick={refresh}><RefreshCw size={16} aria-hidden="true" />Aktualisieren</ActionButton>
    </div>
    <Panel titleId="count-detail" title={article.name} icon={ClipboardCheck} caption={caption} focusOnOpen>
      <div className="record-tools">
        <strong>{article.number} · {article.variant}{markings(row) && ' · ' + markings(row)}</strong>
        <Tag tone={row.closed ? latest.action === 'reject' ? 'neutral' : 'success' : 'warning'}>{countStatus(row)}</Tag>
      </div>
      <dl className="stock-totals">
        <div><dt>Soll bei Zählung</dt><dd>{decimalText(latest.expected)} {unit}</dd></div>
        <div><dt>Gezählt</dt><dd>{decimalText(latest.counted)} {unit}</dd></div>
        <div><dt>Differenz</dt><dd>{difference(latest.difference)} {unit}</dd></div>
      </dl>
      {stale && <p className="storage-note">{file.currentSequence !== latest.sequence
        ? 'Der Bestand hat sich seit der Zählung geändert. Vor einer Freigabe ist eine Nachzählung nötig.'
        : 'Die Kennzeichenregel hat sich geändert. Lassen Sie diese Zählung verwerfen und scannen Sie den Artikel erneut.'}</p>}
      {!row.closed && file.participated && <p className="crm-muted">
        Sie haben mitgezählt. Eine andere Person muss die Differenz prüfen.</p>}
      {row.closed && !latest.posting && <p className="crm-muted">Abgeschlossen ohne Bestandsänderung.</p>}
      <div className="org-actions">
        {approve && <button className="craft-action primary" type="button" aria-disabled={busy}
          onClick={busy ? undefined : () => choose('approve')}>Differenz freigeben</button>}
        {canRecount && <button className={approve ? 'craft-action' : 'craft-action primary'} type="button"
          aria-disabled={busy} onClick={busy ? undefined : () => choose('recount')}>Nachzählen</button>}
        {canReview && <ActionButton disabled={busy} onClick={() => choose('reject')}>Zählung verwerfen</ActionButton>}
        {latest.posting && <ActionButton disabled={busy} onClick={journal}>
          <History size={16} aria-hidden="true" />Buchung {latest.posting} im Journal</ActionButton>}
      </div>
    </Panel>
    <Panel titleId="count-history" title="Zählverlauf" icon={History}>
      <p className="crm-muted" ref={marker} tabIndex={-1} role="status">Inventur {row.id.slice(-8).toUpperCase()}
        {' · '}{file.history.length} {file.history.length === 1 ? 'Schritt' : 'Schritte'} geladen</p>
      <RecordTable entries={file.history} rowKey={step => step.revision} caption="Zählung und Entscheidung" columns={[
        { label: 'Schritt', render: step => <span className="stock-item"><strong>{step.revision} · {countActions[step.action]}</strong>
          <small>{evidenceTime(step.recordedAt)}</small></span> },
        { label: 'Begründung', size: 'wide', render: step => <span className="stock-item">{step.reason}
          <small>Konto {step.actor.slice(-8).toUpperCase()}</small></span> },
        { label: 'Soll', numeric: true, render: step => decimalText(step.expected) + ' ' + unit },
        { label: 'Gezählt', numeric: true, render: step => decimalText(step.counted) + ' ' + unit },
        { label: 'Differenz', numeric: true, render: step => difference(step.difference) + ' ' + unit }
      ]} />
      {file.earlier && <ActionButton disabled={busy} onClick={earlier}>Ältere Schritte laden</ActionButton>}
    </Panel>
  </>;
}
