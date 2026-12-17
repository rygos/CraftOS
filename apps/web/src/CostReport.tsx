import { Calculator, FileText } from 'lucide-react';
import type { Calculation, CostSummary, Estimate, Policy } from './calculations';
import { issueNames, kinds, percent, stateNames } from './calculations';
import { Panel, Tag } from './design';
import { display, unitPrice } from './prices';
import { date, when } from './sales';

export function PolicyFacts({ policy }: { policy: Policy }) {
  return <>
    <dl className="crm-facts">
      <div><dt>Lohnkosten je Stunde</dt><dd>{unitPrice(policy.wage)} {policy.currency}</dd></div>
      <div><dt>Verrechnungssatz</dt><dd>{unitPrice(policy.rate)} {policy.currency}</dd></div>
      <div><dt>Mindestmarge</dt><dd>{percent(policy.minimumBps)} %</dd></div>
    </dl>
    <details className="account-details">
      <summary>Vorgabe {policy.revision} · {when(policy.occurredAt)} · {policy.reason}</summary>
      <p>Bearbeitendes Konto · <code>{policy.actorId}</code></p>
    </details>
  </>;
}

function Summary({ result, totals }: { result: Calculation; totals: CostSummary }) {
  const { terms } = result.input;
  const rows: [keyof CostSummary, string][] = [
    ['material', 'Material'], ['labor', 'Lohn'], ['travel', 'Fahrt'], ['subcontract', 'Fremdleistungen'],
    ['fixedOverhead', 'Fixe Gemeinkosten'], ['overhead', 'Gemeinkosten · ' + percent(terms.overheadBps) + ' %'],
    ['costs', 'Selbstkosten'], ['basis', 'Verrechnungsbasis'], ['risk', 'Risiko · ' + percent(terms.riskBps) + ' %'],
    ['profit', 'Gewinn · ' + percent(terms.profitBps) + ' %'], ['beforeDiscount', 'Vor Rabatt'],
    ['discount', 'Abzug · ' + percent(terms.discountBps) + ' %'], ['net', 'Gesamt netto'],
    ['contribution', 'Nach Kosten und Risiko'], ['marginPercent', 'Marge']
  ];
  return <dl className="cost-breakdown">{rows.map(([key, name]) => <div key={key}
    className={key === 'net' || key === 'marginPercent' ? 'cost-total' : undefined}>
    <dt>{name}</dt><dd>{key === 'marginPercent' ? display(totals[key]) + ' %' : unitPrice(totals[key]) + ' ' + result.policy.currency}</dd>
  </div>)}</dl>;
}

export function InternalReport({ result }: { result: Calculation }) {
  const { policy, totals, input } = result;
  return <Panel icon={Calculator} titleId="cost-result" title={input.title} actions={
    <Tag tone={result.state === 'eligible' ? 'success' : 'warning'}>{stateNames[result.state]}</Tag>}>
    <div className="crm-stack">
      {result.state !== 'eligible' && <p>Für diesen Stand ist kein Kostenvoranschlag verfügbar.</p>}
      <p>Preisstand {date(input.priceDate)}{result.standardReference && ' · ' + result.standardReference}</p>
      {result.issues.length > 0 && <ul className="import-issues">{result.issues.map((issue, i) =>
        <li key={i}>Position {issue.position} · {issue.name} · {issueNames[issue.code]}</li>)}</ul>}
      {totals && <div className="cost-detail">
        <section className="workspace-stack" aria-labelledby="breakdown-title">
          <h3 id="breakdown-title">Kosten und Ergebnis</h3>
          <Summary result={result} totals={totals} />
        </section>
        <section className="workspace-stack" aria-labelledby="positions-title">
          <h3 id="positions-title">Positionen und Bezugsgrößen</h3>
          <ol>{result.lines.map((line, i) => <li className="tenant-row" key={i}>
            <div className="org-unit">
              <strong>{kinds[line.kind]} · {line.name}</strong>
              <span>{display(line.quantity)} {line.unit} · {unitPrice(line.amount)} {policy.currency} je {display(line.priceUnit)} {line.unit}</span>
              {line.threshold && <small>Staffel ab {display(line.threshold)} {line.unit}</small>}
              {line.rate && <small>Verrechnung mit {unitPrice(line.rate)} {policy.currency} pro Stunde</small>}
              {line.source && <small>{line.source.supplier} · Preisfassung {line.source.revision} ab {date(line.source.validFrom)} · {line.source.id}</small>}
            </div>
            <div className="org-unit">
              <span>Kosten {unitPrice(line.cost)} {policy.currency}</span>
              {line.kind !== 'overhead' && <strong>Netto {unitPrice(line.net)} {policy.currency}</strong>}
            </div>
          </li>)}</ol>
        </section>
      </div>}
      <h3>Angewandte Vorgaben</h3>
      <PolicyFacts policy={policy} />
      <details className="account-details">
        <summary>Regel {result.rule} · berechnet am {when(result.occurredAt)}</summary>
        <p>Berechnendes Konto · <code>{result.actorId}</code></p>
      </details>
    </div>
  </Panel>;
}

export function EstimateReport({ estimate }: { estimate: Estimate }) {
  return <Panel icon={FileText} titleId="estimate-result" title={estimate.notice}>
    <div className="work-pair">
      <section className="workspace-stack" aria-labelledby="estimate-name">
        <h3 id="estimate-name">{estimate.title}</h3>
        <p>Preisstand {date(estimate.priceDate)}</p>
        <ol>{estimate.items.map((row, i) => <li className="tenant-row" key={i}>
          <div className="org-unit"><strong>{row.name}</strong><span>{display(row.quantity)} {row.unit}</span></div>
          <span>{unitPrice(row.net)} {estimate.currency}</span>
        </li>)}</ol>
        <strong className="estimate-total">Gesamt netto {unitPrice(estimate.net)} {estimate.currency}</strong>
      </section>
      <section className="document-text" aria-labelledby="estimate-notes">
        <h3 id="estimate-notes">Annahmen</h3>
        {estimate.assumptions.map(text => <p key={text}>{text}</p>)}
      </section>
    </div>
  </Panel>;
}
