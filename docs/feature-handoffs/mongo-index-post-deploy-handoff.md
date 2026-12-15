# Indici MongoDB BackOffice dopo il deploy

Stato: completato nel sorgente e verificato con test mirati. Il deploy reale e
la configurazione GitHub/Azure restano verifiche operative successive.

## Outcome

L'inizializzazione del manifest MongoDB condiviso è stata spostata dallo
startup BackOffice al POST `/api/mongoindexes/initialize`, protetto da API key
e scope `mongoindexes.initialize`. Il workflow GitHub chiama l'endpoint dopo
il deploy ZIP; gli esiti sono restituiti al chiamante e gli errori non
generano più feedback né interrompono la pipeline.

Assunzioni: il comportamento richiesto riguarda l'intero manifest condiviso
oggi inizializzato da BackOffice, non il database separato FreezerAnalysis.
La soppressione del feedback riguarda anche l'apply manuale degli indici, ma
non le altre diagnostiche. Le API key devono essere conservate come GitHub
secret, non come variabile GitHub non cifrata.

## Implementation Evidence

- [MongoIndexInitializationService](../../MorWalPizVideo.BackOffice/Services/MongoIndexInitializationService.cs)
  tenta apply e audit per ogni voce, continua dopo gli errori e restituisce
  conteggi, risultati per indice e messaggi delle eccezioni interne. Le
  diagnostiche non includono stack trace; i log riportano messaggi e contesto
  strutturato.
- [MongoIndexOperationsService](../../MorWalPizVideo.BackOffice/Services/MongoIndexOperationsService.cs)
  contiene il manifest eseguibile, audit, apply e una distinta allowlist di
  rimozione. L'apply verifica prima gli indici esistenti e può interrompersi
  al primo errore; il servizio di inizializzazione applica quindi un indice
  alla volta e audita dopo ogni tentativo. Non rimuove né sostituisce indici.
  Per la voce short link accetta in audit/apply il nome legacy
  `ux_shortlinks_code_ci` solo se tutte le opzioni e le chiavi attese
  corrispondono; così evita di creare un secondo indice equivalente. La
  rimozione legacy continua a richiedere l'indice sostitutivo col nome canonico.
  Il manifest include anche `reservationevents_calendar_id_sort`, l'indice
  composto ascendente su `calendarEventId` e `_id` per il paging prenotazioni;
  il normale initialize post-deploy lo tenterà al prossimo deploy BackOffice.
- [MongoIndexesController](../../MorWalPizVideo.BackOffice/Controllers/MongoIndexesController.cs)
  espone audit, apply e remove esistenti più initialize con `[ApiKeyAuth]` e
  verifica dello scope dedicato. Initialize restituisce 200 solo se ogni
  indice è verificato e 500 con esiti parziali in caso contrario; in mock
  mode risponde 503. L'apply manuale non crea più feedback per gli errori.
- [ApiKeyAuthenticationHandler](../../MorWalPizVideo.BackOffice/Authentication/ApiKeyAuthenticationHandler.cs)
  valida chiave, stato, scadenza, eventuale whitelist IP e rate limit e
  trasforma gli scope in claim. Gli endpoint indici esistenti non verificano
  uno scope: una qualsiasi API key valida può già accedervi. Il controllo
  puntuale di uno scope è usato, ad esempio, da
  [SocialAssetsController](../../MorWalPizVideo.BackOffice/Controllers/SocialAssetsController.cs).
- [deploy-backoffice-api.yml](../../.github/workflows/deploy-backoffice-api.yml)
  attende `/health/ready` fino a cinque minuti, invia un singolo POST HTTPS
  dopo il deploy ZIP e legge la chiave dal GitHub environment secret
  `MONGO_INDEX_INITIALIZATION_API_KEY`. Secret mancante, readiness timeout,
  errore HTTP/rete o indici non verificati producono warning e summary senza
  fallire la pipeline. Per gli errori il summary include la risposta JSON
  completa dell'endpoint e, in caso di esito verificato con warning, le voci
  diagnostiche interessate; gli errori di rete curl sono visibili nei log. Le
  diagnostiche possono esporre dettagli interni: proteggere l'accesso al
  summary GitHub. La chiamata non segue redirect e ha timeout di cinque
  minuti. URL, secret e deploy reale non sono verificati dal sorgente.
- [ADR-034](../architecture/adr/ADR-034-post-deploy-mongo-index-initialization.md)
  definisce la policy attuale e supersede ADR-029 sul momento di inizializzazione.
  La
  [guida operativa](../architecture/operations/mongo-index-audits/README.md)
  documenta contratti e salvaguardie. I test
  [MongoIndexOperationsTests](../../MorWalPizVideo.BackOffice.Tests/Features/MongoIndexOperationsTests.cs)
  coprono il manifest, prosecuzione dopo errore, auditing successivo,
  autorizzazione, esiti parziali e mock non disponibile.
- [ADR-033](../architecture/adr/ADR-033-feedback-report-ai-github-triage.md)
  documenta anche diagnostiche ServerAPI indipendenti. I record storici degli
  indici sono mostrati dalla UI feedback e non richiedono cancellazione.
- Validazione completata: build Release del progetto test riuscita; tutti i 42
  `MongoIndexOperationsTests` passati. Il build segnala anche advisory ImageSharp
  e warning di dipendenze/nullabilità non causati da questa modifica.
  L'esito del workflow e l'indice live restano da verificare al prossimo deploy.

## Implemented Design

1. Aggiungere `POST /api/mongoindexes/initialize` al controller esistente,
   con autenticazione API key e controllo esplicito dello scope dedicato
   `mongoindexes.initialize`. Una chiave senza scope riceve 403, una chiave
   assente o non valida 401. Solo il nuovo endpoint richiede questo scope;
   nessuna modifica implicita ad audit/apply/remove o ai loro chiamanti.
   Creare una chiave dedicata al deploy con tale scope, tramite il normale
   processo di gestione API key. Lo scope protegge il nuovo endpoint, ma non
   restringe l'accesso di quella stessa chiave agli endpoint indici storici:
   questa limitazione preesistente è un rischio esplicito, non una garanzia
   di privilegio minimo.
2. Spostare la logica di orchestrazione dello startup in un servizio scoped
   richiamato dall'endpoint. Per ciascuna voce del manifest sorgente eseguire
   apply e successivo audit, anche se apply fallisce; continuare sulle voci
   successive. Riutilizzare i controlli di definizione e concorrenza esistenti.
   Se l'audit verifica la definizione dopo un errore apply, segnalare l'indice
   verificato con avviso, come oggi. Non eseguire remove, backfill, pulizia o
   selezione di chiavi esterne. Interruzione/cancellazione non equivale a
   verifica: gli indici restanti sono di stato sconosciuto.
3. Restituire JSON con identificativo del tentativo, conteggi verificati,
   falliti e non verificati, e per ogni voce chiave, collezione, nome,
   azione, fase, stato, codice/messaggio diagnostico e messaggi dell'eccezione
   e delle eccezioni interne. Non includere stack trace, credenziali o segreti;
   limitare l'accesso all'endpoint e
   trattare la diagnostica come informazione operativa sensibile.
   Risposta 200 solo se ogni voce è verificata; 500 con risultati parziali se
   almeno una è fallita o non verificata; errori infrastrutturali senza
   risultato completo devono restare errori espliciti. Registrare errori
   strutturati lato server senza segreti. La modalità mock deve restituire
   un errore esplicito di operazione non disponibile, mai un falso successo.
4. Rimuovere la registrazione e l'esecuzione dello startup e interrompere la
   produzione di feedback sia per inizializzazione sia per apply manuale;
   conservare invariati altri feedback, record storici e relativi modelli/UI.
   Eliminare reporter e test dedicati solo se non hanno altri utilizzatori.
5. Dopo il successo dello step di deploy ZIP, nello stesso job, invocare
   l'endpoint una sola volta con la chiave proveniente dal secret GitHub
   dell'ambiente `production`. Rendere il passo non bloccante soltanto per
   questa operazione; non attenuare fallimenti di test, build o deploy.
   Segnalare chiaramente nel riepilogo e nei log gli errori HTTP, i singoli
   fallimenti, il secret mancante, i timeout e gli errori di rete. Il summary
   include la risposta completa dell'endpoint in caso di errore; non stampare
   header o chiavi e proteggere l'accesso ai dettagli diagnostici.
   Il successo della pipeline non dimostra che gli indici siano presenti.
6. Usare un indirizzo HTTPS BackOffice configurato e verificato per
   l'ambiente; convalidare l'host atteso prima di inviare la chiave e non
   inoltrare credenziali su redirect. Attendere la disponibilità del servizio
   con controlli delimitati prima dell'unico POST; impostare timeout espliciti.
   Nessun retry automatico del POST: su timeout o disconnessione l'esito è
   sconosciuto e l'operatore deve eseguire audit prima di riprovare.

Alternativa scartata: chiamare l'apply attuale con una lista statica di chiavi
nel workflow duplica il manifest, richiede manutenzione e perde l'elaborazione
indipendente e la verifica finale di ogni indice.

## Impacted Projects

- **BackOffice .NET 11:** orchestrazione, endpoint, autorizzazione, DI e log.
- **BackOffice.Tests .NET 11:** test del servizio, endpoint, auth e regressioni.
- **GitHub Actions / Azure Web App:** post-deploy ZIP, secret e visibilità
  operativa; immagine pubblicata non è un deploy attivo.
- **Models:** eventuale costante per lo scope, secondo la collocazione delle
  chiavi di autorizzazione esistente; nessun cambiamento ai dati feedback.
- **Domain, Contracts, ServerAPI, ShortLinks, frontend, AppHost,
  FreezerAnalysis e tool standalone:** verifica dei confini; nessuna modifica
  prevista.

## Impacted Files

### Application And Tests

- [MongoIndexInitializationService.cs](../../MorWalPizVideo.BackOffice/Services/MongoIndexInitializationService.cs):
  added scoped apply/audit orchestration and safe per-index results.
- [MongoIndexesController.cs](../../MorWalPizVideo.BackOffice/Controllers/MongoIndexesController.cs):
  added scope-protected initialize route; removed feedback from manual apply;
  made Mongo operations explicitly unavailable in mock mode.
- [Program.cs](../../MorWalPizVideo.BackOffice/Program.cs):
  registered the scoped initializer and removed automatic startup and feedback
  reporter registrations.
- [AuthorizationKeys.cs](../../MorWalPizVideo.Models/Constraints/AuthorizationKeys.cs):
  added the dedicated API-key scope.
- [MongoIndexOperationsTests.cs](../../MorWalPizVideo.BackOffice.Tests/Features/MongoIndexOperationsTests.cs):
  covers complete-manifest attempts, apply/audit failure recovery, authorization,
  partial results and mock unavailability.
- [deploy-backoffice-api.yml](../../.github/workflows/deploy-backoffice-api.yml):
  added a post-ZIP-deploy readiness wait and one non-blocking API invocation.

### Removed

- The unregistered-at-runtime startup implementation and Mongo-index feedback
  reporter were removed, together with the obsolete
  `MongoIndexFeedbackReporterTests` test file. Historical feedback records and
  other diagnostic capture remain untouched.

### Documentation

- Added [ADR-034](../architecture/adr/ADR-034-post-deploy-mongo-index-initialization.md)
  and updated [backend.md](../architecture/backend.md),
  [deployment.md](../architecture/deployment.md),
  [security.md](../architecture/security.md),
  [mongo-operations.md](../architecture/mongo-operations.md),
  [README operazioni indici](../architecture/operations/mongo-index-audits/README.md),
  ADR indices and the prior startup/diagnostics handoffs.
- No migration, generated file, frontend, or client change.

## Impact Matrix

| Area | Impatto |
| --- | --- |
| Backend/API | Nuovo POST per manifest completo, risposta verificabile; startup non avvia più lavoro indici. |
| Frontend/UI | Nessuno; i feedback storici restano leggibili. |
| Database/Data | Creazione additiva di indici e collezioni come prima; nessuna cancellazione/backfill. Unique e TTL hanno effetti reali sui dati. |
| Contracts/Models | Nuovo contratto operativo di risposta; nessun cambiamento a contratti pubblici o modello feedback. |
| Authentication/Authorization | API key esistente più scope dedicato sul nuovo endpoint; limitazioni degli endpoint storici rimangono. |
| Validation | Controllare scope, stato per ogni voce e configurazione; fallimenti parziali mai mascherati. |
| Cache | Non applicabile: nessuna modifica ai dati applicativi o tag cache. |
| Configuration/Secrets | Secret GitHub di environment, URL HTTPS verificato e gestione rotazione; nessuna chiave nel repository. |
| Logging/Telemetry | Errori strutturati e riepilogo GitHub con messaggi diagnostici provider, senza stack trace; niente nuovi feedback indici. |
| Background Jobs | Hosted service indici eliminato; nessun nuovo job o retry persistente. |
| Deployment/Operations | Solo dopo deploy ZIP riuscito; errore operazione non blocca il workflow. Deploy esterni a GitHub richiedono chiamata operatore. |
| Backward Compatibility | Audit/apply/remove conservano richieste e risposte; apply non genera più feedback. Nuovo percorso non richiede modifiche client. |

## Reuse Opportunities

Riutilizzare manifest e servizi di audit/apply, autenticazione API key, claim di
scope e modello di verifica puntuale esistente; mantenere i fixture e la
copertura degli indici. Evitare duplicazione di chiavi nel workflow e
riutilizzo della procedura di rimozione.

## Risks

| Livello | Causa e superficie | Mitigazione e segnale |
| --- | --- | --- |
| Alto | Indici unique mancanti possono consentire duplicati; TTL può cancellare documenti già scaduti. | Backup, audit duplicati e verifica TTL; risposta e audit post-operazione documentati. |
| Alto | Qualsiasi API key valida raggiunge oggi apply/remove; quella CI non è limitata a initialize. | Chiave dedicata, secret protetto, rotazione e visibilità; regressione prova lo scope del nuovo endpoint. Hardening degli endpoint storici richiede decisione separata. |
| Alto | Errore ignorato dalla pipeline, deploy manuale o chiamata a istanza vecchia possono lasciare indici mancanti. | Warning e riepilogo espliciti, verifica host/versione e audit reale; il verde del workflow non è prova di successo. |
| Medio | POST lungo può superare timeout di GitHub, proxy o Azure; stato dopo disconnessione incerto. | Timeout esplicito, nessun retry cieco, audit e retry operatore; qualificare durata con provider reale. Non promettere completamento oltre i limiti dell'hosting. |
| Medio | Chiamate concorrenti o deploy sovrapposti applicano manifest contemporaneamente. | Riutilizzare la gestione dei conflitti e verificare stato finale; evitare lock distribuiti fuori scope. Testare concorrenza. |
| Medio | Credenziale inviata a host errato o diagnostica interna esposta nel summary. | URL HTTPS vincolato all'host approvato, nessun redirect con chiave, secret di environment e accesso ristretto al summary. |
| Medio | API key richiede accesso Mongo per autenticazione; database indisponibile impedisce la risposta dettagliata. | Segnalare errore di rete/auth/server separatamente, nessun falso successo; verificare audit dopo ripristino. |
| Basso | Rimozione del reporter può compromettere altre diagnostiche. | Cercare tutti gli utilizzi, preservare ServerAPI e record storici, test di regressione. |

## Technical Debt

- Accesso non scoped agli endpoint indici esistenti: debito di sicurezza
  preesistente, non bloccante per la modifica richiesta ma rilevante per la
  chiave CI; restringerlo solo con approvazione e analisi compatibilità.
- Durata e limiti effettivi dell'hosting Azure non verificati: qualificazione
  operativa necessaria, non motivo per introdurre automaticamente Hangfire.
- Le classi storiche non registrate e le diagnostiche generiche non sono
  oggetto di pulizia opportunistica.

## Validation Performed And Deferred

- **Passed:** `dotnet test MorWalPizVideo.BackOffice.Tests/MorWalPizVideo.BackOffice.Tests.csproj --configuration Release --no-restore --filter "FullyQualifiedName~MongoIndexOperationsTests" --verbosity minimal` — 31 passed, 0 failed. Verifies that exception and inner-exception messages are returned without stack traces.
- **Passed:** the workflow's existing deployment selection,
  `dotnet test MorWalPizVideo.BackOffice.Tests/MorWalPizVideo.BackOffice.Tests.csproj --configuration Release --no-restore --no-build --filter "Category=TestGroup:BackOffice|Category=TestGroup:Shared|Category=TestGroup:CrossApi" --verbosity minimal`
  — 626 passed, 2 skipped, 0 failed.
- **Warnings:** restore audit emitted existing NU1902/NU1903 advisories for SixLabors.ImageSharp 3.1.12; existing NU1510 package-pruning and test nullable warnings also appeared. No unrelated package or warning cleanup was made.
- **Passed:** focused `Reservation_channel_paging_has_an_exact_compound_sort_index` test — 1 passed, 0 failed; asserts the exact sort-only index definition in the executable manifest.
- **Not run:** full BackOffice test matrix, real Mongo/Cosmos compatibility or index effects, live GitHub workflow, GitHub environment secret provisioning, and Azure deployment. No live database change or production readiness is claimed.
- **Operational acceptance:** configure the `production` environment secret, verify the documented API host and key/scope, and audit actual index state after deployment. The GitHub step's success is not an index-readiness gate.

## Migration And Rollback

Prima del rilascio, predisporre il secret e la chiave nell'ambiente previsto,
verificare URL, database, backup, conflitti unique e conseguenze TTL. Il primo
deploy del nuovo BackOffice elimina lo startup e poi chiama il nuovo endpoint;
durante la finestra tra deploy e verifica gli indici possono mancare. Se la
chiamata fallisce, auditare e correggere manualmente, poi rieseguire in modo
esplicito. Un deploy non GitHub non invoca automaticamente l'endpoint.

Il rollback del codice può ripristinare startup e feedback precedenti; gli
indici già creati rimangono e un'eventuale scadenza TTL non è reversibile
senza backup. In caso di rollback, evitare che il workflow nuovo presuma la
presenza dell'endpoint nel vecchio servizio; segnalare l'errore non bloccante.
Nessuna migrazione Mongo/SQLite, transizione di contratto pubblico, modifica di
cache o migrazione auth è necessaria. Non promettere atomicità: gli indici
creati prima di un errore restano applicati.

## Remaining Deployment Requirements

- Provision `MONGO_INDEX_INITIALIZATION_API_KEY` as a GitHub Actions secret
  for the `production` environment. Do not put the key in a plain GitHub
  variable or repository file.
- Confirm production key provisioning with scope `mongoindexes.initialize`,
  existing API-key validity/expiry and the deployed HTTPS origin before
  depending on the workflow call. Source documents the origin as
  `https://morwalpiz-admin.azurewebsites.net`; deployed bindings are unverified.
- Use a restorable backup and review duplicate risk for unique indexes and
  expiration behavior for TTL indexes before first application.
