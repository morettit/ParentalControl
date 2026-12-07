# Revisione Security e SAST

**Lingue:** [English](SECURITY-REVIEW.en.md) | [Español](SECURITY-REVIEW.es.md) | [Français](SECURITY-REVIEW.fr.md) | Italiano

## Ambito

La revisione SAST valuta esclusivamente il codice sorgente di produzione. I progetti test e le
fixture sotto `src/Tests/` sono esclusi dai risultati, dalla severità e dal conteggio SAST.

## Risultati

| # | Severità | File | Righe | Vulnerabilità | Confidenza |
|---|----------|------|-------|---------------|------------|
| 1 | 🟠 ALTA | src/Windows/WindowsRegistration.cs | 18-21, 62-67, 174-217 | Il binario veniva avviato come SYSTEM o task SYSTEM da una directory modificabile dall'utente. | 8/10 |
| 2 | 🟡 MEDIA | src/Tracking/TrackingWorker.cs | 288-312, 206-285 | La risposta DNS UDP/TCP non era correlata con ID transazione e domanda o validata prima dell'inoltro. | 9/10 |

## Correzioni applicate

1. Installazione sposta l'applicazione in `C:\Program Files\ParentalControl` prima della
   registrazione del servizio o del task.
2. Il forwarding UDP usa una socket connessa per singola query. La risposta viene accettata
   solo dopo il controllo di ID transazione e sezione domanda; in caso contrario viene restituito SERVFAIL.
3. Il forwarding TCP valida l'identità della risposta prima di restituirla al client locale.
4. Sono presenti test DNS per ID corrispondente/diverso, domanda diversa e SERVFAIL.
   I test non costituiscono una vulnerabilità SAST e non sostituiscono la revisione manuale.

## Raccomandazioni residue

- Avviare esclusivamente da directory protetta in `C:\Program Files`.
- Preferire DNS-over-TLS o DNS-over-HTTPS per l'autenticità del trasporto.
- Bloccare DoH pubblici diretti e fallback UDP/53 tramite policy Windows gestita.
- Ripetere la revisione SAST dopo modifiche a installer o listener DNS.
