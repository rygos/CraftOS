import type { Key, ReactNode } from 'react';

type Column<T> = {
  label: string;
  size?: 'short' | 'wide';
  numeric?: boolean;
  render: (entry: T) => ReactNode;
};

type Props<T> = {
  caption: string;
  entries: readonly T[];
  rowKey: (entry: T) => Key;
  columns: readonly [Column<T>, ...Column<T>[]];
};

// Narrow layouts change the display of table elements. Keep their roles available to assistive technology.
export function RecordTable<T>({ caption, entries, rowKey, columns }: Props<T>) {
  const [main, ...fields] = columns;
  return <div className="record-frame">
    <table className="record-table" role="table">
      <caption className="sr-only">{caption}</caption>
      <thead role="rowgroup">
        <tr role="row">
          {columns.map(column => <th key={column.label} scope="col" role="columnheader"
            data-size={column.size} data-numeric={column.numeric}>{column.label}</th>)}
        </tr>
      </thead>
      <tbody role="rowgroup">
        {entries.map(entry => <tr key={rowKey(entry)} role="row">
          <th scope="row" role="rowheader">{main.render(entry)}</th>
          {fields.map(field => <td key={field.label} role="cell" data-numeric={field.numeric}>
            <span className="record-label" aria-hidden="true">{field.label}</span>
            <div className="record-value">{field.render(entry)}</div>
          </td>)}
        </tr>)}
      </tbody>
    </table>
  </div>;
}
