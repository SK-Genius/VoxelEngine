# Prozedurale Formen und Plugin-API

Im rechten Panel **Shapes** lassen sich Kugel, Quader, Zylinder und Kegel in ein Voxelmodell ziehen. Ein Klick auf eine Form legt sie am Ursprung an. Die Vierfachansicht öffnet sich automatisch und passt den Bildausschnitt an die Vorschau an.

In den drei Achsenansichten vergrößern Eck- und Kantengriffe die Boundingbox. Ziehen innerhalb des Rahmens verschiebt die Form. Die Geometrie wird bei jeder Änderung aus ihren Parametern neu erzeugt. Die freie Ansicht zeigt die gemeinsame räumliche Vorschau. Die Boundingbox bleibt innerhalb des Voxelrasters und hat mindestens einen Voxel pro Achse.

Kugel, Quader, Zylinder und Kegel haben eigene Symbolkacheln. Ihr Name steht beim Zeigen und Fokussieren in der Statusleiste. **Apply shape** oder **Enter** übernimmt den Entwurf als einen Undo-Schritt. Solange ein Zahlenfeld fokussiert ist, beendet Enter zuerst dessen Eingabe. **Escape** setzt zuerst das aktive Feld oder eine laufende Ziehbewegung zurück. Außerhalb dieser Bearbeitungen verwerfen Escape, das Schließen-Symbol und **Entf** den Entwurf. Speichern, ein Werkzeugwechsel oder ein anschließender Auswahlbefehl übernehmen eine gültige Vorschau. Offene Dokumente behalten ihren eigenen Entwurf. Nach dem Übernehmen besteht die Form aus normalen Voxeln; die Plugin-Parameter gehören zum Entwurf.

Die Formen sind für Voxelmodelle vorgesehen. `.venv`-Szenen erhalten dadurch keine neuen Objekttypen.

## Parameter

Die Oberfläche entsteht aus dem Deskriptor des Plugins. Jeder Parameter besitzt eine stabile ID, einen Namen, eine Beschreibung und einen Standardwert. Beschreibungen und Standards erscheinen auch als Bedienhinweise.

| Typ | API | Bedienung |
| --- | --- | --- |
| Ganze Zahl | `tParameterType.Integer`, `tValue.Int(...)` | Eingabe mit Mindest- und Höchstwert |
| Flag | `tParameterType.Flag`, `tValue.Bool(...)` | Ein-/Ausschalter |
| Auswahl | `tParameterType.Choice`, `tValue.Option(...)` | Wechsel zwischen vorgegebenen Werten |

Die Standardparameter aus `mVoxelShapes.StandardParameters` gehören zu jedem Plugin.

| ID | Bedeutung | Standard |
| --- | --- | --- |
| `filled` | Gefülltes Volumen oder hohle Schale | `true` |
| `wall` | Wandstärke in Voxeln | `2`, Bereich 1–64 |
| `outside` | Außenfarbe aus der Voxelpalette | Index `73` |
| `inside` | Innenfarbe aus der Voxelpalette | Index `38` |
| `axis` | Längsachse der Form | `Z`, Auswahl X/Y/Z |

Die Farbfelder öffnen einen Farbwähler. Die gewählte Farbe wird auf die vorhandene Voxelpalette mit 125 Farben abgebildet. Der Kegel ergänzt `tip`, die Breite seiner Spitze in Prozent. `0` ergibt einen Kegel, `100` einen Zylinder.

## Schnittstelle und Laden

Die öffentliche API liegt in [mVoxelShapes.cs](../VoxelEditor/src/mVoxelShapes.cs) in `VoxelEditor.dll`. Ein Plugin implementiert `mVoxelShapes.iShapePlugin` mit einem öffentlichen parameterlosen Konstruktor.

```csharp
public interface iShapePlugin
{
    tDescriptor Descriptor { get; }
    float Distance(Vector3 aPoint, Vector3 aSize, tValues aParameters);
}
```

`aPoint` ist ein Voxelmittelpunkt relativ zur Mitte der Boundingbox. `aSize` enthält deren Abmessungen. Die gewählte Achsenausrichtung wurde bereits angewendet; das Plugin erzeugt seine Form entlang Z. Negative Distanzwerte liegen innerhalb der Form, positive außerhalb. Distanzen verwenden Voxel als Einheit. Der Host verwendet sie für Oberflächenfarben und Wandstärken. Für gestreckte Rundformen approximieren die mitgelieferten Plugins die Oberflächendistanz.

Zusätzliche Parameter werden an die Standardparameter angehängt, beispielsweise

```csharp
public tDescriptor Descriptor { get; } = new(
    "my-shape", "My shape", "Description of the shape.",
    [
        ..StandardParameters,
        new("detail", "Detail", "Description of this parameter.",
            tParameterType.Integer, tValue.Int(4), 1, 16),
        new("variant", "Variant", "Choose a variation.",
            tParameterType.Choice, tValue.Option("A"), Choices: ["A", "B"])
    ]
);
```

`tValues.Int(id)`, `Flag(id)` und `Choice(id)` liefern die aktuellen Werte. IDs müssen eindeutig sein und dürfen ASCII-Buchstaben, Ziffern, `-` und `_` enthalten. Deskriptoren und Standardwerte werden beim Laden geprüft. Ungültige Plugins erscheinen mit einer Fehlermeldung im Panel; andere Plugins bleiben verwendbar.

Beim Start lädt der Editor alle DLLs aus **`plugin/shapes` neben der ausführbaren Datei** und sucht darin nach Implementierungen der Schnittstelle. Neue Formen benötigen keine Ergänzung einer Formliste im Editor. Für Änderungen an einer geladenen DLL wird der Editor neu gestartet.

Die vier eingebauten Plugins liegen als getrennte Projekte unter [plugin/shapes](../plugin/shapes). Sie referenzieren `VoxelEditor.csproj`. Der Windows-Build baut sie und kopiert ihre DLLs in den Plugin-Ordner; das gilt auch beim Veröffentlichen. Ein zusätzliches Plugin lässt sich nach demselben Muster bauen und als DLL dort ablegen.

## Architektur und Prüfung

- `mVoxelShapes` beschreibt Parameter, validiert Werte, lädt Plugins und erzeugt ursprüngliche Voxelgeometrie.
- `mVoxelProcedural` hält pro Dokument den Entwurf, seine Parameter und die zusammengesetzte Vorschau. Das Basismodell bleibt bis zur Übernahme erhalten.
- `mVoxelShapeGizmo` übernimmt Projektion, Trefferprüfung, Verschieben und Skalieren der Boundingbox. Die vorhandene Vierfachansicht liefert die Kameras.
- `mVoxelHistory` erhält beim Übernehmen genau eine Änderung. Abgebrochene Vorschauen verändern weder Voxel noch Undo-Verlauf.
- Beide Renderer verwenden dieselbe ursprüngliche Voxelvorschau. Skalierte Voxel, Sprites oder Bilddaten werden nicht als GPU-Nutzdaten hochgeladen.

`VoxelEditor.UI.Tests.exe --procedural-checks --screenshots` prüft Plugin-Laden, Volumen und Hohlformen, Parameter, Ziehen aus dem Panel, Boundingbox-Griffe in allen Achsenansichten, Abbruch, Dokumentwechsel, Speichern, Undo/Redo und Software/GPU-Bildgleichheit. `--view-color-checks` prüft Hintergrund- und Rasterfarben einschließlich der Ebenenansichten. `--settings-persistence-checks` prüft außerdem deren Speicherung und Wiederherstellung.
