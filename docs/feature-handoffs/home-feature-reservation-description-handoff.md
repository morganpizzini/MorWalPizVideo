# Home responsive e descrizione prenotazioni

Stato: implementato localmente; test e build mirati completati. Verifica browser
non eseguita.

## Outcome

Correggere due difetti nel sito pubblico senza redesign: nella home mantenere
anteprima e box affiancati da 1024 px in su, senza sovrapposizioni; sotto
1024 px disporre i box dopo l'anteprima, che occupa la larghezza disponibile.
Nella pagina prenotazioni visualizzare gli a capo della descrizione come inseriti.
Il breakpoint 1024 px è l'interpretazione operativa di «circa 1000».

## Current Evidence

- [Home](../../frontend/morwalpizvideo.client/src/routes/home/Component.tsx)
  colloca `FeaturedContent` e i tre pannelli in `home-feature`, prima della
  sezione «Prossimi eventi aperti». L'immagine occupa il riquadro
  `featured-content`, non la sezione eventi.
- [Stili home](../../frontend/morwalpizvideo.client/src/routes/home/style.scss)
  usano una griglia a due colonne fino a 767,98 px e combinano un rapporto
  preferito 3,15:1 con altezza minima 320/330 px per l'anteprima. È una causa
  plausibile dell'eccedenza sulla colonna adiacente: verificare dimensioni
  effettive e stili calcolati nel browser prima della correzione. La schermata
  fornita dall'utente mostra la sovrapposizione, non ne dimostra da sola la
  causa CSS.
- [Pagina prenotazioni](../../frontend/morwalpizvideo.client/src/routes/reservations/Component.tsx)
  inserisce `event.form.description` come testo React in un paragrafo; gli
  [stili](../../frontend/morwalpizvideo.client/src/routes/reservations/style.scss)
  non prevedono la conservazione degli a capo.
- [Design](../../frontend/morwalpizvideo.client/DESIGN.md) e
  [public experience](../features/public-experience.md) descrivono identità,
  temi, accessibilità e precedente breakpoint della home. Le fonti di contesto
  sono documentali e lo stato visivo corrente non è stato verificato in browser.

## Design And Implementation

Affinamento della home editoriale, modalità Persuade/Read, e della pagina
prenotazioni orientata al compito, modalità Operate: mantenere colori, immagini,
contenuti, link, ordine DOM e layout dei pannelli esistenti. Nel workflow
Impeccable usare `adapt` per la sola verifica responsive; nessun redesign.
Il contesto disponibile è il DESIGN del client; non è stato individuato un
PRODUCT.md del client.

Alla larghezza viewport di 1024 px e oltre mantenere due colonne, vincolando
anche l'elemento featured alla larghezza della propria traccia con `min-width:
0`; sotto 1024 px passare a una colonna con anteprima larga quanto il
contenitore. Gli altri breakpoint restano invariati.

Applicare `white-space: pre-line` soltanto al paragrafo della descrizione, con
normali ritorni automatici a capo per righe lunghe. Il testo resta renderizzato
come testo React; contenuto SEO e altri paragrafi sono invariati. Nessun
cambiamento ai dati memorizzati.

## Impacted Projects

- `frontend/morwalpizvideo.client`: stile della home e presentazione della
  descrizione prenotazioni; test e documentazione del client.
- Altri frontend, pacchetti condivisi, servizi .NET e infrastruttura: nessuna
  modifica prevista.

## Impacted Files

### Modify

- [style.scss home](../../frontend/morwalpizvideo.client/src/routes/home/style.scss):
  contenimento del grid item featured e transizione a una colonna sotto 1024px.
- [Component.tsx prenotazioni](../../frontend/morwalpizvideo.client/src/routes/reservations/Component.tsx)
  e [style.scss prenotazioni](../../frontend/morwalpizvideo.client/src/routes/reservations/style.scss):
  selettore specifico e resa multilinea della sola descrizione.
- [DESIGN.md](../../frontend/morwalpizvideo.client/DESIGN.md): aggiornare la
  regola responsive della regione in evidenza dopo la verifica.

### Add

Nessun file applicativo previsto. Eventuale regressione browser solo se già
supportata dall'infrastruttura disponibile, senza introdurre nuove dipendenze.

### Generated/Migration

Nessuno.

### Documentation

Questo handoff; registrare dopo l'implementazione modifiche effettive, verifiche
e limiti residui. Aggiornare [public-experience.md](../features/public-experience.md)
se necessario per evitare indicazioni responsive contraddittorie.

### Verify Only

- [Component.tsx home](../../frontend/morwalpizvideo.client/src/routes/home/Component.tsx):
  struttura, ordine e casi con contenuto assente.
- [Test home](../../frontend/morwalpizvideo.client/src/routes/home/Component.test.tsx)
  e [test prenotazioni](../../frontend/morwalpizvideo.client/src/routes/reservations/Component.test.tsx):
  comportamento esistente; aggiungere test mirati solo dove verificano la
  regressione senza fingere che jsdom esegua il layout.

## Impact Matrix

| Area | Impatto |
| --- | --- |
| Backend/API | Nessuno. |
| Frontend/UI | Home responsive e testo descrizione prenotazioni. |
| Database/Data | Nessun cambiamento ai valori o alla persistenza. |
| Contracts/Models | Nessuno. |
| Authentication/Authorization | Invariata. |
| Validation | Invariata; visualizzazione di testo non attendibile come testo React. |
| Cache | Nessuna modifica alle regole. |
| Configuration/Secrets | Nessuna modifica. |
| Logging/Telemetry | Nessuna modifica. |
| Background Jobs | Nessuna modifica. |
| Deployment/Operations | Normale distribuzione del client pubblico; verificare eventuale aggiornamento PWA. |
| Backward Compatibility | API e contenuti invariati; cambia intenzionalmente la resa dei ritorni a capo e il breakpoint della home. |

## Reuse Opportunities

Riutilizzare la griglia e gli stili Sass locali, i token del tema, il paragrafo
React esistente e i test della route. Non introdurre librerie, markup HTML
interpretato o componenti condivisi.

## Risks

- **Medio — layout:** rapporto e altezza minima possono continuare a forzare
  l'anteprima oltre la traccia; verificare nel browser che i rettangoli non si
  intersechino e che la pagina non abbia overflow orizzontale.
- **Medio — leggibilità:** il crop o testi lunghi possono oscurare CTA e
  pannelli; provare contenuti reali e lunghi, entrambi i temi e zoom 200%.
- **Basso — sicurezza/dati:** il testo potrebbe essere trattato come markup
  nella correzione; mantenere rendering testuale ed esaminare caratteri HTML.
- **Basso — rilascio/cache:** una versione PWA precedente può mostrare ancora
  gli stili vecchi; verificare aggiornamento e distinguere evidenza locale da
  quella distribuita. Nessuna variazione al protocollo cache.

## Technical Debt

La possibile interazione fra rapporto dell'anteprima e altezza minima va
confermata; non ampliare l'intervento ad altre griglie o al sistema di design.
L'assenza di prove visive browser recenti nella documentazione è un limite
di evidenza, non autorizza un'infrastruttura di test nuova.

## Implementation Delivered

- Home: il riquadro featured ora può restringersi alla propria traccia e la
  regione home impila featured e pannelli laterali sotto 1024px.
- Prenotazioni: il paragrafo della descrizione ha una classe dedicata e
  conserva gli a capo via CSS, mantenendo il rendering testuale sicuro.
- Documentazione responsive aggiornata in DESIGN e public experience.
- Test di regressione aggiunto per newline e rendering testuale della
  descrizione.

## Testing Strategy

- **Browser:** non eseguito in questo turno. Verificare 1400, 1200, 1024, 1023,
  1000, 768, 760, 480 e 320 px;
  rilevare anteprima e pannelli separati da almeno il gap a 1024 px e oltre,
  ordine verticale sotto 1024 px, larghezza anteprima pari alla traccia
  disponibile e assenza di overflow orizzontale. Includere tema chiaro e scuro,
  zoom 200%, titolo lungo e caso senza contenuto in evidenza. Conservare
  screenshot significativi a 1400, 1024, 1023, 768 e 320 px.
- **Descrizione:** provare righe multiple, riga vuota, ritorni CRLF, parola
  lunga e caratteri che sembrano HTML; verificare a capo visibili, wrapping,
  testo non interpretato e nessuna influenza su fuso orario o altri paragrafi.
- **Component:** usare i test Vitest esistenti per contenuto e comportamento
  rilevante; jsdom non dimostra geometria o resa visiva.
- **Build:** test mirati e build del client pubblico eseguiti con esito positivo.
  Unit, integrazione API, contratti, migrazione e sicurezza autenticazione non
  richiedono nuove suite per sole modifiche di presentazione.
- **End-to-end:** controllare CTA e link della home e la pagina prenotazioni
  nel browser; documentare browser e dispositivi realmente verificati.

## Migration And Rollback

Nessuna migrazione MongoDB, SQLite, contratti, autenticazione, cache o
configurazione: i dati restano identici. Distribuire il client come di
consueto; monitorare resa e aggiornamento della PWA. Il rollback consiste nel
ripristinare la precedente versione client, senza conversioni dati.

## Open Questions

Nessuna bloccante: 1024 px è una scelta ragionevole per «circa 1000» e può
essere rivista se la verifica visiva mostra che il contenuto non entra.
