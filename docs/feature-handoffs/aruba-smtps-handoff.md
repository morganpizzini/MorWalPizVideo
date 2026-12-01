# Servizio email condiviso e Aruba SMTP con TLS implicito

## Outcome

Usare la configurazione Aruba fornita: `smtps.aruba.it`, porta `465`,
TLS implicito e autenticazione della casella, senza richiedere la porta 587.
BackOffice e Workshop devono riutilizzare le chiavi protette
`PublicAccount:Mail:Smtp`. Nessuna credenziale deve essere copiata nel repository.

Aggiornamento richiesto: un solo servizio applicativo di invio, configurazione
e implementazione SMTP per tutti i flussi attualmente presenti, non soltanto un
helper comune tra due implementazioni. Interpretazione: libreria condivisa nel
Domain, eseguita nei processi esistenti, non un nuovo microservizio HTTP.
Non introdurre autenticazione interservizio, infrastruttura o code aggiuntive.

Stato: implementato e verificato localmente. Il piano sotto resta come contesto
delle decisioni; il record finale descrive il risultato effettivo. Nessuna
credenziale reale, modifica Key Vault o prova di invio da Azure eseguita.

## Current Evidence

- [Domain/NewsletterEmailService.cs](../../MorWalPizVideo.Domain/NewsletterEmailService.cs)
  contiene `NewsletterSmtpOptions` e `SmtpNewsletterEmailService`.
  Il trasporto attuale usa `System.Net.Mail.SmtpClient`, incompatibile con TLS
  implicito sulla porta 465.
- [BackOffice/Program.cs](../../MorWalPizVideo.BackOffice/Program.cs)
  seleziona l'intera sezione `PublicAccount:Mail:Smtp` quando presente,
  altrimenti `Newsletter:Smtp`. Non combina credenziali tra sezioni.
  Il provider Key Vault esistente usa `DefaultAzureCredential`.
- [ServerAPI/Services/AccountMailDelivery.cs](../../MorWalPizVideo.ServerAPI/Services/AccountMailDelivery.cs)
  contiene un secondo trasporto `SmtpClient`, `AccountSmtpSender`. Le opzioni
  account incorporano lo stesso tipo `NewsletterSmtpOptions`.
- [ServerAPI/Program.cs](../../MorWalPizVideo.ServerAPI/Program.cs)
  associa `PublicAccount:Mail` alle opzioni account dopo il caricamento Key Vault.
  La configurazione newsletter ServerAPI resta separata in `Newsletter:Smtp`.
- [EmailHistoryController.cs](../../MorWalPizVideo.BackOffice/Controllers/EmailHistoryController.cs)
  converte `System.Net.Mail.SmtpException` in 502; il test non scrive storico.
- [NewsletterDispatchService.cs](../../MorWalPizVideo.BackOffice/Services/NewsletterDispatchService.cs)
  classifica gli errori SMTP permanenti usando il tipo e lo status esistenti.
  Anche il worker account intercetta esplicitamente `SmtpException`.
- [Domain.csproj](../../MorWalPizVideo.Domain/MorWalPizVideo.Domain.csproj)
  non dichiara MailKit; i due sender verificati non lo utilizzano.
- La ricerca nei sorgenti C# individua due implementazioni SMTP effettive:
  `SmtpNewsletterEmailService` e `AccountSmtpSender`. I chiamanti attuali sono
  newsletter pubblica, campagne, risposte form, test amministrativo e mail
  account Workshop/public-site/travel gestite da ServerAPI. Non sono emersi
  altri trasporti SMTP o adapter SendGrid/Graph nei sorgenti esaminati.
- Il Domain e condiviso anche da MvcHelpers, ShortLinks e FreezerAnalysis.Api;
  queste dipendenze non dimostrano che tali host spediscano email. Non aggiungere
  loro registrazioni o configurazioni senza un chiamante attuale.
- Evidenza operativa fornita dall'utente: Aruba documenta porta 465 con SSL;
  il tentativo su 587 restituisce un errore generico. Nessuna prova diretta di
  rete, credenziali o consegna dal deployment è disponibile.

## Proposed Design

Introdurre nel Domain un unico contratto neutro `IEmailSender`, un solo adapter
SMTP MailKit e una registrazione DI condivisa. Il messaggio neutro deve esprimere
destinatario, oggetto, corpo, formato testo/HTML e Message-Id opzionale; il
risultato rappresenta soltanto l'accettazione SMTP e l'identificativo quando
disponibile. Il mittente proviene esclusivamente dalle opzioni protette:
nessun endpoint puo sceglierlo. Non includere campi o funzionalita non richiesti
come allegati, destinatari multipli o provider intercambiabili.

Conservare le interfacce applicative `INewsletterEmailService` e
`IAccountMailSender` come adapter sottili, senza implementazioni SMTP o binding
propri. Il primo conserva provider key, Message-Id deterministico e risultato;
il secondo conserva template e disponibilita account. Entrambi delegano
all'unico `IEmailSender`. Template, queue, retry e journaling rimangono presso
gli attuali proprietari; non spostare token o costruzione link nel trasporto.

Per limitare il refactor, riutilizzare `NewsletterSmtpOptions` come unico tipo
opzioni SMTP condiviso, pur con nome storico. La registrazione comune seleziona
l'intera sezione `PublicAccount:Mail:Smtp` se presente, altrimenti
`Newsletter:Smtp`, con identica precedenza su BackOffice e ServerAPI. Eseguire
la selezione sulle configurazioni definitive dopo caricamento Key Vault,
senza unire campi tra sezioni. Una sezione condivisa parziale e un errore:
non completarla usando password o mittente legacy.

Rimuovere `Smtp` da `AccountMailOptions` e aggiornare i relativi call site e
test: le opzioni account rimangono proprietarie solo delle origini fidate.
La disponibilita account e la congiunzione della validita delle origini e della
disponibilita del sender condiviso. Lo storico legge il mittente dalle stesse
opzioni risolte dal sender. Non creare copie mutabili delle impostazioni.

La registrazione comune seleziona il sender reale oppure un unico fake di
trasporto in modalita mock. Conservare le superfici di osservazione dei mock
newsletter/account come facade o adapter di test, mantenendo `Sent`, `Messages`,
`Clear`, attese account e idempotenza mock dove attualmente richiesti.
Nessun servizio mock puo essere selezionato al posto del reale in produzione.

Regola di trasporto: con `EnableSsl` attivo e porta 465 usare TLS implicito
fin dall'apertura della connessione; sulle altre porte mantenere STARTTLS
obbligatorio, non opportunistico. Non introdurre rilevamento automatico,
fallback in chiaro o bypass dei certificati. La configurazione Aruba resta
`EnableSsl` attivo. Gli eventuali precedenti scenari esplicitamente non TLS
devono conservare il loro comportamento, senza abilitarli per Aruba.

Il servizio condiviso deve preservare il contratto di errore esistente: normalizzare gli
errori di trasporto MailKit verso `System.Net.Mail.SmtpException`, mantenendo
gli status SMTP disponibili e la causa interna. Non convertire cancellazioni
in errori SMTP. Non rendere pubblico il testo della causa interna o credenziali.
Verificare che gli errori di autenticazione e protocollo siano coperti, senza
aggiungere catture generiche o trasformare un errore in successo.

Usare lo stesso servizio da `SmtpNewsletterEmailService` e `AccountSmtpSender`;
non aggiungere riferimenti tra API. Ogni invio deve avere un proprio client:
il sender account è singleton e non deve condividere una connessione mutabile.
Non ritentare automaticamente un invio dopo una possibile accettazione.

Nessuna nuova chiave: riutilizzare Host, Port, EnableSsl, Username, Password,
From. Le chiavi Key Vault sono `PublicAccount--Mail--Smtp--` seguite dal nome
della proprietà. I valori protetti restano nel vault.

## Impacted Projects

- MorWalPizVideo.Domain: dipendenza MailKit e trasporto condiviso.
- MorWalPizVideo.ServerAPI: adapter account e newsletter usano lo stesso sender,
  opzioni e registrazione. Le origini account restano locali.
- MorWalPizVideo.BackOffice: stessa registrazione condivisa, eliminazione del
  binding e selezione SMTP duplicati.
- MorWalPizVideo.BackOffice.Tests: regressioni di trasporto e comportamento.
- MvcHelpers, ShortLinks e FreezerAnalysis.Api: consumatori diretti del Domain,
  impatto di dipendenza da verificare, nessuna nuova funzionalità.
- Frontend e tool Windows: nessuna modifica funzionale prevista.
- Deployment BackOffice e ServerAPI: nuove dipendenze da pubblicare; accesso
  alla stessa configurazione protetta da verificare su entrambi gli host.

## Impacted Files

### Modify

- `MorWalPizVideo.Domain/MorWalPizVideo.Domain.csproj`: dipendenza MailKit
  stabile e compatibile, versione da verificare durante l'implementazione.
- `MorWalPizVideo.Domain/NewsletterEmailService.cs`: delega al trasporto;
  conservare opzioni, HTML, risultato e Message-Id; mock come facade compatibile.
- `MorWalPizVideo.ServerAPI/Services/AccountMailDelivery.cs`: delega allo
  stesso servizio, eliminare configurazione SMTP duplicata dalle opzioni account,
  aggiornare worker/storico e disponibilita, conservare testo, queue e mock.
- `MorWalPizVideo.BackOffice/Program.cs` e `MorWalPizVideo.ServerAPI/Program.cs`:
  richiamare la stessa registrazione Domain dopo Key Vault, mantenere gli adapter
  di funzionalita e rimuovere binding o selezioni real/mock SMTP duplicati.
- `MorWalPizVideo.ServerAPI/appsettings.json`: rimuovere i placeholder SMTP
  duplicati sotto account, che farebbero risultare sempre presente la sezione
  condivisa impedendo il fallback legacy. I segreti account reali continuano a
  essere letti dalla configurazione protetta senza rinominarli.
- `MorWalPizVideo.BackOffice.Tests/Features/EmailHistoryTests.cs` e
  `PublicAccountMailTests.cs`: regressioni mirate dove pertinenti.

### Add

- Contratto neutro, messaggio/risultato, implementazione SMTP/fake e registrazione
  condivisa nel Domain, vicino al codice email esistente. Raggruppare in pochi
  file coerenti senza nuovo progetto o sottosistema di notifiche.
- Un file di test di trasporto nella cartella `Features` del progetto test,
  se le fixture esistenti non consentono prove di TLS e autenticazione.

### Generated/Migration

Nessuna migrazione dati. Aggiornare solo eventuali lockfile di dipendenze
effettivamente gestiti dal repository.

### Documentation

- `docs/NEWSLETTER.md`, `docs/architecture/backend.md`.
- `docs/architecture/adr/ADR-031-public-account-mail-confirmation.md`: rimuovere
  il vincolo STARTTLS del trasporto precedente, documentare TLS implicito e
  delega al servizio unico.
- `docs/architecture/adr/ADR-011-email-boundary.md`: aggiornare il contesto
  storico al servizio condiviso effettivamente realizzato, senza cambiare
  ownership delle funzionalita o introdurre un provider HTTP.
- Questo handoff e il record `platform-email-history-handoff.md`: esito reale,
  controlli e rischi residui dopo implementazione.

### Verify Only

- `MorWalPizVideo.BackOffice/Controllers/EmailHistoryController.cs`.
- `MorWalPizVideo.BackOffice/Services/NewsletterDispatchService.cs`.
- `MorWalPizVideo.BackOffice/Jobs/CustomFormResponseEmailJob.cs`.
- `MorWalPizVideo.Domain/NewsletterService.cs`.
- `MorWalPizVideo.BackOffice.Tests/Features/NewsletterDeliveryTests.cs`,
  `CustomFormResponseProcessingTests.cs`, `EmailHistoryTestFixture.cs`.
- Workflow di deployment BackOffice/ServerAPI e relativi Dockerfile.

## Impact Matrix

| Area | Impatto |
| --- | --- |
| Backend/API | Nuovo trasporto, contratti HTTP invariati, mantenere 502 per errore SMTP. |
| Frontend/UI | Non applicabile; nessun cambio visivo o workflow Impeccable necessario. |
| Database/Data | Nessun cambio schema o backfill. |
| Contracts/Models | Conservare DTO, opzioni esistenti e risultati dei sender. |
| Authentication/Authorization | Nessun cambio auth applicativa; autenticazione SMTP solo dopo TLS. |
| Validation | Convalidare configurazione necessaria prima della connessione; non imporre requisiti account al test amministrativo. |
| Cache | Non applicabile; nessun nuovo dato in cache o tag. |
| Configuration/Secrets | Unico binding e precedenza su entrambi gli host; stesse chiavi Key Vault, porta 465. |
| Logging/Telemetry | Errori sanitizzati per categoria/status; mai password, body o link account. |
| Background Jobs | Preservare retry, classificazione errori, cancellazione e queue account. |
| Deployment/Operations | Pubblicare MailKit, verificare egress TCP 465 e trust TLS da Azure. |
| Backward Compatibility | Conservare STARTTLS, adapter di funzionalita, precedenza BackOffice e fallback legacy su entrambi gli host. |

## Reuse Opportunities

Riutilizzare `NewsletterSmtpOptions`, i due adapter e le superfici mock esistenti,
`EmailHistoryService`, factory HTTP e test account/newsletter/form.
Centralizzare contratto neutro, binding, invio SMTP e fake di trasporto:
non unificare template, queue o regole di dominio.

## Risks

- High: modifica del tipo di eccezione può alterare retry e soppressione
  newsletter. Mitigazione: adattamento al contratto esistente e regressioni per
  status temporanei/permanenti, autenticazione e cancellazione.
- High: certificati non validi o fallback TLS possono esporre credenziali.
  Mitigazione: validazione standard obbligatoria e nessuna autenticazione prima
  del completamento TLS; test negativo con certificato non attendibile.
- Medium: Azure potrebbe non raggiungere il provider o le credenziali potrebbero
  non essere accettate. Segnale: prova reale dai due host con mailbox controllata;
  il test locale non dimostra l'accessibilità dal deployment.
- Medium: invio accettato seguito da errore può duplicare messaggi se ritentato.
  Conservare semantica corrente e nessun nuovo retry automatico.
- Medium: una versione precedente non può usare TLS implicito. Rollback del
  binario non ripristina l'invio con Aruba; preferire forward-fix.
- Medium: ServerAPI newsletter passa alla sezione condivisa quando presente,
  cambiando intenzionalmente mittente/provider rispetto a eventuali impostazioni
  dedicate. Verificare che tutti i flussi usino il mittente autorizzato prima
  del rollout; controllare opzioni e storico con entrambe le sezioni presenti.
- Medium: estrazione DI puo introdurre dipendenze scoped nel sender account
  singleton. Usare il sender condiviso stateless, singleton-safe, senza
  repository o client SMTP persistente; gate di validazione dello scope DI.
- High, operativo preesistente: una risposta diagnostica pubblica ha esposto
  cookie. Invalidare le credenziali/sessioni esposte e disabilitare la pagina
  sviluppatore sul servizio pubblico; non riprodurre i valori nei documenti.

## Technical Debt

Il guasto `BadImageFormatException` durante formattazione log è distinto dal
vincolo SMTP e non ha causa dimostrata; non tentare correzioni speculative in
questo intervento. Se ricompare, raccogliere diagnostica sanitizzata separata.
La queue account resta best-effort e la consegna newsletter non è exactly-once.
Nessuno di questi aspetti autorizza outbox o redesign del logging.
Il nome `NewsletterSmtpOptions` resta un debito di naming non bloccante:
non aggiungere una migrazione pubblica del tipo per ottenere centralizzazione.

## Implementation Roadmap

1. Registrare la baseline dei test interessati prima del refactor. Definire nel
   Domain contratto neutro, opzioni risolte uniche e registrazione real/mock;
   aggiungere MailKit. Gate: compatibilita e nessun riferimento API-to-API.
2. Implementare l'unico adapter MailKit: TLS implicito porta 465, STARTTLS per
   gli altri scenari TLS, errori compatibili. Gate: handshake e cancellazione.
3. Collegare entrambi i Program alla registrazione comune e convertire i sender
   esistenti in adapter. Rimuovere il binding SMTP account duplicato e aggiornare
   storico/disponibilita. Gate: stesso sender e stesse opzioni per tutti i flussi,
   Message-Id, HTML/plain text, concorrenza e mock preservati.
4. Eseguire i test focalizzati su email history, account mail, newsletter delivery
   e form response; compilare in sequenza evitando output .NET concorrenti.
5. Aggiornare documentazione e ADR con quanto effettivamente implementato.
   Revisione indipendente consigliata: cambio libreria, TLS e contratti di errore
   attraversano invio sincrono e job con retry.
6. Pubblicare entrambi gli host e impostare nel vault host Aruba, porta 465 e TLS
   attivo. Verificare test amministrativo e mail account su casella controllata.
   Fermarsi qui: nessun cambio UI, persistenza, provider o infrastruttura jobs.

## Testing Strategy

- Trasporto: endpoint SMTP locale controllato con TLS implicito; autenticazione
  solo dopo handshake, messaggio effettivamente ricevuto, certificato non valido
  rifiutato, nessun downgrade. Riutilizzare infrastruttura locale se disponibile;
  altrimenti fixture minimale nel progetto test, senza servizio esterno.
- Compatibilità: STARTTLS richiesto funziona; server privo di STARTTLS viene
  rifiutato, senza riprovare in chiaro.
- Contratti di errore: status SMTP 4xx/5xx, autenticazione fallita e errore di rete
  restano osservabili dai chiamanti previsti; cancellazione preservata.
- Centralizzazione: usando le factory dei due host, verificare che account,
  newsletter, form e test-send arrivino allo stesso contratto/fake neutro.
  Provare sezioni condivisa/legacy entrambe presenti, solo legacy e condivisa
  parziale. Assicurare stessa selezione su entrambi gli host senza mix di valori.
- Verificare il lifetime singleton-safe, la disponibilita account con origini
  invalide o SMTP indisponibile e il mittente nello storico uguale a quello
  realmente usato dal trasporto. Nessun doppio record storico dal nuovo sender.
- Behavior/API: errore test-send restituisce 502; successo non scrive storico,
  mantiene autorizzazione e CSRF. Sender account conserva template e disponibilità.
- Jobs: mantenere retry/soppressione, storico post-tentativo e form acknowledgements.
- Dati/migrazioni/frontend: non applicabile, nessuna variazione.
- End-to-end: test dal BackOffice Azure e conferma/reset Workshop con destinatario
  controllato. Distinguere accettazione SMTP da ricezione in casella. Non usare
  password o token reali nei test automatici.

## Migration And Rollback

Nessuna migrazione MongoDB/SQLite, API, cache o auth. Nessuna nuova chiave di
configurazione. Distribuire i binari compatibili prima di attivare porta 465;
le vecchie istanze non supportano tale configurazione e vanno drenate.
Non cancellare le sezioni legacy durante questo intervento.
Il passaggio newsletter ServerAPI alla configurazione condivisa e intenzionale:
non rimuovere quella legacy e non rinominare i segreti durante il rollout.
Le versioni miste possono selezionare provider diversi finche non vengono drenate.

Monitorare errori SMTP sanitizzati, esiti queue e un invio controllato per host.
Un rollback al trasporto precedente può lasciare l'invio indisponibile perché
Aruba non offre una modalità STARTTLS verificata. Non disabilitare TLS per
aggirare il problema: mantenere le API e i dati e distribuire una correzione.
Ripristinare configurazioni precedenti soltanto se note e funzionanti.

## Open Questions

Nessuna decisione architetturale bloccante. Accessibilità TCP 465, validità delle
credenziali, autorizzazione del mittente e consegna reale restano verifiche di
rilascio, non prerequisiti per cambiare il trasporto.
L'interpretazione e un servizio condiviso in libreria, non un processo remoto
unico: un microservizio email richiederebbe una decisione separata su sicurezza,
disponibilita, retry e distribuzione.

## Implementation Record

- `MorWalPizVideo.Domain/EmailSender.cs`: unico contratto neutro, messaggio e
  risultato, registrazione/configurazione, MailKit sender singleton stateless
  e fake condiviso. Client distinto per invio, certificati verificati per default,
  TLS implicito su 465, STARTTLS obbligatorio per gli altri scenari TLS.
  Mantiene la modalita legacy esplicitamente non TLS e l'invio SMTP anonimo
  quando entrambe le credenziali sono assenti; account richiede ancora TLS
  autenticato. Nessun fallback di sicurezza.
- `MorWalPizVideo.Domain/MorWalPizVideo.Domain.csproj`: MailKit 5.0.0.
- `MorWalPizVideo.Domain/NewsletterEmailService.cs`: adapter newsletter e
  facade mock delegano al sender condiviso, mantenendo identificativi e
  osservabilita/idempotenza del mock.
- `MorWalPizVideo.ServerAPI/Services/AccountMailDelivery.cs`: adapter account e
  mock delegano allo stesso sender; rimosso SMTP dalle opzioni account,
  conservando origini e requisito TLS autenticato. Worker e storico leggono
  il mittente dalle opzioni SMTP condivise.
- Entrambi i `Program.cs` usano `AddEmailDelivery` dopo il provider Key Vault.
  ServerAPI registra le facade mock solo in modalita mock.
- `MorWalPizVideo.ServerAPI/appsettings.json`: rimossi soltanto i placeholder
  SMTP account duplicati, per rendere possibile la selezione legacy coerente.
- `EmailSenderTests.cs`: conversazioni SMTP isolate su porte loopback effimere,
  per TLS implicito/STARTTLS con autenticazione successiva a TLS, rifiuto
  certificato non attendibile, assenza di downgrade, errori autenticazione,
  status 450/550, timeout e cancellazione durante handshake. La fixture di successo
  accetta esclusivamente il certificato effimero di test; il sender di produzione
  non installa callback di validazione. Nessuna modifica al trust store globale.
  Verificati MIME, Message-Id con provider key esistente, binding e lifetime DI.
- `EmailHistoryTests.cs`: stesse sei opzioni risolte dalle due factory host
  e test-send osservato nel fake neutro senza scrivere storico.
- `PublicAccountMailTests.cs`: conferma account osservata nello stesso fake e
  call site aggiornati; test preesistenti di queue/worker restano validi.
- Aggiornati newsletter, architettura backend, ADR-011, ADR-031 e handoff
  email history. Nessun cambio a DTO, route, auth, database, cache o UI.

### Validation

Baseline prima delle modifiche: Release build riuscita; filtro sui test email
history, public account mail, newsletter delivery e custom form response:
28 passati, 2 Mongo saltati.

Comandi finali, dalla root repository:

```bash
dotnet build MorWalPizVideo.BackOffice.Tests/MorWalPizVideo.BackOffice.Tests.csproj -c Release --no-restore -m:1 -p:BuildInParallel=false --verbosity quiet
dotnet test MorWalPizVideo.BackOffice.Tests/MorWalPizVideo.BackOffice.Tests.csproj -c Release --no-restore --no-build --filter 'FullyQualifiedName~EmailSenderTests|FullyQualifiedName~EmailHistory|FullyQualifiedName~PublicAccountMail|FullyQualifiedName~NewsletterDelivery|FullyQualifiedName~CustomFormResponseProcessing' --logger 'console;verbosity=normal'
```

Risultato: build riuscita, 41 test passati e 2 Mongo saltati. Restano warning
preesistenti su dipendenze/nullable; nessun tentativo di correggerli fuori scope.
Ripristinate le dipendenze dopo aggiornamento del manifest. Nessuna suite ampia,
build completa della soluzione o controllo di formattazione ripetuto: demandati
alla validazione automatica successiva secondo il budget concordato.

Il test di cancellazione ha rilevato che MailKit incapsula la cancellazione TLS
in `SslHandshakeException`: il sender la riconverte in `OperationCanceledException`
quando il token richiesto risulta annullato. Gli altri errori noti sono adattati
al contratto SMTP senza esporre il testo interno del provider. Non viene eseguito
QUIT dopo l'accettazione: la connessione e rilasciata senza introdurre un errore
post-accettazione che attiverebbe retry.

### Release Gate

Pubblicare BackOffice e ServerAPI. Configurare il vault condiviso con host Aruba,
porta 465, `EnableSsl=true`, username/password della casella e mittente autorizzato;
le chiavi restano quelle esistenti. Entrambe le identita devono poterle leggere.
Verificare invio amministrativo e conferma/reset account verso una casella
controllata da Azure. Accessibilita rete, credenziali e consegna reale non sono
dimostrate dai test locali. I guasti preesistenti del logger restano separati.

### SMTP diagnostics follow-up

`DevelopmentDiagnosticsController.cs` now injects the same
`IOptions<NewsletterSmtpOptions>` used by the sender. Its configuration response
includes `smtp.host`, `port`, `enableSsl`, `usernameConfigured`,
`passwordConfigured` and `fromConfigured`. Username, password and mailbox
addresses are not returned; no separate SMTP binding or selection was added.
The existing Development + EnableDev gate and route/auth metadata are unchanged.
`docs/architecture/backend.md` documents the response.

`HostSecurityContainmentTests.cs` verifies resolved rather than raw settings,
presence/absence flags, no credential/address disclosure, and environment/flag
gating including Test, Staging and Production. Release build of the BackOffice
test project passed; the focused filter
`FullyQualifiedName~BackOffice_diagnostics|FullyQualifiedName~Diagnostics_require_actual_development_and_flag`
passed all 8 tests with `--configuration Release --no-restore --no-build`.
Broader checks remain delegated to downstream automatic validation. No deployed
request or real SMTP call was made for this diagnostics-only addition.
