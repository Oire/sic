Portable Kopie? Installieren Sie diese Aktualisierung nicht von hier aus: Dabei käme ein zweites SIC! auf Ihren Computer. Laden Sie das portable ZIP-Archiv von der SIC!-Website herunter, schließen Sie SIC!, löschen Sie in seinem Ordner alles außer userdata und entpacken Sie das Archiv dort.

1. Neu
   - Voreinstellungen: Speichern Sie ein Format und die Größeneinstellungen unter einem Namen, zum Beispiel „Blog“, und wählen Sie sie unter Konvertieren > Voreinstellungen aus. In der Kommandozeile verwenden Sie --preset.
   - SIC! lässt sich über WinGet installieren und aktualisieren.

2. Verbessert
   - SIC! benötigt kein .NET mehr. Wenn Sie die .NET 10 Desktop Runtime nur für SIC! installiert haben, können Sie sie entfernen. Danke an Quin Gillespie für die Umstellung von SIC! auf WxKit.
   - Screenreader lesen jetzt jede Spalte der Bilderliste vor, nicht nur den Dateinamen, und die Menüs sind gewöhnliche Windows-Menüs.
   - Das Installationsprogramm und SIC! sind digital signiert, daher zeigt Windows Oire Software als Herausgeber an. Windows SmartScreen kann Sie noch eine Weile warnen.
   - Wenn Sie SIC! erneut starten, kommt das geöffnete Fenster in den Vordergrund, statt dass sich ein zweites öffnet.
   - Befinden sich noch Bilder in der Warteschlange, fragt SIC! nach, bevor es sich für eine Aktualisierung schließt.

3. Behoben
   - Nicht quadratische Bilder, zum Beispiel 300x200, werden mit den richtigen Abmessungen als ICO gespeichert.
   - Per Link hinzugefügte Symbole, etwa die favicon.ico einer Website, werden nicht mehr abgelehnt.
   - Eine portable Kopie, die in einen anderen Ordner oder auf ein anderes Laufwerk verschoben wurde, speichert in ihrem eigenen Ordner Converted.
   - In der Kommandozeile vergisst SIC! Ihren Ausgabeordner nicht mehr, wenn dessen Laufwerk nicht angeschlossen ist.

Die vollständige Liste der Änderungen mit Links finden Sie auf der GitHub-Seite von SIC!.
