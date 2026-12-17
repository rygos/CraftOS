import type { Calculation, CostSummary, Estimate, Policy } from './calculations';
import { issueNames, kinds, percent, stateNames } from './calculations';
import { Panel } from './design';
import { display } from './prices';
import { date, when } from './sales';

export function PolicyFacts({ policy }: { policy: Policy }) {
  return <>
    <dl className="crm-facts">
      <div><dt>Lohnkosten je Stunde</dt><dd>{display(policy.wage)} {policy.currency}</dd></div>
      <div><dt>Verrechnungssatz</dt><dd>{display(policy.rate)} {policy.currency}</dd></div>
      <div><dt>Mindestmarge</dt><dd>{percent(policy.minimumBps)} %</dd></div>
    </dl>
    <p className="crm-muted">Vorgabe {policy.revision} · {when(policy.occurredAt)} · {policy.reason} · Konto {policy.actorId}</p>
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
  return <dl className="crm-facts">{rows.map(([key, name]) => <div key={key}>
    <dt>{name}</dt><dd>{display(totals[key])} {key === 'marginPercent' ? '%' : result.policy.currency}</dd>
  </div>)}</dl>;
}

export function InternalReport({ result }: { result: Calculation }) {
  const { policy, totals, input } = result;
  return <Panel titleId="cost-result" title={input.title}>
    <div className="crm-stack">
      <strong>{stateNames[result.state]}</strong>
      {result.state !== 'eligible' && <p>Für diesen Stand ist kein Kostenvoranschlag verfügbar.</p>}
      <p>Preisstand {date(input.priceDate)}{result.standardReference && ' · ' + result.standardReference}</p>
      {result.issues.length > 0 && <ul>{result.issues.map((issue, i) =>
        <li key={i}>Position {issue.position} · {issue.name} · {issueNames[issue.code]}</li>)}</ul>}
      {totals && <>
        <Summary result={result} totals={totals} />
        <h3>Positionen und Bezugsgrößen</h3>
        <ol>{result.lines.map((line, i) => <li className="tenant-row" key={i}>
          <div className="org-unit">
            <strong>{kinds[line.kind]} · {line.name}</strong>
            <span>{display(line.quantity)} {line.unit} · {display(line.amount)} {policy.currency} je {display(line.priceUnit)} {line.unit}</span>
            {line.threshold && <small>Staffel ab {display(line.threshold)} {line.unit}</small>}
            {line.rate && <small>Verrechnung mit {display(line.rate)} {policy.currency} pro Stunde</small>}
            {line.source && <small>{line.source.supplier} · Preisfassung {line.source.revision} ab {date(line.source.validFrom)} · {line.source.id}</small>}
          </div>
          <div className="org-unit">
            <span>Kosten {display(line.cost)} {policy.currency}</span>
            {line.kind !== 'overhead' && <strong>Netto {display(line.net)} {policy.currency}</strong>}
          </div>
        </li>)}</ol>
      </>}
      <h3>Angewandte Vorgaben</h3>
      <PolicyFacts policy={policy} />
      <p className="crm-muted">Regel {result.rule} · berechnet am {when(result.occurredAt)} · Konto {result.actorId}</p>
    </div>
  </Panel>;
}

export function EstimateReport({ estimate }: { estimate: Estimate }) {
  return <Panel titleId="estimate-result" title={estimate.notice}>
    <div className="crm-stack">
      <h3>{estimate.title}</h3>
      <p>Preisstand {date(estimate.priceDate)}</p>
      <ol>{estimate.items.map((row, i) => <li className="tenant-row" key={i}>
        <div className="org-unit"><strong>{row.name}</strong><span>{display(row.quantity)} {row.unit}</span></div>
        <span>{display(row.net)} {estimate.currency}</span>
      </li>)}</ol>
      <strong className="crm-number">Gesamt netto {display(estimate.net)} {estimate.currency}</strong>
      <h3>Annahmen</h3>
      {estimate.assumptions.map(text => <p key={text}>{text}</p>)}
    </div>
  </Panel>;
}
