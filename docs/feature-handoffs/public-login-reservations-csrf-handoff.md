# Login pubblico: prenotazioni e CSRF

## Outcome

Lo storico non viene più montato nel login e compare solo nel ramo verificato
del profilo. Le mutazioni che inviano già un token CSRF esplicito non vengono
ripetute automaticamente dopo `csrf_invalid`; il retry gestito dal trasporto
resta limitato a uno per le altre mutazioni. La UI e la ripetizione client
superflua sono corrette localmente senza indebolire CSRF.

Il login in produzione può ancora restituire `csrf_invalid`: i dati disponibili
non dimostrano se il cookie cross-site venga accettato/inviato né se l'artefatto
distribuito corrisponda al codice corrente. Non dichiarare risolto il blocco
operativo finché il browser reale non prova il flusso.

## Current Evidence

- Il percorso `account/login` monta `Login` e `account/profile` monta `Profile`
  in [config.tsx](../../frontend/morwalpizvideo.client/src/routes/config.tsx).
  Prima del fix, `Login` montava incondizionatamente `ReservationHistory`,
  che effettuava subito la chiamata privata e mostrava il titolo anche su errore:
  [Components.tsx](../../frontend/morwalpizvideo.client/src/routes/account/Components.tsx),
  [ReservationHistory.tsx](../../frontend/morwalpizvideo.client/src/routes/account/ReservationHistory.tsx).
  `Profile` verifica sessione e caricamento; la pagina evento indirizza già al
  profilo per gestire le risposte:
  [Component.tsx](../../frontend/morwalpizvideo.client/src/routes/reservations/Component.tsx).
- Il servizio di login ottiene un token con GET no-store e lo invia nel
  successivo POST con credenziali:
  [publicAccountService.ts](../../frontend/fe-packages/services/src/publicAccountService.ts).
  La normalizzazione del percorso esclude login e registrazione
  dall'iniezione automatica di un secondo token.
- Il controller richiede corrispondenza tra cookie e header prima di
  verificare le credenziali; emette il cookie CSRF se non presente e altrimenti
  restituisce il valore già presente:
  [PublicAccountController.cs](../../MorWalPizVideo.ServerAPI/Controllers/PublicAccountController.cs),
  [PublicAccountAuthentication.cs](../../MorWalPizVideo.MvcHelpers/Authentication/PublicAccountAuthentication.cs).
  I cookie sono HttpOnly, in produzione Secure e SameSite=None; la policy
  account ammette esplicitamente le origini pubbliche con credenziali:
  [Program.cs](../../MorWalPizVideo.ServerAPI/Program.cs).
- Prima del fix, su `403 csrf_invalid` il trasporto effettuava un rinnovo e una
  ripetizione anche quando la chiamata forniva già un token esplicito:
  [apiTransport.ts](../../frontend/fe-packages/services/src/apiTransport.ts).
  Questo spiegava l'alternanza singola GET csrf / POST sessions aggiuntiva
  dentro ogni submit; non un loop interno. Il retry non corregge un cookie
  mancante o bloccato.
- La documentazione riporta frontend Aruba e chiamata diretta all'host Azure,
  senza proxy pubblico di produzione:
  [deployment.md](../architecture/deployment.md). Si tratta di origine e sito
  differenti: il blocco dei cookie di terze parti è una spiegazione plausibile,
  non verificata. Anche cookie non accettati/inviati, token non corrispondenti,
  risposte riutilizzate, richieste contemporanee e versione distribuita diversa
  vanno distinti con evidenza browser. Le prove in-process di
  [PublicAccountEndpointTests.cs](../../MorWalPizVideo.BackOffice.Tests/Features/PublicAccountEndpointTests.cs)
  non riproducono le politiche cookie del browser.

## Implementation Results

- `Login` non monta più `ReservationHistory`.
- `Profile` monta lo storico solo dopo che la sessione risulta autenticata e
  il profilo è disponibile; loading, anonimo, sessione non verificabile e
  logout non lasciano visibile lo storico.
- Il trasporto disabilita il retry CSRF automatico quando il chiamante fornisce
  `X-CSRF-TOKEN` esplicitamente. Il rinnovo e retry generici restano invariati
  per le mutazioni che usano il token gestito dal trasporto e terminano dopo
  un solo retry anche se il secondo 403 persiste.
- Non sono stati cambiati backend, CORS, cookie, host, proxy o deployment.
  Cookie terzi rifiutati e release skew rimangono ipotesi da provare; il blocco
  login in produzione può pertanto persistere.
- UI: 8 test focalizzati passati: 6 `Components`, 2 `ReservationHistory`.
  Servizi: 23 test passati: 14 `apiTransport`, 9 `publicAccountService`,
  inclusi il login con sequenza CSRF/POST senza retry, retry generico e 403
  persistente limitato a due POST. Build servizi e build client passate.
  Screenshot browser
  non disponibile: la CLI Impeccable non ha trovato Chrome/Chromium/Edge/Brave.
- Avvisi della build: script `/env-config.js` non è bundlato senza
  `type="module"`, chunk client oltre 500 kB e database Browserslist datato;
  la build ha comunque completato.

## Proposed Design

1. **Completato:** spostato lo storico nel ramo autenticato di `Profile`.
   L'autorizzazione server resta l'autorità; caricamento, paginazione, modifica
   e gestione errori sono invariati.
2. **Parzialmente completato:** eliminata la ripetizione per chiamate con token
   esplicito e coperto il limite di un retry per quelle che lo gestiscono nel
   trasporto. Diagnosticare il CSRF reale prima di selezionare una correzione
   infrastrutturale: verificare
   origine e versione del bundle/API, stato della risposta GET csrf,
   accettazione del Set-Cookie e presenza del cookie e dell'header sul POST,
   oltre alla corrispondenza locale senza registrare i valori. Controllare
   richieste concorrenti e motivo browser del blocco. Non condividere HAR
   contenenti cookie, header, password o dati personali.
3. Se il problema è il blocco cross-site, la soluzione richiede una decisione
   operativa su un endpoint first-party sicuro, ad esempio un proxy sotto
   `morwalpiz.com` oppure un'origine API same-site sotto un dominio controllato.
   La disponibilità su Aruba, DNS/TLS, routing, proxy e scelta del confine
   sono da confermare; non presentare il proxy nginx Workshop come distribuito
   sul sito pubblico. Valutare impatto su sessioni host-only esistenti,
   cache, forwarding, CORS e tutte le chiamate account prima della migrazione.
   Se invece cookie e header sono presenti ma differiscono, correggere il
   responsabile dimostrato, inclusa l'eventuale concorrenza di bootstrap.
4. **Completato localmente:** non ripetere mutazioni con token CSRF esplicito;
   il retry per token del trasporto è limitato a uno e si ferma sul secondo 403.
   La correzione non rimuove CSRF, non allarga CORS, non espone sessioni a
   JavaScript e non trasferisce credenziali in localStorage.

Per la superficie UI usare il workflow Impeccable come **raffinamento**
`harden`, non redesign: modalità Operate, verificare gli eventuali
`PRODUCT.md`/`DESIGN.md` esistenti e rispettare lo stile locale. Evidenza minima:
login anonimo e profilo autenticato a larghezze desktop/mobile, heading,
messaggi e controlli accessibili da tastiera.

## Impacted Projects

- `morwalpizvideo.client`: composizione login/profilo e test UI sono stati
  modificati. Il trasporto `@morwalpizvideo/services` è cambiato in modo
  circoscritto alle chiamate con token esplicito. Impatto potenziale su Workshop,
  Booking, interazioni blog, feedback e prenotazioni; Freezer usa un client
  account separato e va verificato se cambia il core condiviso.
- ServerAPI/MvcHelpers e BackOffice.Tests: verifica di cookie, CSRF, CORS e
  test; modifiche solo se necessarie e motivate dalle prove.
- Aruba, DNS/TLS ed eventualmente gateway/API: impatto condizionato al
  risultato della diagnosi e alla fattibilità first-party. Nessuna modifica
  a database, altri client o distribuzione è attualmente dimostrata necessaria.

## Impacted Files

### Modify

- [Components.tsx](../../frontend/morwalpizvideo.client/src/routes/account/Components.tsx):
  ricollocare lo storico nel profilo autenticato.
- [Components.test.tsx](../../frontend/morwalpizvideo.client/src/routes/account/Components.test.tsx):
  coprire login anonimo, stati sessione del profilo e profilo autenticato.
- [apiTransport.ts](../../frontend/fe-packages/services/src/apiTransport.ts) e
  [apiTransport.test.ts](../../frontend/fe-packages/services/src/apiTransport.test.ts):
  evitare il retry con token esplicito e provare il limite del retry generico.

### Add

- Nessuno previsto. Un eventuale componente o test browser aggiuntivo deve
  seguire la sede già adottata dal progetto e solo coprire il flusso reale.

### Generated/Migration

- Nessuno previsto; non sono richieste migrazioni MongoDB o SQLite.

### Documentation

- Aggiornare questo handoff con causa provata, file modificati, risultati e
  rischi. Se cambia la topologia, aggiornare
  [deployment.md](../architecture/deployment.md),
  [frontend.md](../architecture/frontend.md) e gli ADR
  [ADR-010](../architecture/adr/ADR-010-domain-and-cors.md) /
  [ADR-018](../architecture/adr/ADR-018-public-account-boundary.md) appropriati.

### Verify Only

- [ReservationHistory.test.tsx](../../frontend/morwalpizvideo.client/src/routes/account/ReservationHistory.test.tsx),
  [apiTransport.test.ts](../../frontend/fe-packages/services/src/apiTransport.test.ts),
  [publicAccountService.test.ts](../../frontend/fe-packages/services/src/publicAccountService.test.ts)
  e test endpoint ServerAPI sopra indicati.
- [account.tsx](../../frontend/morwalpizvideo.client/src/routes/layout/account.tsx),
  [reservationService.ts](../../frontend/fe-packages/services/src/reservationService.ts),
  configurazione e artefatti effettivamente distribuiti.

## Impact Matrix

| Area | Impatto |
| --- | --- |
| Backend/API | Nessun cambiamento previsto prima della diagnosi; mantenere doppio controllo CSRF e autorizzazione. |
| Frontend/UI | Storico solo nel profilo verificato; nessun redesign. |
| Database/Data | Nessuna modifica o backfill. Dati privati rimangono filtrati dal server. |
| Contracts/Models | Nessuna modifica prevista. |
| Authentication/Authorization | Preservare cookie HttpOnly, revoca e verifica sessione server; possibile cambio di host cookie solo se approvato. |
| Validation | Testare header/cookie assenti o diversi e gestione sessione non verificabile. |
| Cache | CSRF/sessione/profilo restano no-store, anche attraverso eventuali proxy; non condividere risposte private. |
| Configuration/Secrets | Configurazione origine solo se necessaria; nessun segreto o valore di token nei log. |
| Logging/Telemetry | Diagnostica limitata a stato, origine, presenza e motivo blocco, senza valori. |
| Background Jobs | Non applicabile. |
| Deployment/Operations | Verificare artefatti effettivi e capacità Aruba/DNS/TLS; un proxy è eventuale lavoro infrastrutturale, non una proprietà già esistente. |
| Backward Compatibility | Conservare altri consumer; eventuale cambio origine non trasferisce i cookie host-only. |

## Reuse Opportunities

Riutilizzare provider di sessione, `Profile`, `ReservationHistory`, client
account, validazione CSRF server, policy CORS e test esistenti. La configurazione
proxy Workshop è solo un precedente architetturale, non una configurazione
automaticamente applicabile ad Aruba.

## Risks

- **Alto — login bloccato:** cookie third-party rifiutati o percorso diverso
  dal previsto; mitigare con diagnostica reale e verifica browser a cookie
  terzi bloccati, non con mock fetch.
- **Alto — sicurezza/privacy:** proxy o cache potrebbero esporre cookie o
  risposte private; verificare TLS, confine host, no-store, CORS e assenza di
  segreti nei log.
- **Medio — compatibilità:** una nuova origine non eredita automaticamente
  cookie host-only; provare login, ripristino sessione e logout dopo il cambio.
- **Medio — retry/concorrenza:** più richieste possono invalidare il
  bootstrap o consumare il rate limit; testare concorrenza e numero esatto
  di POST, compreso 403 persistente.
- **Basso — UX:** sessione non verificata o logout potrebbero lasciare visibili
  dati; verificare smontaggio e assenza di chiamate anonime.

## Technical Debt

La duplicazione tra acquisizione CSRF esplicita e cache del trasporto è un
potenziale punto di deriva, non una causa dimostrata del caso. Evitare
refactoring generale salvo evidenza necessaria alla correzione. La verifica
operativa browser/origine del login pubblico è già un gate aperto in
[accounts-and-channels.md](../features/accounts-and-channels.md).

## Implementation Roadmap

1. **Raccolta residua:** ottenere evidenza browser redatta e distinguere cookie
   bloccato, mismatch, cache, concorrenza e release skew. Non effettuare login
   con credenziali reali senza autorizzazione e account di prova.
2. **Completato localmente:** storico solo nel ramo autenticato; CSRF esplicito
   senza ripetizione, con test e build focalizzati passati.
3. Applicare una ulteriore correzione CSRF solo se coerente con causa
   dimostrata; se serve cambiare topologia, concordare prima operatore,
   fattibilità e configurazione. Mantenere invarianti di sicurezza e
   compatibilità.
4. **Verifica residua:** prova browser reale su origine distribuita; aggiornare
   questo documento con la causa effettiva. Aggiornare ADR solo se confini o
   topologia cambiano.

Fermarsi alla correzione e alla verifica dei due problemi. Una revisione
indipendente è opportuna se si modifica l'origine o il trasporto condiviso,
per via dell'impatto su autenticazione e più applicazioni; la decide l'utente.

## Testing Strategy

- Component: login anonimo senza titolo e senza chiamata history; profilo in
  loading/anonimo/errore senza history; profilo autenticato con history;
  logout smonta la sezione; mantenere test di paginazione e modifica.
- Service: copertura locale dimostra che un token esplicito evita il retry e
  che un 403 persistente con token gestito produce al massimo due POST. La
  sequenza browser CSRF/login, cookie/header effettivi e il motivo del 403
  restano da verificare su origine reale. Preservare header corretto e
  isolamento credenziali.
- Integration/security: endpoint rifiuta cookie/header assenti o diversi,
  accetta coppia valida, mantiene CORS esatto e no-store; nessuna esposizione
  di prenotazioni anonime. Verificare altri consumer del core se modificato.
- E2E: browser reale su origine distribuita con account di prova e cookie
  third-party bloccati; verificare bootstrap, POST, sessione, profilo, reload
  e logout, più errore credenziali e 403 persistente. Nessuna prova mock è
  sostituto dell'evidenza reale.
- Migrazione dati: non applicabile; se cambia origine, verificare invece
  continuità/nuova autenticazione delle sessioni e rollback.

## Migration And Rollback

Non sono previste migrazioni dati o modifiche ai contratti. Distribuire UI e
trasporto testati; per un cambio host predisporre DNS/TLS e routing, verificare
cache e sessioni prima di spostare il traffico. Mantenere disponibile
il percorso precedente come rollback controllato, ricordando che può ripristinare
il difetto cookie; preferire forward-fix. Non cancellare dati o disabilitare
CSRF, autorizzazione e pulizia prenotazioni.

## Open Questions

- Il browser segnala esplicitamente blocco del cookie? Il POST contiene il
  cookie CSRF corrispondente all'header? Quali revisioni sono distribuite?
- Aruba consente un proxy sicuro sul dominio pubblico oppure serve un'origine
  API same-site controllata? Quali DNS/TLS e rollout sono disponibili?
- È disponibile un account di prova autorizzato per verificare il flusso
  reale senza trattare credenziali personali?
