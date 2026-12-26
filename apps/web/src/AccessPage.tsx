import type { FormEventHandler, ReactNode } from 'react';
import { ArrowRight, KeyRound, FlaskConical } from 'lucide-react';
import type { useAppearance } from './Appearance';
import { PublicBar } from './Brand';

export function AccessPage({ appearance, busy, connect, feedback, children, enrollment }: {
  appearance: ReturnType<typeof useAppearance>; busy: boolean; connect: FormEventHandler<HTMLFormElement>;
  feedback: ReactNode; children: ReactNode; enrollment?: string;
}) {
  return <>
    <PublicBar appearance={appearance} />
    <main id="inhalt" tabIndex={-1} className="public-main access-page tenancy">
      <section className="access-hello">
        <h1>{enrollment ? 'Authenticator-App einrichten' : 'Willkommen bei CraftOS'}</h1>
        {enrollment ? <p>Bestätigen Sie die App bis {new Date(enrollment).toLocaleTimeString('de-DE')}.
          Lassen Sie diesen Tab geöffnet. Nach einem Abbruch gibt es keinen neuen Aktivierungscode.</p>
          : <p>Melden Sie sich an, um Ihren Arbeitsbereich zu öffnen.</p>}
        <Workshop />
      </section>
      <div className="access-form">{feedback}{children}</div>
      {!enrollment && <section className="local-access" aria-labelledby="connect">
        <h2 id="connect"><FlaskConical size={18} aria-hidden="true" />Testkonto verbinden</h2>
        <p>Lokale Vorschau mit Testdaten. Der Zugang gilt eine Stunde und wird nicht gespeichert.</p>
        <form onSubmit={connect} autoComplete="off">
          <label>Lokaler Zugang<span className="input-icon">
            <KeyRound size={17} aria-hidden="true" />
            <input type="password" name="access" autoComplete="off" required maxLength={64} />
          </span></label>
          <button type="submit" className="craft-action" disabled={busy}>Verbinden <ArrowRight size={17} aria-hidden="true" /></button>
        </form>
      </section>}
    </main>
  </>;
}

function Workshop() {
  return <svg className="workshop" aria-hidden="true" viewBox="0 0 448 244" fill="none"
    strokeLinecap="round" strokeLinejoin="round">
    <defs>
      <pattern id="grid" width="18" height="18" patternUnits="userSpaceOnUse">
        <circle cx="2" cy="2" r="1" fill="currentColor" opacity=".17" />
      </pattern>
      <pattern id="shade" width="7" height="7" patternUnits="userSpaceOnUse" patternTransform="rotate(32)">
        <path d="M1 0v7" stroke="currentColor" strokeWidth="1" opacity=".26" />
      </pattern>
    </defs>
    <rect width="448" height="244" fill="url(#grid)" />
    <g stroke="currentColor" strokeWidth="1.2">
      <path d="m18 143 185 92 214-107M33 180l202-101 168 84M74 202l216-108 138 69"
        strokeDasharray="4 5" opacity=".35" />
      <path fill="var(--craft-active)" d="m62 145 179-89 149 74-179 90z"/>
      <path fill="var(--craft-surface)" d="m111 137 111 56v-65l-55-68-56 13z" />
      <path fill="var(--craft-surface)" d="m222 193 122-61V68l-122 60z" />
      <path fill="url(#shade)" d="m222 193 122-61V68l-122 60z" />
      <path fill="var(--craft-accent)" d="m101 76 63-22 126-40-60 22z"/>
      <path fill="var(--craft-surface)" d="m101 76 125-62 64 0-126 43z"/>
      <path fill="var(--craft-accent)" d="m164 57 126-43 65 54-126 64z" />
      <path d="m164 57 65 75-7 4-58-68-60 15-3-7zm21-7 64 72m-43-79 64 68m-43-75 64 64m-43-71 64 60m-43-67 65 56"/>
      <path fill="var(--craft-surface)" d="M123 143v-43l56 28v43z"/>
      <path d="m123 109 56 28m-56-19 56 28m-56-19 56 28m-56-19 56 28m12 13v-41l19 9v42M144 98v-12l25 12v13z"/>
      <path fill="var(--craft-accent)" d="M238 153v-16l41-21v16zm53-27v-16l41-21v16z"/>
      <path d="m251 130 0 16m14-23v16m39-36v16m14-23v16"/>
      <path d="M94 133v30m109 37v20M94 154l109 55m-113-53 8-4m101 59 8-4M354 77l26-13m-26 64 26-13m-8-47v51m-4-48 8-5m-8 56 8-5"
        strokeWidth=".9" opacity=".68"/>
      <path d="M50 110h22m-11-11v22m300 56h18m-9-9v18" strokeWidth="1.4" />
    </g>
  </svg>;
}
