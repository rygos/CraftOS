import { ShoppingBasket } from 'lucide-react';
import { useAppearance } from './Appearance';
import { PublicBar } from './Brand';
import { Panel } from './design';

export function IdsReturn() {
  const appearance = useAppearance();
  return <>
    <PublicBar appearance={appearance} />
    <main id="inhalt" tabIndex={-1} className="public-main system-page">
      <header className="craft-intro">
        <ShoppingBasket aria-hidden="true" size={32} />
        <h1>IDS Connect</h1>
        <p>Rückgabe aus dem Lieferantenshop</p>
      </header>
      <Panel titleId="ids-back" title="Zurück zum Einkauf">
        <p>Sie können diesen Tab schließen. Wechseln Sie zur geöffneten Bestellungsliste in CraftOS
          und wählen Sie „Warenkorb abrufen“.</p>
        <p>Die Rückgabe allein löst keine Bestellung aus.</p>
      </Panel>
    </main>
  </>;
}
