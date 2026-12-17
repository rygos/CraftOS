import { memo, useState, type CSSProperties } from 'react';
import { ChartColumn, TableProperties } from 'lucide-react';
import { count, periods, series, type Bar, type Period, type QuoteOverview } from './dashboard';

function Values({ bars }: { bars: Bar[] }) {
  return <div className="time-values">
    <table>
      <caption className="sr-only">Anzahl der Angebote im Zeitvergleich</caption>
      <thead><tr><th>Aktuell</th><th>Anzahl</th><th>Vorzeitraum</th><th>Anzahl</th></tr></thead>
      <tbody>{bars.map(bar => <tr key={bar.period}>
        <td data-label="Aktuell">{bar.period}</td><td>{count(bar.current)}</td>
        <td data-label="Zuvor">{bar.previousPeriod}</td><td>{count(bar.previous)}</td>
      </tr>)}</tbody>
    </table>
  </div>;
}

function Columns({ bars }: { bars: Bar[] }) {
  const [detail, setDetail] = useState<Bar>();
  const largest = Math.max(...bars.map(bar => Math.max(bar.current, bar.previous)));
  if (!largest) return <p className="dashboard-empty">In diesen Zeiträumen gibt es keine Angebote.</p>;
  const step = Math.ceil(largest / 4);
  const ceiling = step * 4;
  const dimension = (value: number) => ({ '--amount': value / ceiling * 100 + '%' }) as CSSProperties;
  return <div className="volume-plot" style={{ '--tick': count(ceiling).length + 'ch' } as CSSProperties}>
    <div className="plot-lines" aria-hidden="true">
      {[4, 3, 2, 1, 0].map(tick => <div key={tick}><span>{count(tick * step)}</span><i /></div>)}
    </div>
    <div className="plot-groups">
      {bars.map(bar => <button key={bar.period} type="button" className="plot-column"
        aria-label={bar.label + ', ' + bar.period + ', ' + count(bar.current) + ' Angebote. Vorzeitraum ' +
          bar.previousPeriod + ', ' + count(bar.previous) + ' Angebote.'}
        aria-pressed={detail === bar}
        onMouseEnter={() => setDetail(bar)} onMouseLeave={() => setDetail(undefined)}
        onFocus={() => setDetail(bar)} onBlur={() => setDetail(undefined)}
        onClick={() => setDetail(bar)}
        onKeyDown={event => { if (event.key === 'Escape') setDetail(undefined); }}>
        <span className="plot-bars" aria-hidden="true">
          <span className="plot-value" style={dimension(bar.current)} />
          <span className="plot-previous" style={dimension(bar.previous)} />
        </span>
        <span className="plot-label">{bar.label}</span>
      </button>)}
    </div>
    <div className="plot-legend" aria-hidden="true">
      <span><i className="plot-value" />{detail ? detail.period + ' · ' + count(detail.current) : 'Aktueller Zeitraum'}</span>
      <span><i className="plot-previous" />{detail ? detail.previousPeriod + ' · ' + count(detail.previous) : 'Vorzeitraum'}</span>
    </div>
  </div>;
}

export const Comparison = memo(function Comparison({ overview, through }: { overview?: QuoteOverview; through: string }) {
  const [period, setPeriod] = useState<Period>('half');
  const [isTable, setTable] = useState(false);
  if (!overview) return null;
  const bars = series(overview.days, through, period);
  const Icon = isTable ? ChartColumn : TableProperties;
  const title = isTable ? 'Diagramm anzeigen' : 'Werte als Tabelle anzeigen';
  return <section className="craft-panel comparison" aria-labelledby="issued-title">
    <div className="dashboard-section-title">
      <h2 id="issued-title">Angebote nach Datum</h2>
      <div className="toolbar">
        <div className="period-picker" role="group" aria-label="Zeitraum">
          {(Object.keys(periods) as Period[]).map(key =>
            <button type="button" key={key} aria-pressed={period === key} onClick={() => setPeriod(key)}>
              {periods[key]}
            </button>)}
        </div>
        <button type="button" aria-label={title} title={title} className="icon-action" onClick={() => setTable(!isTable)}>
          <Icon size={18} aria-hidden="true" />
        </button>
      </div>
    </div>
    {isTable ? <Values bars={bars} /> : <Columns key={period} bars={bars} />}
  </section>;
});
