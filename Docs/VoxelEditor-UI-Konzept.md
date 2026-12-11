# UI-Konzept für den Voxeleditor

Die Voxelansicht nimmt den größten Teil des Fensters ein. Links wählt man ein Werkzeug und stellt es ein. Rechts wechselt man zwischen ergänzenden Panels. Mit **F11** lassen sich beide Seiten einklappen, um mehr vom Modell zu sehen.

## Standardansicht

```text
┌─────────────────────────────────────────────────────────────────────┐
│ ⚙  [Dokument]  [+]                                  Fensterknöpfe   │
├──────────────────┬─────────────────────────────────┬────────────────┤
│ Werkzeugraster   │                                 │ Panel-Reiter   │
│                  │                                 ├────────────────┤
├──────────────────┤          Voxelansicht           │                │
│ Parameter und    │                                 │ Aktives Panel  │
│ Modifikatoren    │                                 │                │
├──────────────────┴─────────────────────────────────┴────────────────┤
│ Maustasten  Werkzeugkürzel  [1] [2] [3] [4] [5] [6] [7] [8] [9] [0] │
└─────────────────────────────────────────────────────────────────────┘
```

- **Kopfleiste.** Links stehen die Einstellungen, die offenen Dokumente und der Plus-Reiter zum Öffnen oder Anlegen eines Dokuments. Der aktive Reiter ist hervorgehoben.
- **Werkzeuge.** Das Raster oben links zeigt die verfügbaren Werkzeuge. Das aktive Feld ist markiert. Ist einem Werkzeug ein Ziffernkürzel zugeordnet, steht die Ziffer direkt auf seiner Kachel.
- **Parameter und Modifikatoren.** Unter dem Raster erscheinen die Einstellungen des aktiven Werkzeugs. Die Skizze zeigt als Beispiel ein Zahlenfeld für die Größe mit dem Wert `20` und darunter ein Raster mit einzeln markierten Optionen.
- **Rechte Seitenleiste.** Symbolreiter öffnen Objekt, Assets oder Referenzen, Darstellung, Licht, Diagnose und Formen. Objekt zeigt einen Würfel mit Eigenschaftszeilen, Darstellung einen Monitor, Licht eine Sonne, Diagnose eine Messkurve und Formen drei Grundkörper.
- **Statusleiste.** Ganz links zeigen drei Symbole die aktuelle Belegung der Maustasten. Daneben liegen zehn Werkzeugplätze in Tastaturreihenfolge von **1 bis 9, dann 0**. Die jeweilige Ziffer aktiviert das zugeordnete Werkzeug.

Ein Klick mit der linken, mittleren oder rechten Maustaste auf eine Werkzeugkachel weist das Werkzeug genau dieser Taste zu. Das gilt auch für belegte Werkzeugplätze in der Statusleiste. Auf der Voxelansicht führt anschließend jede Taste ihr eigenes Werkzeug aus. Die anderen Belegungen bleiben erhalten.

Die drei Maustastensymbole zeigen die zugewiesenen Werkzeuge. Ein Linksklick auf eines dieser Symbole zeigt die Parameter des zugewiesenen Werkzeugs. Die Tastaturwahl gilt für diese ausgewählte Belegung. Die aktuellen Belegungen gehören zum jeweiligen offenen Dokument. Änderungen werden zugleich als globale Vorgabe gespeichert. Neue oder neu geöffnete Dokumente übernehmen diese Vorgabe passend zum Kontext **Voxel**, **Szene** oder **Mesh**. Escape verwirft eine noch gedrückte Werkzeugzuweisung.

Über dem Werkzeugraster steht die Gruppe **Edit mode** mit den Optionen **Surface** und **Edit planes**. Der Modus gilt für das gesamte offene Dokument und wird unabhängig von den Maustastenbelegungen verwaltet. In **Edit planes** arbeiten die Zeichenwerkzeuge auf den gewählten XY-, XZ- und YZ-Ebenen. Werkzeugwechsel erhalten den Modus und die Ebenenposition. Die Moduswahl erhält die Auswahl und erzeugt keinen Undo-Schritt.

**Transform selection** ist eine eigene Kachel im Werkzeugraster. Sobald Voxel ausgewählt sind, lässt sie sich einer Maustaste zuweisen. Im Auswahlrahmen verschiebt Ziehen im Inneren die Auswahl. Eck- und Kantengriffe skalieren, die Bögen außerhalb der Ecken rotieren und **Strg+Kantengriff** schert. Die drei Achsenansichten bestimmen die bearbeiteten Achsen. Die Parameter zeigen Griffhinweise und eine Fadenkreuz-Schaltfläche zum Zurücksetzen des Drehpunkts.

Das rechte Panel **Shapes** bietet Kugel, Quader, Zylinder und Kegel als Plugins an. Ziehen in ein Voxelmodell erzeugt einen bearbeitbaren Entwurf in vier Ansichten. Die Boundingbox-Griffe ändern Größe und Position, das Panel zeigt typisierte Plugin-Parameter einschließlich gefüllt/hohl, Wandstärke, Innen-/Außenfarbe und Achse. **Apply shape** übernimmt den Entwurf als einen Undo-Schritt. Details stehen in [Shape-Plugins.md](Shape-Plugins.md).

Im Panel **Lighting** lassen sich zusätzlich Hintergrund- und Rasterfarbe auswählen. Beide Farben gelten global, werden in `settings.jni` gespeichert und erscheinen im Software- und GPU-Renderer einschließlich der Ebenenansichten.

## Symbole und Beschriftung

Häufige Werkzeuge und kurze Befehle erscheinen als Symbolbuttons. Der vollständige Name steht für Bedienhilfen bereit. Die Statusleiste zeigt beim Zeigen oder Fokussieren die Funktion und das verfügbare Kürzel. Farbe, Rahmen und der ausgewählte Zustand für Bedienhilfen machen aktive Optionen erkennbar.

Ein wiederkehrender Befehl behält dasselbe Symbol, etwa Speichern, Löschen oder Abbrechen. Verschiedene Befehle bekommen verschiedene Konturen. Die Voxel-Auswahl hat einen Auswahlrahmen, die Objektauswahl markiert einen Würfel, die Auswahltransformation zeigt Eckgriffe und die Mesh-Transformation zeigt ein Dreiecksnetz. Vierfachansicht, Kompaktmodus und Kürzelbelegung haben eigene Symbole. In der Zeitleiste stehen die Transport- und Frame-Aktionen als Symbole zusammen. Zahlen zeigen Frame, FPS und die Anzahl der Nachbarbilder.

Kurze Beschriftungen ergänzen Symbole, wenn eine Entscheidung eindeutigen Text braucht. Beispiele sind **Apply shape**, **Voxelize**, **Save** und **Discard changes**. Dateinamen, Einheiten, Profilnamen und echte Werte bleiben lesbar. Neue Symbole werden in `mVoxelIcons` gezeichnet und über `mVoxelChrome.Button` mit einem zugänglichen Namen versehen.

## Enter und Escape

Enter und Enter am Nummernblock übernehmen den aktuell bearbeiteten Wert oder Entwurf. Escape verwirft die innerste aktive Bearbeitung. Ein weiterer Tastendruck kann anschließend den umgebenden Entwurf schließen. Tab wechselt zwischen den Bedienelementen.

| Kontext | Enter | Escape |
| --- | --- | --- |
| Dateidialog | Bestätigt aus Name, Tags, Kantenlänge oder Mesh-Pfad. Fokussierte Buttons lassen sich direkt auslösen. | Schließt den Dialog und verwirft seine Eingaben. |
| Zahlenfeld mit Übernahme | Prüft und übernimmt den Feldwert oder die zugehörige Gruppe wie XYZ. | Stellt die übernommenen Werte wieder her. |
| Laufende Ziehbewegung | Übernimmt die Vorschau. | Stellt den Zustand zu Beginn der Bewegung wieder her. |
| Form- oder Mesh-Entwurf | Übernimmt die Form oder startet die Voxelisierung. | Verwirft den Entwurf. Bei laufender Voxelisierung stoppt Escape zuerst die Berechnung. |
| Gesammelte Ebenenmasken | Wendet die Masken auf die Auswahl an. | Verwirft die gesammelten Masken. |
| Szene ohne laufende Bewegung | Löst den fokussierten Button aus. | Hebt die Objektauswahl auf. |

Destruktive Bestätigungen wie **Replace** und **Move to Recycle Bin** müssen explizit gewählt werden. Änderungen an Ansicht, Fokus und Auswahl erzeugen keinen Undo-Schritt. Kurze Hinweise in der Statusleiste zeigen die aktuell gültige Tastenkombination.

## Kompaktansicht mit F11

Links schrumpft das Werkzeugraster auf eine schmale, einspaltige Werkzeugleiste. Die Parameter und Modifikatoren klappen ein. Rechts bleiben die Panel-Symbole als senkrechte Leiste am Fensterrand erreichbar. Die Voxelansicht nutzt die frei gewordene Breite. Die Kopfleiste bleibt sichtbar.

Ein erneuter Druck auf **F11** stellt die Standardansicht wieder her. Werkzeug, Parameterwerte, Auswahl und Kameraposition bleiben beim Umschalten erhalten.

## Umsetzung und Architektur

- `mVoxelToolCatalog` definiert stabile Werkzeug-IDs, Symbole, Namen, Verfügbarkeit und Aktivierung. Raster, Kürzelplätze und Werkzeuganzeige greifen darauf zu. Die vorhandenen Bearbeitungsbefehle führen die Aktionen aus.
- `mVoxelMouseBindings` verwaltet die unabhängigen Maustastenbelegungen und die Zuordnung von Werkzeugkacheln zu SDL-Mausereignissen. `mVoxelPointer` bindet eine Geste bis zum Loslassen an die auslösende Taste. Nach Abschluss steht die zuvor ausgewählte Belegung wieder für Parameteränderungen bereit.
- `mVoxelSettings` speichert Werkzeugkürzel und Maustastenbelegungen gemeinsam mit den übrigen Einstellungen in **`settings.jni` neben der ausführbaren Datei**. `toolShortcuts` enthält die Plätze **1–9, 0**. `mouseBindings` enthält pro Kontext die linke, mittlere und rechte Taste, die aktuell ausgewählte Taste und die Auswahlwerkzeug-Variante. Vorhandene `tool-shortcuts.jni`-Dateien werden einmalig übernommen, solange in den globalen Einstellungen noch keine Kürzel vorhanden sind. Unveränderte Ansichten und Dokumentwechsel schreiben keine Vorgaben zurück.
- `mVoxelLayers` verwaltet den dokumentweiten Ebenenmodus mit Ebenenposition, Zeichenform und Breite. Die Maustastenbelegungen greifen bei der Ausführung auf diesen gemeinsamen Modus zu.
- `mVoxelTools` zeichnet das Raster, die kontextbezogenen Parameter und die Kürzelplätze. Das Raster bleibt über dem separat scrollbar angeordneten Parameterbereich sichtbar. **Strg+Ziffer** oder **Assign slots** belegt einen Platz. Bestehende Belegungen von 1 bis 9 werden übernommen, der zehnte Platz verwendet 0. Die Belegung gilt dokumentübergreifend und wird gespeichert.
- `mVoxelPanels` verwaltet die Reiter **Objekt**, **Assets/Referenzen**, **Darstellung**, **Licht**, **Diagnose** und **Shapes**. Aktiver Reiter und Scrollpositionen gehören zum jeweiligen Dokument. `mVoxelInspector` stellt Modell-, Licht- und Diagnosefunktionen bereit. Assetbrowser und Objektinspektor verwenden die gemeinsame rechte Panelfläche.
- `mVoxelEditorLayout` berechnet Seitenbreiten, Panelgrenzen und die Arbeitsfläche. Renderer, Vierfachansicht, Picking, Cursor, Overlays und Zeitleiste verwenden diese Geometrie. Der Kompaktmodus gehört zum Fensterzustand. Ein Klick auf einen rechten Symbolreiter öffnet dessen Panel neben der Leiste, ein zweiter Klick klappt es wieder ein.
- Texteingaben haben Vorrang vor Werkzeugkürzeln und F11. Layout- und Panelwechsel verändern den UI-Zustand. Laufende Mausgesten werden beim F11-Wechsel abgebrochen.
- Die Verarbeitung abgeschlossener Mesh-Importe läuft im Update-Schritt des Editors. Eine Voxelisierung kann dadurch auch bei eingeklapptem Parameterbereich fertig werden.

Die SDL-Regressionen lassen sich mit `VoxelEditor.UI.Tests.exe --ui-concept-checks --screenshots` ausführen. Sie prüfen beide Renderer, Kürzel einschließlich alter Belegungen, Texteingabefokus, Dokumentwechsel, Szenen- und Referenzpanels sowie Picking und Vierfachansicht im Kompaktmodus.

Mit `VoxelEditor.UI.Tests.exe --input-settings-checks` werden Speicherung, Neustart, Dokumentkontexte, leere Belegungen, Migration und ungültige Eingaben mit Software- und GPU-Renderer geprüft.
