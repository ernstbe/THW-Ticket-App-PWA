# Plan: Freigabe für Gruppenwechsel (Approval Board) – PWA

Gegenstück: `trudesk-thw/docs/plans/group-transfer-approval.md` (Backend, **zuerst umsetzen**).
Status: umgesetzt (Branch `plan/group-transfer-approval`) · Stand: 24.12.2026

## Ziel

Wer ein Ticket in eine **fremde Gruppe** verschieben will (eine Gruppe, für die er nicht zuständig ist), stellt mit Pflicht-Begründung eine **Übertragungsanfrage**.
Agents/Admins der Zielgruppe genehmigen oder lehnen auf einem **Approval Board** ab.
Die Regeln (wer darf was) entscheidet das Backend. Die PWA bildet sie ab und fängt 400, 403 und 409 sauber ab.

## Entscheidungen (Kurzfassung, Details im Backend-Plan)

- Fremde Gruppe = nicht über Team → Sachgebiet zuständig (**geändert 24.12.2026**, vorher Mitgliedschaft). Der Gruppen-Chip bietet Bearbeitern alle nicht privaten Gruppen an (`GET /groups?scope=transfer`). **Admins** verschieben weiterhin direkt.
- Tickets lassen sich nur in **eigenen Gruppen** erstellen (Admins ausgenommen).
- Begründung ist Pflicht beim Anfragen und beim Ablehnen.
- Pro Ticket ist höchstens eine offene Anfrage erlaubt. Das Ticket bleibt solange in der Quellgruppe und bearbeitbar.
- Beim Genehmigen kann der Approver optional einen neuen Bearbeiter wählen.
- Die Ablehnungsbegründung landet als **interne Notiz**. Der Anfragende sieht sie in seiner Benachrichtigung und im Tab „Ausgehend“.
- Der Anfragende kann eine offene Anfrage **zurückziehen** (nur online). Wird das Ticket geschlossen, zieht das Backend die Anfrage automatisch zurück.
- Nach einer Ablehnung darf man erneut anfragen. Frühere Ablehnungen werden in der Anfrage angezeigt.
- **Offline:** Eine Anfrage darf in die Sync-Queue. Genehmigen und Ablehnen geht **nur online**.
- Das Board zeigt **Eingehend** (ich entscheide) und **Ausgehend** (meine Anfragen mit Status).
- Das Feature gibt es nur im **v2-Modus** (`IsV2`). Im v1-Modus ist es ausgeblendet, und der Gruppenwechsel verhält sich wie bisher.

## Betroffene Stellen (Ist-Zustand)

- `src/THWTicketApp.Web/Pages/TicketDetail.razor`: Gruppen-Chip (`ChipWithMenu T="Group"`, `QuickChangeGroupAsync`, ca. Z. 117), `_groups`
- `src/THWTicketApp.Web/Pages/AddTicket.razor`: Gruppenauswahl
- `src/THWTicketApp.Web/Services/SyncService.cs`: `EnqueueUpdateTicketFieldsAsync(... groupId ...)` (ca. Z. 157), Abarbeitung der Queue, Konflikte
- `src/THWTicketApp.Shared/Services/ITrueDeskApiService.cs` + `TrueDeskApiService`
- `src/THWTicketApp.Shared/Data/PendingAction.cs`, `ConflictType.cs`
- `src/THWTicketApp.Web/Layout/MainLayout.razor`: Navigation
- `Pages/SyncConflicts.razor`, `Pages/Notifications.razor`
- Übersetzungen: Translator / Sprachdateien (`L.T(...)`)

## Umsetzung

### 1. Shared: Modelle und API ✅

- `Models/GroupTransferRequest.cs`: `Id`, `Ticket` (Id, Uid, Subject), `FromGroup`, `ToGroup`, `RequestedBy`, `Reason`, `Status` (`Pending|Approved|Denied|Withdrawn`), `PreviousDenials`, `DecidedBy`, `DecidedAt`, `DecisionComment`, `NewAssignee`, `CreatedAt`. Für Populated-Refs die vorhandenen `TolerantJsonConverters` / `PopulatedRef` nutzen.
- `Models/Responses/GetTransferRequestsResponse.cs`
- `Models/TicketUpdateResult` (oder bestehendes Ergebnis erweitern): unterscheidet „aktualisiert“ (200) von „Anfrage erstellt“ (202 + `TransferRequest`).
- `ITrueDeskApiService`:
  - `RequestGroupTransferAsync(ticketUid, groupId, reason)` → PUT `/tickets/:uid` mit `group` + `groupTransferReason`
  - `GetTransferRequestsAsync(box, status, page, limit)`
  - `GetPendingTransferCountAsync()`
  - `GetTicketTransferRequestAsync(ticketUid)`
  - `ApproveTransferAsync(id, assigneeId?)`
  - `DenyTransferAsync(id, comment)`
  - `WithdrawTransferAsync(id)`
- `Helpers/GroupMembershipHelper.cs`: `IsOwnGroup(group, userId)` und `IsAdmin(session)`. Damit filtert die UI vorab. Das Backend bleibt maßgeblich.

### 2. Ticket-Detail ✅

- Gruppen-Chip:
  - Eigene Gruppe oder Admin → wie bisher direkt
  - Fremde Gruppe → Dialog **„Übertragung anfragen“**: Zielgruppe, Pflichtfeld Begründung, Hinweis „Die Gruppe *X* muss zustimmen“
  - Antwort 202 → Snackbar „Anfrage an *X* gesendet“, Banner anzeigen
- **Banner** im Ticket, solange eine Anfrage offen ist: „Übertragung an *X* angefragt von *Y* am *Datum*“ mit Begründung. Der Gruppen-Chip ist währenddessen deaktiviert, mit Tooltip.
- Bin ich Approver, zeigt das Banner direkt die Buttons **Genehmigen** und **Ablehnen** (dieselben Dialoge wie auf dem Board).
- Bin ich der Anfragende, zeigt das Banner den Button **Zurückziehen** mit Bestätigung. Er funktioniert nur online.
- Der Anfrage-Dialog zeigt frühere Ablehnungen an dieselbe Gruppe an (Begründung, wer, wann), wenn das Backend sie liefert.
- Fehler sauber behandeln: 400 (Begründung fehlt), 409 (schon offen), 403

### 3. Ticket erstellen ✅

~~`AddTicket.razor`: In der Gruppenauswahl stehen nur eigene Gruppen plus die eigene private Gruppe, bei Admins alle.~~ **Zurückgenommen (22.12.2026):** Bearbeiter erreichen ihre Gruppen über Team → Department, nicht über Mitgliedschaft, und bekamen beim Erstellen 403. Die Auswahl zeigt wieder alle sichtbaren Gruppen; das Backend prüft nur die Sichtbarkeit. Ein 403 vom Server führt weiterhin zu einer verständlichen Meldung.

### 4. Approval Board – `Pages/Approvals.razor` (`/approvals`) ✅

- MudTabs **Eingehend** und **Ausgehend**, Status-Filter (Offen / Genehmigt / Abgelehnt / Zurückgezogen, Standard Offen)
- Ausgehend: Abgelehnte Anfragen zeigen die Begründung. Offene Anfragen haben einen Button **Zurückziehen**.
- Eingehend: Ein Hinweis „bereits N× abgelehnt“ mit aufklappbaren früheren Begründungen
- Karte oder Zeile: Ticket-Nr. + Betreff (Link zum Ticket), von → nach, Anfragender, Begründung, Alter. Ab 14 Tagen Alter gibt es eine Markierung.
- **Genehmigen**-Dialog: optionale Bearbeiterauswahl über `GetAssigneesAsync(toGroupId)` (liefert schon nur Agents mit Zugriff), dann bestätigen
- **Ablehnen**-Dialog: Pflichtkommentar
- Offline: Buttons deaktiviert, Hinweis „Entscheidungen nur online möglich“. Die Liste wird aus dem Cache angezeigt, falls vorhanden.
- Navigation: Eintrag „Freigaben“ in `MainLayout.razor` mit **Badge** (Anzahl offener eingehender Anfragen). Aktualisiert wird beim Start, nach Sync und über Socket bzw. Polling-Intervall wie bei den Notifications.

### 5. Offline / Sync ✅

- Neue `PendingAction` mit `ActionType = "RequestGroupTransfer"`, Payload `{ ticketId, ticketUid, groupId, reason }`
- Der Gruppenwechsel in eine fremde Gruppe geht im Offline-Fall **nicht** über `EnqueueUpdateTicketFieldsAsync`, sondern über `EnqueueRequestGroupTransferAsync`. Der lokale Cache ändert die Gruppe **nicht**, das Banner zeigt „Anfrage wird gesendet, sobald online“.
- Beim Sync:
  - 202 → erledigt
  - 409 (schon eine Anfrage offen) → Konflikt mit neuem `ConflictType.TransferAlreadyPending`
  - 403 → Konflikt
  - Ticket ist inzwischen schon in der Zielgruppe → Aktion still verwerfen
- `SyncConflicts.razor`: Texte für den neuen ConflictType

### 6. Benachrichtigungen ✅

Die neuen Notification-Typen des Backends (angefragt / genehmigt / abgelehnt / Erinnerung) in `Notifications.razor` darstellen und auf das Ticket bzw. das Board verlinken.

### 7. Übersetzungen ✅

Alle neuen Texte als `L.T("approvals.*")`-Keys, Deutsch primär.

### 8. Tests (xUnit + bUnit + NSubstitute) ✅

- `SyncServiceTests`: RequestGroupTransfer bei 202, 409 (Konflikt), 403, bei bereits verschobenem Ticket
- TicketDetail: fremde Gruppe öffnet den Dialog, eigene Gruppe verschiebt direkt, Admin verschiebt direkt, Banner und deaktivierter Chip bei offener Anfrage
- Approvals: Tabs, Ablehnen ohne Kommentar nicht möglich, Buttons offline deaktiviert, Zurückziehen nur bei eigenen offenen Anfragen, frühere Ablehnungen sichtbar
- Ticket-Detail: Zurückziehen-Button nur für den Anfragenden
- AddTicket: nur eigene Gruppen auswählbar
- `GroupMembershipHelper`-Unit-Tests
- `dotnet format --verify-no-changes`

Hinweis: Die TicketDetail-Fälle (Dialog vs. direkt vs. Admin vs. gesperrter Chip) sind über `TicketDetail.ResolveGroupChange` getestet, der AddTicket-Filter über `GroupMembershipHelper.FilterCreateable`. Ein vollständiger bUnit-Render der Ticket-Detailseite (Banner, Zurückziehen-Button) fehlt, weil die Seite zu viele Abhängigkeiten hat; der Zurückziehen-Button hängt am serverseitigen `canWithdraw`, das im Backend getestet ist.

## Reihenfolge

- [x] 1. Backend fertig und lokal laufend (Gegenstück)
- [x] 2. Shared-Modelle + API-Methoden
- [x] 3. Ticket-Detail: Dialog + Banner
- [x] 4. Approval Board + Navigation-Badge
- [x] 5. Offline-Queue + Konflikte
- [x] 6. AddTicket-Filter, Benachrichtigungen, Übersetzungen
- [x] 7. Tests, Format

## Offene Punkte

- [x] Woran erkennt die PWA zuverlässig, dass der Nutzer Admin ist? → Vorhandenes `ITrueDeskApiService.IsCurrentUserAdminAsync()` (Rolle `normalized == "admin"`).
- [x] Badge-Aktualisierung: Socket.IO ist vorhanden (`RealtimeService`). Das Backend sendet `$trudesk:client:ticket:transfer:update` an die Räume von Quell- und Zielgruppe; die PWA aktualisiert den Badge darauf sowie beim Start und nach jedem Sync. Kein Polling.

## Umsetzungsnotizen

- **Eigene Gruppen** ermittelt die PWA über `GET /api/v2/groups?member=true` (Backend filtert auf Mitgliedschaft; `createable=true` liefert seit dem Hotfix alle sichtbaren Gruppen), nicht über Mitgliederlisten der Gruppen. `GroupMembershipHelper` arbeitet deshalb mit einer Liste eigener Gruppen-IDs statt mit `(group, userId)`; ist die Liste unbekannt, entscheidet der Server (400 → Dialog).
- Statt eines eigenen `TicketUpdateResult` gibt `RequestGroupTransferAsync` ein `GroupChangeResult` zurück (`Moved`, `Requested`, `ReasonMissing`, `Forbidden`, `AlreadyPending`, `NotFound`, `Failed`).
- `FromGroup`/`ToGroup` nutzen ein eigenes `TransferGroupRef` (Id + Name) statt `PopulatedRef`, damit der Offline-Cache des Boards die Gruppennamen behält.
- Entscheidungen (Genehmigen/Ablehnen/Zurückziehen) laufen über `GroupTransferService` (Dialoge, Snackbars, 403/409-Texte); Board und Ticket-Banner teilen ihn.
- Benachrichtigungen „angefragt“ und „Erinnerung“ öffnen das Board, „genehmigt“/„abgelehnt“ das Ticket.
- Bekannte Grenze: Ein Approver, der die Quellgruppe nicht sehen darf, kann das Ticket vor der Genehmigung nicht öffnen; das Board zeigt aber Betreff, Begründung und Gruppen.
- Neuer „Was ist neu?“-Eintrag (Id 29).
