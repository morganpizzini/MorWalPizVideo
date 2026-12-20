# Home: filtri di «Ancora da scoprire»

Stato: consegnato 2026-12-20. Implementazione e verifiche locali completate;
nessun rilascio o controllo su dispositivo fisico eseguito.

## Outcome

Separare «Ultimi contenuti» dai filtri e collocare tipo, categorie e tag con
«Ancora da scoprire». Le categorie conservano l'aspetto e l'interazione
attuali; i tag diventano un filtro secondario, non una seconda colonna
equivalente. È un affinamento della home esistente, non un redesign.

Assunzione: quando un filtro è attivo, la ricerca deve comprendere anche gli
ultimi quattro contenuti, altrimenti alcuni risultati non sarebbero reperibili.
Con filtri inattivi la sezione continua invece a mostrare il resto del feed,
senza ripetere le quattro card più recenti.

## Pre-change Evidence

- [Component.tsx](../../frontend/morwalpizvideo.client/src/routes/home/Component.tsx)
  crea un feed misto ordinato per data; `filtered` alimenta sia le prime quattro
  card sia `filtered.slice(4)`. «Ancora da scoprire» scompare con quattro o
  meno risultati, anche se i filtri sono attivi.
- Tipo e ricerca sono nei parametri URL `type` e `q`; categorie e tag sono
  stato locale, con selezione multipla e semantica AND. Gli articoli non
  hanno categorie in `itemCategories`. I filtri non selezionati senza
  corrispondenze vengono disabilitati; quelli selezionati restano rimovibili.
- [style.scss](../../frontend/morwalpizvideo.client/src/routes/home/style.scss)
  affianca categorie e tag su desktop, passando a due righe su mobile.
  Shorts è visualizzato solo senza filtri, nonostante sia nella sezione ultimi.
- [title-header.tsx](../../frontend/morwalpizvideo.client/src/layouts/title-header.tsx)
  collega Video e Serie a `#latest-content`; la ricerca invia `q` alla home
  senza frammento. [loader.ts](../../frontend/morwalpizvideo.client/src/routes/home/loader.ts)
  evita la ricarica del loader per cambiamenti della query.
- [public-experience.md](../features/public-experience.md) e
  [DESIGN.md](../../frontend/morwalpizvideo.client/DESIGN.md) documentano
  l'identità editoriale, le due apparenze, le dimensioni touch e le griglie
  responsive; la documentazione visuale precedente non prova verifiche browser.

## Delivered Behavior

1. «Ultimi contenuti» mostra sempre le prime quattro card del feed non filtrato
   e Shorts quando il feed non è vuoto, indipendentemente da `type`, `q`,
   categorie e tag. Mantiene titolo e link «Tutti i video».
2. «Ancora da scoprire» è sempre presente, anche con nessun risultato o meno di
   cinque contenuti. Contiene titolo, selettore tipo, categorie e tag, seguito
   da riepilogo, stato vuoto e griglia dei risultati. Senza filtri mostra
   `feed` dal quinto elemento; con almeno un filtro mostra **tutto** il feed
   corrispondente. Una card recente può quindi apparire anche nei risultati
   filtrati: è intenzionale e non altera la sezione ultimi.
3. Le categorie restano chip selezionabili e scorrevoli su una riga a larghezza
   disponibile, mantenendo stile, ordine, disponibilità e semantica attuali.
   I tag sono in una riga separata sotto le categorie, dentro un controllo
   espandibile «Filtra per tag», chiuso inizialmente; il riepilogo indica
   sempre quanti tag sono selezionati, anche da chiuso. I chip dei tag mantengono
   stato, disabilitazione e selezione multipla attuali. Aprire o chiudere non
   modifica i filtri. Usare un disclosure nativo accessibile e token esistenti,
   senza rendere i tag più prominenti delle categorie.
4. Riepilogo, conteggio e pulsanti di rimozione riguardano la griglia di
   scoperta. In assenza di risultati filtrati il messaggio e la rimozione
   restano raggiungibili. Con feed vuoto, usare lo stato «Nessun contenuto
   pubblicato»; con feed non vuoto ma senza elementi oltre i primi quattro,
   indicare che non ci sono altri contenuti da scoprire, senza falsi errori.
5. L'ancora esistente `latest-content` è stata spostata alla sezione di
   scoperta, così i link Video/Serie e i vecchi URL con frammento raggiungono i
   filtri.
   La ricerca dall'header naviga alla stessa ancora con `q`; cambi e reset dei
   filtri preservano il frammento. Il reset cancella solo `type` e `q`, lasciando
   gli altri parametri URL. La revalidation del loader resta invariata.

Il controllo primario per tema è la categoria; il tipo resta un selettore
indipendente. Non introdurre servizi, persistenza o filtri server-side.

## Impacted Projects

- `frontend/morwalpizvideo.client`: home, ricerca/header, stili e test.
- Altri workspace, API, database e deployment infrastructure: nessuna modifica.

## Impacted Files

### Modify

- [Component.tsx](../../frontend/morwalpizvideo.client/src/routes/home/Component.tsx):
  separazione feed, sezione, stati e controlli.
- [style.scss](../../frontend/morwalpizvideo.client/src/routes/home/style.scss):
  gerarchia e disposizione verticale responsive dei filtri.
- [title-header.tsx](../../frontend/morwalpizvideo.client/src/layouts/title-header.tsx):
  destinazione della ricerca alla sezione, mantenendo i link esistenti.
- [Component.test.tsx](../../frontend/morwalpizvideo.client/src/routes/home/Component.test.tsx)
  e [title-header.test.tsx](../../frontend/morwalpizvideo.client/src/layouts/title-header.test.tsx):
  regressioni di risultati, navigazione e accessibilità.
- [DESIGN.md](../../frontend/morwalpizvideo.client/DESIGN.md) e
  [public-experience.md](../features/public-experience.md): comportamento e
  gerarchia di filtri consegnati.

### Add

Nessun nuovo file applicativo previsto; eventuale test locale solo se gli
strumenti esistenti non consentono test interattivi nei file indicati.

### Generated/Migration

Nessuno.

### Documentation

- [public-experience.md](../features/public-experience.md) e
  [DESIGN.md](../../frontend/morwalpizvideo.client/DESIGN.md) riportano
  comportamento e gerarchia consegnati; questo handoff conserva le evidenze.

### Verify Only

- [loader.ts](../../frontend/morwalpizvideo.client/src/routes/home/loader.ts)
  e [loader.test.ts](../../frontend/morwalpizvideo.client/src/routes/home/loader.test.ts):
  revalidation, errori e disponibilità dati.
- [package.json](../../frontend/morwalpizvideo.client/package.json): script
  esistenti per test e build client/SSR.

## Impact Matrix

| Area | Impatto |
| --- | --- |
| Backend/API | Nessuno; stessi dati e richieste. |
| Frontend/UI | Home e navigazione ricerca; categorie primarie, tag secondari. |
| Database/Data | Nessuna modifica persistente; risultati calcolati in memoria. |
| Contracts/Models | Nessuno. |
| Authentication/Authorization | Nessuno; contenuti pubblici come prima. |
| Validation | Filtri combinati, parametri sconosciuti e zero risultati. |
| Cache | Nessuna modifica; rispettare la revalidation attuale. |
| Configuration/Secrets | Nessuno. |
| Logging/Telemetry | Nessuna nuova telemetria; preservare page view. |
| Background Jobs | Nessuno. |
| Deployment/Operations | Rilascio normale degli artefatti client e SSR, verifica PWA. |
| Backward Compatibility | Conservare `q`, `type` e `#latest-content`; l'ancora punta ora ai filtri. |

## Reuse Opportunities

Riutilizzare `createEditorialFeed`, `filterEditorialFeed`, `ContentCard`,
`contentFilters`, token magazine, router e fixture già esistenti. Non spostare
componenti app-specifici nei pacchetti condivisi.

## Risks

| Priorità | Rischio e superficie | Mitigazione e segnale |
| --- | --- | --- |
| Media | Offset dell'ancora con header sticky e resa sui dispositivi non sono verificati nel browser. | Test Vitest coprono query e frammento; fare una verifica browser su più larghezze prima o dopo il rilascio. |
| Bassa | Le card recenti possono apparire di nuovo nella griglia quando un filtro è attivo. | Comportamento intenzionale: ultime fisse e risultati completi; comunicato in DESIGN.md. |
| Bassa | Rilascio PWA può mostrare bundle precedente. | Verificare aggiornamento e coerenza client/SSR al rilascio; mantenere artefatti precedenti. |

## Technical Debt

- Categorie assenti dagli articoli: comportamento corrente, non correggere in
  questo intervento.
- Filtri categoria/tag non serializzati nell'URL e disponibilità derivata dal
  risultato già filtrato: comportamento corrente, da preservare; eventuale
  riprogettazione richiede richiesta separata.
- La ricerca testuale e il tipo restano in `q` e `type`; categorie e tag sono
  stato di pagina e non vengono serializzati nell'URL.

## Implementation Record

Il client separa feed recenti e risultati di scoperta; sposta l'ancora e i
controlli; usa un disclosure tag nativo; mantiene query, frammento e parametri
estranei al reset. Sono stati aggiornati i test, DESIGN.md e la feature record.
Nessuna modifica a API, dati, ordinamento, autenticazione o revalidation.

## Testing Strategy

- **Completato:** test homepage, loader e header, 20/20 passati; coprono feed
  recente indipendente, risultati completi con categoria/tag, disclosure,
  stati senza contenuti, ancora e reset con query/fragment preservati.
- **Completato:** `yarn workspace morwalpizvideo.client build:all`; TypeScript,
  client bundle e SSR bundle costruiti.
- **Completato:** Impeccable layout detector sui due file UI, nessun finding.
- **Non verificato:** screenshot/browser a 320/768/1440 px, temi chiaro/scuro,
  zoom 200%, dispositivi fisici e aggiornamento PWA. Nessun browser eseguibile
  era disponibile nell'ambiente locale.
- Nessun test backend/API o migrazione richiesto: i contratti remoti non cambiano.

## Migration And Rollback

Nessuna migrazione dati, autenticazione, cache o configurazione. Al rilascio,
pubblicare client e SSR coerenti e controllare aggiornamento PWA, ricerca e deep
link; rollback agli artefatti precedenti se necessario. L'ancora conserva il
nome ma cambia destinazione: un rollback ne ripristina la posizione precedente.
Nessun backfill o feature flag necessario.

## Open Questions

Nessuna bloccante. I risultati completi con filtri attivi e la possibile
ripetizione delle card recenti sono stati implementati come specificato sopra.
