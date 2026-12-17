import { useEffect, useRef, useState } from 'react';
import { BellRing, FileText, FolderOpen, Search, Upload } from 'lucide-react';
import { EmptyState, Panel, Tag } from './design';
import { RecordTable } from './RecordTable';
import { extended, values, type CatalogControls, type Page } from './catalog';
import { date, path, states, type DocumentEntry, type DocumentPage, type Folder, type Reminder } from './documents';
import { DocumentFolders } from './DocumentFolders';
import { DocumentUpload, DocumentView } from './DocumentView';

export function DocumentPanel(props: CatalogControls & { first: DocumentPage; selected?: DocumentEntry; members: string[] }) {
  const { api, busy, run, clear, members } = props;
  const [page, setPage] = useState(props.first);
  const [folder, setFolder] = useState<Folder>();
  const [mode, setMode] = useState<'list' | 'choose' | 'upload' | 'inbox' | 'detail'>(props.selected ? 'detail' : 'list');
  const [row, setRow] = useState(props.selected);
  const [messages, setMessages] = useState<Page<Reminder>>();
  const [filter, setFilter] = useState('');
  const [intake, setIntake] = useState(false);
  const heading = useRef<HTMLDivElement>(null);

  useEffect(() => {
    const title = heading.current?.querySelector('h2');
    if (title) { title.tabIndex = -1; title.focus(); }
  }, [mode, folder, intake, row?.id]);

  function list(target?: Folder, subject = '', blocked = false, more = false) {
    const query = new URLSearchParams();
    for (const [key, value] of Object.entries(target?.links ?? {})) {
      if (value) query.set(key, value);
    }
    if (blocked) query.set('intake', 'true');
    if (subject) query.set('subject', subject);
    if (more && page.next) query.set('after', page.next);
    void run(async () => {
      const result = await api<DocumentPage>(path + '?' + query);
      setPage(more ? { ...result, ...extended(page, result) } : result);
      setIntake(blocked); setFilter(subject); setFolder(target); setRow(undefined); setMode('list');
    }, 'Dokumente geladen.');
  }
  function inbox(more = false) {
    void run(async () => {
      const result = await api<Page<Reminder>>(path + '/reminders' + (more && messages?.next ? '?after=' + messages.next : ''));
      setMessages(more && messages ? extended(messages, result) : result);
      setMode('inbox');
    }, 'Wiedervorlagen geladen.');
  }
  function show(entry: DocumentEntry) {
    setRow(entry); setMode('detail');
  }
  function select(id: string, blocked = false) {
    void run(async () => show(await api<DocumentEntry>(path + '/' + id + (blocked ? '?intake=true' : ''))), 'Dokument geöffnet.');
  }
  function cancel() {
    clear(); setMode('list');
  }
  return <div ref={heading} className="crm-stack">
    {mode !== 'choose' && mode !== 'upload' && <nav className="org-actions sales-nav" aria-label="Dokumentablage">
      <button className="craft-action" disabled={busy} onClick={() => list()}
        aria-current={mode === 'list' && !folder && !intake}>Alle Dokumente</button>
      <button className="craft-action" disabled={busy} onClick={() => { clear(); setMode('choose'); }}
        aria-current={mode === 'list' && !!folder}>Mappe auswählen</button>
      <button className="craft-action" disabled={busy} onClick={() => inbox()}
        aria-current={mode === 'inbox'}>Meine Wiedervorlagen</button>
      <button className="craft-action" disabled={busy} onClick={() => list(undefined, '', true)}
        aria-current={mode === 'list' && intake}>Gesperrte Uploads</button>
    </nav>}
    {mode === 'choose' && <DocumentFolders {...props} choose={next => list(next)} cancel={cancel} equipment={page.equipment} />}
    {mode === 'upload' && folder && <DocumentUpload {...props} folder={folder} team={page.team} saved={show} cancel={cancel} />}
    {mode === 'detail' && row && <>
      {folder && <div className="org-actions"><button className="craft-link" disabled={busy}
        onClick={() => list(folder, filter)}>Zur Mappe</button></div>}
      <DocumentView {...props} key={row.id + row.file.id + row.file.state + row.revision} members={members} row={row} open={target => list(target)} saved={show} />
    </>}
    {mode === 'inbox' && messages && <Panel icon={BellRing} titleId="document-inbox" title="Meine Wiedervorlagen">
      {!messages.items.length && <EmptyState icon={BellRing}>Keine fälligen Vorgänge.</EmptyState>}
      <ul>{messages.items.map((notification, index) => <li className="tenant-row" key={notification.id}>
        <strong>Fällig seit {date(notification.dueOn)}</strong>
        <button className="craft-link" disabled={busy}
          onClick={() => select(notification.documentId)}>Vorgang {index + 1} öffnen</button>
      </li>)}</ul>
      {messages.next && <button className="craft-action" disabled={busy} onClick={() => inbox(true)}>Weitere Wiedervorlagen</button>}
    </Panel>}
    {mode === 'list' && <Panel titleId="document-list" title={intake ? 'Gesperrte Uploads' : folder?.name ?? 'Alle Dokumente'}
      icon={FolderOpen} actions={!intake && page.edit && folder && <button type="button" className="craft-action primary"
        disabled={busy} onClick={() => { clear(); setMode('upload'); }}>
        <Upload size={17} aria-hidden="true" />Dokument ablegen
      </button>}>
      {intake ? <p>Nur Ihre eigenen gesperrten Uploads. Öffnen Sie einen Eintrag, um den Prüfstatus zu sehen.</p> : <>
        {page.edit && !folder && <p className="crm-muted">Wählen Sie zuerst eine Kundenmappe aus, um eine Datei abzulegen.</p>}
        <form className="crm-lookup" key={folder?.name ?? 'all'} onSubmit={event => list(folder, values(event)('subject').trim())}>
          <label>Genauer Dokumenttitel<input maxLength={160} name="subject" defaultValue={filter} /></label>
          <button className="craft-action" disabled={busy}><Search size={16} aria-hidden="true" />Titel suchen</button>
        </form>
      </>}
      {page.items.length ? <RecordTable entries={page.items} rowKey={entry => entry.id} caption="Dokumente in dieser Auswahl"
        columns={[
          { label: 'Dokument', size: 'wide', render: entry => <button type="button" className="record-link" disabled={busy}
            onClick={() => select(entry.id, intake)}><FileText size={17} aria-hidden="true" />{entry.title}</button> },
          { label: 'Kunde', render: entry => entry.labels.customer },
          { label: 'Datei', render: entry => <div className="org-unit">
            {entry.file.fileName}<small>Version {entry.file.version}</small>
          </div> },
          { label: intake ? 'Prüfstatus' : 'Wiedervorlage', render: entry => intake
            ? <Tag tone={entry.file.state === 'rejected' ? 'danger' : 'warning'}>{states[entry.file.state]}</Tag>
            : entry.completed ? <Tag tone="success">Erledigt</Tag>
              : entry.dueOn ? <Tag tone="warning">Fällig am {date(entry.dueOn)}</Tag> : 'Ohne Klasse' },
        ]} /> : <EmptyState icon={FolderOpen}>Keine passenden Dokumente vorhanden.</EmptyState>}
      {page.next && <button className="craft-action" disabled={busy}
        onClick={() => list(folder, filter, intake, true)}>Weitere Dokumente</button>}
    </Panel>}
  </div>;
}
