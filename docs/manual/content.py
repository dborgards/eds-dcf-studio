"""The text of the manual. Every t(German, English) keeps both languages side by side."""


def cover(b):
    t = b.t
    claim = t("CANopen-Gerätebeschreibungen öffnen, prüfen, bearbeiten und neu erstellen: EDS, DCF, XDD und XDC.",
              "Open, validate, edit and create CANopen device descriptions: EDS, DCF, XDD and XDC.")
    from layout import ICON
    b.raw(f'''<section class="page cover"><div class="grid"></div><div class="bar"></div>
<div class="in">{ICON}<h1>EdsDcf Studio</h1><div class="sub">{t("Handbuch", "User manual")}</div><p>{claim}</p></div>
<div class="pic">{b.shot("overview", t("Hauptfenster von EdsDcf Studio", "Main window of EdsDcf Studio"))}</div><div class="fade"></div>
<div class="base"><span>Version {b.version} · Windows, macOS, Linux</span><span>studio.eds-dcf.net</span></div></section>''')


def titles(t):
    """Parts and chapters: also the table of contents."""
    return [
        ("n", t("Einstieg", "Getting started"), t("Vom Download bis zur ersten geprüften Datei.", "From the download to the first validated file."), [
            ("1", t("Was EdsDcf Studio kann", "What EdsDcf Studio does")),
            ("2", t("Installieren und starten", "Install and start")),
            ("3", t("Die ersten fünf Minuten", "The first five minutes"))]),
        ("a", t("Lesen und prüfen", "Read and validate"), t("Verstehen, was in einer Datei steht und was daran nicht stimmt.", "Understand what a file says and what is wrong with it."), [
            ("4", t("Das Fenster auf einen Blick", "The window at a glance")),
            ("5", t("Dateien öffnen, Reiter, letzte Sitzung", "Opening files, tabs, last session")),
            ("6", t("Objekte finden: Baum, Tabelle, Filter", "Finding objects: tree, table, filter")),
            ("7", t("Objektdetails und Quelltext", "Object details and source text")),
            ("8", t("Befunde verstehen und beheben", "Understand and fix findings")),
            ("9", t("Ordner prüfen, Projektregeln", "Folder validation, project rules"))]),
        ("b", t("Erstellen und ändern", "Create and edit"), t("Ein Gerät anlegen und seine Beschreibung pflegen.", "Create a device and maintain its description."), [
            ("10", t("Neues Gerät aus einem Geräteprofil", "A new device from a device profile")),
            ("11", t("Werte bearbeiten und speichern", "Edit values and save")),
            ("12", t("Objekte hinzufügen, verschieben, einfügen", "Add, move and insert objects")),
            ("13", t("PDOs ansehen und mappen", "View and map PDOs")),
            ("14", t("Pflichtobjekte des Geräteprofils", "Objects the device profile requires"))]),
        ("c", t("Einsetzen und weitergeben", "Use and share"), t("Aus der Beschreibung wird eine Konfiguration oder ein Bericht.", "Turn the description into a configuration or a report."), [
            ("15", t("DCF für einen Knoten erstellen", "Create a DCF for a node")),
            ("16", t("Zwischen EDS und XDD umwandeln", "Convert between EDS and XDD")),
            ("17", t("Zwei Dateien vergleichen, auch aus git", "Compare two files, also from git")),
            ("18", t("Berichte und Tabellen exportieren", "Export reports and tables"))]),
        ("n", t("Anhang", "Appendix"), t("Zum Nachschlagen.", "For reference."), [
            ("A", t("Tastenkürzel", "Keyboard shortcuts")),
            ("B", t("Sprache, Design und Zoom", "Language, theme and zoom")),
            ("C", t("Absturzbericht und Hilfe", "Crash report and help")),
            ("D", t("Glossar", "Glossary"))]),
    ]


def contents(b):
    t = b.t
    b.part, b.colour, b.heading = t("Handbuch", "User manual"), "n", ""
    sections = ""
    for colour, title, text, chapters in titles(t):
        rows = "".join(f'<li><a href="#ch{n}"><b>{n}</b>{name}<span>{b.known.get(n, "")}</span></a></li>' for n, name in chapters)
        sections += f'<section class="{colour}"><h2>{title}</h2><p>{text}</p><ul>{rows}</ul></section>'
    b.page(f'<h1>{t("Inhalt", "Contents")}</h1><p class="lead">',
           t("Die drei Hauptteile tragen die Farben, die das Programm für die Bereiche des Objektverzeichnisses verwendet. Du kannst jedes Kapitel für sich lesen.",
             "The three main parts have the colours the application uses for the areas of the object dictionary. You can read every chapter on its own."),
           f'</p><div class="toc">{sections}</div>')


def write(b):
    t = b.t
    cover(b)
    contents(b)
    chapters = {n: (name, colour, part) for colour, part, _, items in titles(t) for n, name in items}

    def chapter(number, lead, *body):
        name, colour, part = chapters[number]
        b.chapter(number, name, lead, *body, colour=colour, part=part)

    start(b, chapter)
    read(b, chapter)
    create(b, chapter)
    use(b, chapter)
    appendix(b, chapter)


def start(b, chapter):
    t, ui, k = b.t, b.ui, b.k
    chapter("1",
        t("EdsDcf Studio ist ein Desktop-Programm für die Dateien, die ein CANopen-Gerät beschreiben. Es zeigt sie lesbar an, prüft sie, ändert sie verlustfrei und hilft beim Anlegen neuer Geräte.",
          "EdsDcf Studio is a desktop application for the files that describe a CANopen device. It makes them readable, validates them, edits them without loss and helps you create new devices."),
        f'<h2>{t("Vier Dateiformate", "Four file formats")}</h2>',
        b.table((t("Format", "Format"), t("Beschreibt", "Describes"), t("Aufbau", "Structure"), t("Norm", "Specification")),
            ("<strong>EDS</strong>", t("einen Gerätetyp: alles, was das Gerät kann", "a device type: everything the device can do"), t("Text mit Abschnitten, wie INI", "text with sections, like INI"), "CiA 306"),
            ("<strong>DCF</strong>", t("ein konfiguriertes Gerät: einen Knoten mit Node-ID, Bitrate und Werten", "a configured device: one node with node-ID, bit rate and values"), t("wie EDS", "like EDS"), "CiA 306"),
            ("<strong>XDD</strong>", t("einen Gerätetyp, wie EDS", "a device type, like EDS"), "XML", "CiA 311"),
            ("<strong>XDC</strong>", t("ein konfiguriertes Gerät, wie DCF", "a configured device, like DCF"), "XML", "CiA 311"),
            widths=("16%", "44%", "24%", "16%")),
        f'<h2>{t("Was du damit tust", "What you do with it")}</h2>',
        '<div class="fields">'
        + f'<div style="--f:var(--petrol)"><h3>{t("Lesen und prüfen", "Read and validate")}</h3>{t("Objektverzeichnis durchsuchen, Befunde mit Erklärung ansehen, ganze Ordner prüfen.", "Search the object dictionary, see findings with an explanation, validate whole folders.")}</div>'
        + f'<div style="--f:var(--amber)"><h3>{t("Erstellen und ändern", "Create and edit")}</h3>{t("Geräte aus Vorlagen anlegen, Werte und Objekte ändern, PDOs per Ziehen mappen.", "Create devices from templates, change values and objects, map PDOs by dragging.")}</div>'
        + f'<div style="--f:var(--blue)"><h3>{t("Einsetzen und weitergeben", "Use and share")}</h3>{t("DCF ableiten, Formate umwandeln, Dateien vergleichen, Berichte schreiben.", "Derive a DCF, convert formats, compare files, write reports.")}</div></div>',
        f'<h2>{t("Gut zu wissen", "Good to know")}</h2>',
        b.bullets(
            t("<strong>Deine Dateien bleiben bei dir.</strong> Das Programm greift nicht auf das Netz zu, sammelt keine Nutzungsdaten und braucht kein Konto.",
              "<strong>Your files stay with you.</strong> The application does not access the network, collects no usage data and needs no account."),
            t("<strong>Speichern ist verlustfrei.</strong> In der Datei ändert sich nur, was du bearbeitet hast. Kommentare, Reihenfolge und Zeichensatz bleiben.",
              "<strong>Saving is lossless.</strong> Only what you edited changes in the file. Comments, order and character encoding stay."),
            t("<strong>Es spricht nicht mit dem Bus.</strong> EdsDcf Studio arbeitet mit Dateien. Für Zugriffe auf ein angeschlossenes Gerät brauchst du ein anderes Werkzeug.",
              "<strong>It does not talk to the bus.</strong> EdsDcf Studio works with files. To access a connected device you need a different tool.")),
        b.note(t(f"<strong>Schreibweise in diesem Handbuch:</strong> Tasten stehen für Windows und Linux, zum Beispiel {k('Ctrl', 'S')}. Auf dem Mac nimmst du {k('⌘')} statt {k('Ctrl')}. Alle Kürzel findest du in {b.ref('A')}. Die Bilder zeigen Beispieldateien, keine echten Geräte.",
                 f"<strong>Conventions in this manual:</strong> Keys are given for Windows and Linux, for example {k('Ctrl', 'S')}. On a Mac, use {k('⌘')} instead of {k('Ctrl')}. All shortcuts are listed in {b.ref('A')}. The pictures show sample files, not real devices.")))

    chapter("2",
        t("Unter Windows ist der Microsoft Store der einfachste Weg. Für alle Systeme gibt es außerdem Archive zum Herunterladen, die ohne Installation laufen.",
          "On Windows, the Microsoft Store is the easiest way. For every system there are also archives to download, which run without installation."),
        f'<h2>{t("Windows aus dem Microsoft Store", "Windows from the Microsoft Store")}</h2><p>',
        t('Suche im Store nach „EdsDcf Studio“ oder öffne <a href="https://apps.microsoft.com/detail/9P1F1LP0388K">apps.microsoft.com/detail/9P1F1LP0388K</a>. Der Store hält das Programm aktuell und verknüpft die vier Dateitypen. Im Terminal startest du es mit <code>edsdcf-studio</code>.',
          'Search the Store for “EdsDcf Studio” or open <a href="https://apps.microsoft.com/detail/9P1F1LP0388K">apps.microsoft.com/detail/9P1F1LP0388K</a>. The Store keeps the application up to date and registers the four file types. In a terminal, start it with <code>edsdcf-studio</code>.'),
        f'</p><h2>{t("Archive für Windows, macOS und Linux", "Archives for Windows, macOS and Linux")}</h2><p>',
        t('Die Archive liegen auf <a href="https://github.com/dborgards/eds-dcf-studio/releases/latest">github.com/dborgards/eds-dcf-studio/releases</a>. Alles Nötige ist enthalten, auch die .NET-Laufzeit.',
          'The archives are on <a href="https://github.com/dborgards/eds-dcf-studio/releases/latest">github.com/dborgards/eds-dcf-studio/releases</a>. They contain everything needed, including the .NET runtime.'),
        '</p>',
        b.table((t("System", "System"), t("Name endet auf", "Name ends with"), t("So startest du es", "How to start it")),
            ("Windows", "<code>win-x64</code>, <code>win-arm64</code>", t("Entpacken, <code>EdsDcfStudio.exe</code> starten", "Extract, run <code>EdsDcfStudio.exe</code>")),
            ("macOS", t("<code>osx-arm64</code> für Apple Silicon, <code>osx-x64</code> für Intel", "<code>osx-arm64</code> for Apple silicon, <code>osx-x64</code> for Intel"), t("Entpacken, <code>EdsDcf Studio.app</code> in den Ordner Programme ziehen", "Extract, drag <code>EdsDcf Studio.app</code> to Applications")),
            ("Linux", t("<code>.AppImage</code>, für <code>linux-x64</code> und <code>linux-arm64</code>", "<code>.AppImage</code>, for <code>linux-x64</code> and <code>linux-arm64</code>"), t("Ausführbar machen und starten, ohne Entpacken", "Make it executable and run it, nothing to extract")),
            (t("Linux, Archiv", "Linux, archive"), "<code>linux-x64</code>, <code>linux-arm64</code>", t("Entpacken, <code>./EdsDcfStudio</code> starten", "Extract, run <code>./EdsDcfStudio</code>")),
            widths=("16%", "38%", "46%")),
        f'<h2>{t("Der erste Start", "The first start")}</h2><p>',
        t("<strong>macOS:</strong> Die App ist signiert und von Apple geprüft (notarisiert). Der Mac fragt beim ersten Start nur, ob du sie öffnen möchtest.",
          "<strong>macOS:</strong> The app is signed and notarized by Apple. At the first start the Mac only asks whether you want to open it."), "</p><p>",
        t("<strong>Windows:</strong> Das Archiv ist nicht signiert, deshalb warnt Windows SmartScreen. Prüfe zuerst den Download, wie auf der nächsten Seite beschrieben. Danach kannst du das Programm trotzdem ausführen. Die Fassung aus dem Microsoft Store ist signiert.",
          "<strong>Windows:</strong> The archive is not signed, so Windows SmartScreen warns. Verify the download first, as described on the next page. Then you can run the application anyway. The version from the Microsoft Store is signed."), "</p><p>",
        t("<strong>Linux:</strong> Ein AppImage machst du nach dem Herunterladen einmal ausführbar, mit <code>chmod +x DATEI</code> oder in den Eigenschaften der Datei.",
          "<strong>Linux:</strong> Make an AppImage executable once after the download, with <code>chmod +x FILE</code> or in the properties of the file."), "</p>",
        b.note(t("<strong>Aktualisieren:</strong> Der Store erledigt das selbst. Ein Archiv oder AppImage ersetzt du durch das neue. Deine Einstellungen liegen in einem eigenen Ordner und bleiben erhalten.",
                 "<strong>Updating:</strong> The Store does it for you. Replace an archive or AppImage with the new one. Your settings are in a folder of their own and are kept.")))

    b.page(f'<h2 style="margin-top:0">{t("Download prüfen", "Verify the download")}</h2><p>',
        t("Neben den Archiven liegt <code>SHA256SUMS.txt</code> mit den Prüfsummen. Im Ordner mit beiden Dateien prüfst du unter Linux so:",
          "Beside the archives there is <code>SHA256SUMS.txt</code> with the checksums. On Linux, check them in the folder that holds both files:"), "</p>",
        b.code("sha256sum --check --ignore-missing SHA256SUMS.txt"), "<p>",
        t("Auf dem Mac zeigt <code>shasum -a 256 DATEI</code> die Prüfsumme, unter Windows <code>Get-FileHash DATEI</code> in der PowerShell. Vergleiche sie mit der Zeile in <code>SHA256SUMS.txt</code>. Mit der GitHub-Befehlszeile siehst du außerdem, dass die Datei wirklich aus diesem Projekt stammt:",
          "On a Mac, <code>shasum -a 256 FILE</code> shows the checksum; on Windows, use <code>Get-FileHash FILE</code> in PowerShell. Compare it with the line in <code>SHA256SUMS.txt</code>. The GitHub command line also shows that the file really comes from this project:"), "</p>",
        b.code(t("gh attestation verify DATEI --repo dborgards/eds-dcf-studio", "gh attestation verify FILE --repo dborgards/eds-dcf-studio")),
        f'<h2>{t("Dateien per Doppelklick öffnen", "Open files with a double click")}</h2>',
        b.bullets(
            t("<strong>Microsoft Store:</strong> Die Dateitypen <code>.eds</code>, <code>.dcf</code>, <code>.xdd</code> und <code>.xdc</code> sind schon verknüpft.",
              "<strong>Microsoft Store:</strong> The file types <code>.eds</code>, <code>.dcf</code>, <code>.xdd</code> and <code>.xdc</code> are already registered."),
            t("<strong>Windows-Archiv:</strong> Klicke die Datei mit der rechten Maustaste an und wähle „Öffnen mit“.",
              "<strong>Windows archive:</strong> Right-click the file and choose “Open with”."),
            t("<strong>macOS:</strong> Der Finder bietet das Programm unter „Öffnen mit“ an. Für alle Dateien eines Typs stellst du es im Fenster „Informationen“ mit „Alle ändern …“ ein.",
              "<strong>macOS:</strong> Finder offers the application under “Open With”. For all files of a type, set it in the “Get Info” window with “Change All…”."),
            t("<strong>Linux:</strong> Ein AppImage nimmst du mit einem Werkzeug wie Gear Lever ins Anwendungsmenü auf. Das Archiv enthält eine Desktop-Datei und die Dateitypen. Lege <code>EdsDcfStudio</code> in einen Ordner deines <code>PATH</code> und registriere beides:",
              "<strong>Linux:</strong> Add an AppImage to the application menu with a tool such as Gear Lever. The archive contains a desktop file and the file types. Put <code>EdsDcfStudio</code> in a folder on your <code>PATH</code> and register both:")),
        b.code("xdg-mime install --mode user eds-dcf-studio-mime.xml\ndesktop-file-install --dir ~/.local/share/applications eds-dcf-studio.desktop\nupdate-desktop-database ~/.local/share/applications"),
        f'<h2>{t("Mit Dateien starten", "Start with files")}</h2><p>',
        t("Dateien, die du beim Aufruf nennst, öffnen sich in eigenen Reitern. Die letzte liegt vorn:", "Files named on the command line open in tabs of their own, the last one in front:"), "</p>",
        b.code("EdsDcfStudio drive.eds node-5.dcf"),
        f'<h2>{t("Wo die Einstellungen liegen", "Where the settings are")}</h2>',
        b.table(None, ("Windows", "<code>%AppData%\\EdsDcfStudio</code>"), ("macOS", "<code>~/Library/Application Support/EdsDcfStudio</code>"), ("Linux", "<code>~/.config/EdsDcfStudio</code>"), widths=("22%", "78%")),
        b.cap(t("Bei der Fassung aus dem Store leitet Windows diesen Ordner in den privaten Bereich des Programms um und entfernt ihn beim Deinstallieren.",
                "For the Store version, Windows redirects this folder to the application’s private data and removes it when you uninstall.")))

    chapter("3",
        t("Eine Datei öffnen, das Ergebnis der Prüfung lesen, einen Wert ändern und speichern: Damit hast du das Wichtigste gesehen.",
          "Open a file, read the validation result, change a value and save: that covers the essentials."),
        b.shot("welcome", t("Startseite", "Welcome page"), box=(0, 0, 1240, 640), marks=[(1, 640, 425), (2, 1000, 425), (3, "LanguageButton", .5, 1.4)]),
        b.legend(
            (t("Neu.", "New."), t(f"Legt eine Gerätebeschreibung aus einer Vorlage an, siehe {b.ref('10')}.", f"Creates a device description from a template, see {b.ref('10')}.")),
            (t("Öffnen.", "Open."), t("Wählt eine vorhandene Datei. Du kannst sie auch ins Fenster ziehen.", "Picks an existing file. You can also drag it into the window.")),
            (t("Sprache.", "Language."), t("Acht Sprachen, der Wechsel gilt sofort. Links daneben stellst du hell oder dunkel ein.", "Eight languages, the change applies at once. The button on the left switches between light and dark."))),
        f'<h2>{t("Eine Datei öffnen und prüfen", "Open and validate a file")}</h2>',
        b.steps(
            t(f"<strong>Klicke auf {ui('Action_Open')}</strong> und wähle eine EDS-, DCF-, XDD- oder XDC-Datei.", f"<strong>Click {ui('Action_Open')}</strong> and pick an EDS, DCF, XDD or XDC file."),
            t(f"<strong>Lies die Zeile {ui('Issues_Header')} unten.</strong> Die Datei wurde beim Öffnen schon geprüft. Dort steht entweder {ui('Issues_None')} oder die Zahl der Fehler und Warnungen.",
              f"<strong>Read the {ui('Issues_Header')} line at the bottom.</strong> The file was already validated when it opened. The line says either {ui('Issues_None')} or how many errors and warnings there are."),
            t("<strong>Klicke auf einen Befund,</strong> falls es welche gibt. Rechts erklärt eine Karte, was nicht stimmt und was zu tun ist.", "<strong>Click a finding</strong> if there is one. A card on the right explains what is wrong and what to do."),
            t("<strong>Wähle links ein Objekt.</strong> Rechts erscheinen Typ, Zugriff und Werte.", "<strong>Select an object on the left.</strong> Its type, access and values appear on the right.")))

    b.page(f'<h2 style="margin-top:0">{t("Einen Wert ändern und speichern", "Change a value and save")}</h2>',
        b.shot("edit", t("Der Standardwert von 0x1017 wird bearbeitet", "The default value of 0x1017 is being edited"),
               marks=[(1, "ObjectTree", .94, .185), (2, "EditBox", -.09, .5), (3, "SaveButton", .5, 1.25)]),
        b.cap(t("In <code>sample-device.eds</code> bekommt die Producer Heartbeat Time den Standardwert 1500.", "In <code>sample-device.eds</code> the producer heartbeat time gets the default value 1500.")),
        b.steps(
            t("<strong>Wähle das Objekt,</strong> hier <code>0x1017</code>.", "<strong>Select the object,</strong> here <code>0x1017</code>."),
            t(f"<strong>Klicke auf den Stift am Ende der Zeile</strong> {ui('Detail_DefaultValue')} oder drücke {k('F2')}. Tippe den neuen Wert und drücke {k('Enter')}. {k('Esc')} verwirft die Eingabe.",
              f"<strong>Click the pencil at the end of the {ui('Detail_DefaultValue')} row</strong> or press {k('F2')}. Type the new value and press {k('Enter')}. {k('Esc')} drops the input."),
            t(f"<strong>Speichere mit {k('Ctrl', 'S')}.</strong> Der Punkt am Reiter verschwindet. Die vorherige Fassung liegt als <code>sample-device.eds.bak</code> daneben.",
              f"<strong>Save with {k('Ctrl', 'S')}.</strong> The dot on the tab disappears. The previous version is beside the file as <code>sample-device.eds.bak</code>.")),
        b.note(t(f"<strong>Nichts ist endgültig:</strong> {k('Ctrl', 'Z')} nimmt jede Änderung zurück, auch nach dem Speichern.",
                 f"<strong>Nothing is final:</strong> {k('Ctrl', 'Z')} takes back every change, even after saving.")),
        f'<h2>{t("Wie es weitergeht", "Where to go next")}</h2>',
        b.bullets(
            t(f"Du sollst eine fremde Datei beurteilen? {b.ref('8')} erklärt die Befunde.", 'You have to judge a file from someone else? <a href="#ch8">Chapter 8</a> explains the findings.'),
            t(f"Du entwickelst ein Gerät? {b.ref('10')} beginnt mit der passenden Vorlage.", f"You develop a device? <a href=\"#ch10\">Chapter 10</a> starts with the right template."),
            t(f"Du nimmst ein Gerät in Betrieb? {b.ref('15')} macht aus der EDS eine DCF.", f"You commission a device? <a href=\"#ch15\">Chapter 15</a> turns the EDS into a DCF.")))


def read(b, chapter):
    t, ui, k = b.t, b.ui, b.k
    chapter("4",
        t("Links wählst du ein Objekt, rechts siehst du seine Details. In der Mitte steht das Gerät, darunter das Ergebnis der Prüfung.",
          "Select an object on the left and see its details on the right. The device is in the middle, with the validation result below."),
        b.shot("overview", t("Hauptfenster mit geöffneter Datei sample-node.dcf", "Main window with the open file sample-node.dcf"),
               marks=[(1, 1065, 25), (2, 25, 212), (3, 285, 72), (4, 250, 560), (5, 700, 384), (6, 1070, 450), (7, 700, 753), (8, 1100, 787)]),
        b.cap(t("Die Beispieldatei <code>sample-node.dcf</code> mit dem ausgewählten Objekt <code>0x1018</code>.", "The sample file <code>sample-node.dcf</code> with object <code>0x1018</code> selected.")),
        b.legend(
            (t("Befehlsleiste.", "Command bar."), t("Neu, Öffnen, Speichern, Rückgängig, Prüfen und die Suche. Ganz rechts stellst du Design und Sprache um.", "New, open, save, undo, validate and the search. At the far right you change theme and language.")),
            (t("Ansichten.", "Views."), t(f"Dokumente, Ordnerprüfung und Vergleich. {k('Ctrl', '1')} bis {k('3')} wechseln dorthin.", f"Documents, folder validation and comparison. {k('Ctrl', '1')} to {k('3')} switch to them.")),
            (t("Reiter.", "Tabs."), t("Jede geöffnete Datei hat ihren eigenen. Ein Punkt neben dem Namen heißt: Es gibt nicht gespeicherte Änderungen.", "Every open file has its own. A dot beside the name means that there are unsaved changes.")),
            (t("Objektverzeichnis.", "Object dictionary."), t("Alle Objekte als Baum oder Tabelle. Der Farbbalken zeigt den Bereich, zum Beispiel das Kommunikationsprofil.", "All objects as a tree or a table. The colour bar shows the area, for example the communication profile.")),
            (t("Gerät und Datei.", "Device and file."), t("Hersteller, Produkt, Node-ID und die Angaben zur Datei. Ein Stift heißt: Diesen Wert kannst du ändern.", "Vendor, product, node-ID and the facts about the file. A pencil means that you can change the value.")),
            (t("Objekt.", "Object."), t("Typ, Zugriff, Standardwert und Grenzen des ausgewählten Objekts, bei einer DCF auch der konfigurierte Wert.", "Type, access, default value and limits of the selected object, in a DCF also the configured value.")),
            (t("Validierung.", "Validation."), t("Fehler und Warnungen der Datei. Hier exportierst du sie auch als Bericht.", "Errors and warnings of the file. You also export them as a report here.")),
            (t("Statusleiste.", "Status bar."), t("Was zuletzt passiert ist, dazu Version und Zoom.", "What happened last, with the version and the zoom."))),
        b.note(t(f"<strong>Schneller zum Ziel:</strong> {k('Ctrl', 'K')} öffnet die Befehlspalette. Tippe einen Index wie <code>1018</code>, um direkt zum Objekt zu springen.",
                 f"<strong>The fast way:</strong> {k('Ctrl', 'K')} opens the command palette. Type an index such as <code>1018</code> to go straight to the object.")))

    box = (49, 94, 320, 230)
    b.page(f'<h2 style="margin-top:0">{t("Die Schaltflächen über dem Objektverzeichnis", "The buttons above the object dictionary")}</h2>',
        b.two(b.shot("overview", t("Kopf des Objektverzeichnisses", "Header of the object dictionary"), box=box,
                     marks=[(1, "AddObjectButton", -.35, .5), (2, "SourceButton", .5, -.35), (3, "PdosButton", .5, -.35), (4, "ProfileButton", .5, -.35), (5, "TableViewButton", .5, 1.35), (6, "FilterButton", 1.25, .5)]),
            b.legend(
                (t("Hinzufügen.", "Add."), t(f"Neues Objekt oder Subobjekt, siehe {b.ref('12')}.", f"New object or sub-object, see {b.ref('12')}.")),
                (t("Quelltext.", "Source."), t(f"Der Text der Datei statt der Geräteübersicht, siehe {b.ref('7')}.", f"The text of the file in place of the device overview, see {b.ref('7')}.")),
                ("PDOs.", t(f"Was die PDOs übertragen, siehe {b.ref('13')}.", f"What the PDOs carry, see {b.ref('13')}.")),
                (t("Profil.", "Profile."), t(f"Pflichtobjekte des Geräteprofils, siehe {b.ref('14')}.", f"The objects the device profile requires, see {b.ref('14')}.")),
                (t("Baum oder Tabelle.", "Tree or table."), t(f"Zwei Darstellungen derselben Objekte, siehe {b.ref('6')}.", f"Two views of the same objects, see {b.ref('6')}.")),
                (t("Filter.", "Filter."), t("Blendet aus, was du gerade nicht brauchst.", "Hides what you do not need right now.")), cls="one"), "92mm 1fr"),
        f'<h2>{t("Farben und Zeichen", "Colours and marks")}</h2>',
        b.table((t("Zeichen", "Mark"), t("Bedeutung", "Meaning")),
            (f'<strong style="color:var(--petrol)">▍</strong>{t("Petrol", "Teal")}', t("Kommunikationsprofil, <code>0x1000</code> bis <code>0x1FFF</code>", "Communication profile, <code>0x1000</code> to <code>0x1FFF</code>")),
            (f'<strong style="color:var(--amber)">▍</strong>{t("Bernstein", "Amber")}', t("herstellerspezifische Objekte, <code>0x2000</code> bis <code>0x5FFF</code>", "manufacturer-specific objects, <code>0x2000</code> to <code>0x5FFF</code>")),
            (f'<strong style="color:var(--blue)">▍</strong>{t("Blau", "Blue")}', t("Geräteprofil, ab <code>0x6000</code>", "device profile, from <code>0x6000</code>")),
            (t("Warndreieck am Objekt", "Triangle at an object"), t("Das Objekt oder eines seiner Subobjekte hat einen Befund: rot bei einem Fehler, sonst bernsteinfarben.", "The object or one of its sub-objects has a finding: red for an error, otherwise amber.")),
            (t("Punkt am Reiter", "Dot on a tab"), t("Die Datei hat nicht gespeicherte Änderungen.", "The file has unsaved changes.")),
            (t("Stift", "Pencil"), t("Der Wert lässt sich ändern. Fehlt der Stift, kann das Dateiformat die Änderung nicht aufnehmen.", "The value can be changed. Without a pencil, the file format cannot take the change.")),
            widths=("30%", "70%")),
        f'<h2>{t("Platz schaffen", "Making room")}</h2><p>',
        t("Die Trennlinien zwischen den Bereichen lassen sich ziehen. Der Pfeil rechts in der Zeile „Validierung“ klappt die Befundliste ein und aus. In einem schmalen Fenster kürzt das Programm zuerst die Beschriftungen in der Befehlsleiste. Alle Befehle bleiben erreichbar.",
          "You can drag the dividers between the areas. The arrow at the right of the “Validation” line folds the list of findings in and out. In a narrow window the application first drops the captions in the command bar. All commands stay within reach."),
        "</p>",
        b.note(t("<strong>Auf dem Mac</strong> gibt es alle Befehle zusätzlich in der Menüleiste. Unter Windows und Linux sind die Befehlsleiste und die Befehlspalette der Weg dorthin.",
                 "<strong>On a Mac</strong> all commands are also in the menu bar. On Windows and Linux, use the command bar and the command palette.")))

    chapter("5",
        t("Du kannst beliebig viele Dateien gleichzeitig öffnen, auch in verschiedenen Formaten. Beim nächsten Start sind sie wieder da.",
          "You can open as many files as you like at the same time, in different formats too. They are back at the next start."),
        b.shot("tabs", t("Drei geöffnete Dateien, eine davon geändert", "Three open files, one of them changed"), marks=[(1, 100, 100), (2, "ModifiedDot", .5, -2.6), (3, 706, 72)], box=(0, 0, 1240, 560)),
        b.legend(
            (t("Format.", "Format."), t("Das Schild am Reiter nennt EDS, DCF, XDD oder XDC.", "The badge on the tab says EDS, DCF, XDD or XDC.")),
            (t("Geändert.", "Changed."), t("Der Punkt verschwindet, sobald du speicherst oder die Änderungen zurücknimmst.", "The dot goes when you save or take the changes back.")),
            (t("Schließen.", "Close."), t(f"Mit dem Kreuz oder {k('Ctrl', 'W')}. Bei nicht gespeicherten Änderungen fragt das Programm nach.", f"With the cross or {k('Ctrl', 'W')}. The application asks if there are unsaved changes."))),
        f'<h2>{t("Vier Wege, eine Datei zu öffnen", "Four ways to open a file")}</h2>',
        b.bullets(
            t(f"{ui('Action_Open')} in der Befehlsleiste oder {k('Ctrl', 'O')}", f"{ui('Action_Open')} in the command bar or {k('Ctrl', 'O')}"),
            t("Datei aus dem Explorer oder Finder ins Fenster ziehen", "Drag a file from Explorer or Finder into the window"),
            t("Doppelklick oder „Öffnen mit“ im Dateimanager", "Double click or “Open with” in the file manager"),
            t(f"Zuletzt geöffnete Dateien auf der Startseite oder in der Befehlspalette ({k('Ctrl', 'K')})", f"Recent files on the welcome page or in the command palette ({k('Ctrl', 'K')})")),
        f'<h2>{t("Die letzte Sitzung", "The last session")}</h2><p>',
        t("Startest du ohne Datei, öffnen sich die Reiter vom letzten Mal in derselben Reihenfolge. Eine Datei, die es nicht mehr gibt, wird übersprungen; die Statusleiste nennt die Zahl. Was du nicht gespeichert hattest, ist nicht dabei: Die Datei kommt so zurück, wie sie auf der Festplatte liegt.",
          "If you start without a file, the tabs of the last time open in the same order. A file that is gone is skipped; the status bar says how many. What you had not saved is not included: the file comes back as it is on disk."), "</p>",
        f'<h2>{t("Zeichensatz", "Character encoding")}</h2><p>',
        t(f"Die Dateikarte nennt den Zeichensatz, mit dem die Datei gelesen wurde. Ältere EDS-Dateien enthalten oft Umlaute, ohne den Zeichensatz zu nennen. Dann steht dort „angenommen“. Gespeichert wird immer im selben Zeichensatz.",
          f"The file card names the encoding the file was read with. Older EDS files often contain special characters without naming an encoding. The card then says “assumed”. The file is always saved in the same encoding."), "</p>")

    chapter("6",
        t("Ein Objektverzeichnis hat schnell mehrere hundert Einträge. Suche, Tabelle, Filter und Befehlspalette bringen dich zum richtigen.",
          "An object dictionary easily has several hundred entries. Search, table, filter and command palette take you to the right one."),
        b.shot("table", t("Objektverzeichnis als Tabelle", "Object dictionary as a table"), box=(0, 0, 1240, 610), marks=[(1, "TableViewButton", .5, -.45), (2, "ObjectTableHeader", .985, .25), (3, "RowSummary", -.12, .5)]),
        b.legend(
            (t("Umschalten.", "Switch."), t("Baum und Tabelle zeigen dieselben Objekte. Die Auswahl bleibt beim Wechsel erhalten.", "Tree and table show the same objects. The selection is kept when you switch.")),
            (t("Sortieren.", "Sort."), t("Klicke auf eine Spalte. Der zweite Klick kehrt die Reihenfolge um.", "Click a column. The second click reverses the order.")),
            (t("Zählen.", "Count."), t("So viele Einträge bleiben nach Suche und Filter übrig.", "This many entries remain after search and filter."))),
        f'<h2>{t("Suchen", "Search")}</h2><p>',
        t(f"{k('Ctrl', 'F')} setzt den Cursor ins Suchfeld. Baum und Tabelle zeigen dann nur noch, was passt. Du kannst einen Teil des Namens eingeben oder eine Adresse in jeder üblichen Schreibweise:",
          f"{k('Ctrl', 'F')} puts the cursor into the search box. Tree and table then show only what matches. Type a part of the name or an address in any common notation:"), "</p>",
        b.table((t("Eingabe", "Input"), t("Findet", "Finds")),
            ("<code>position</code>", t("alle Einträge mit „position“ im Namen", "all entries with “position” in their name")),
            ("<code>1018</code>, <code>0x1018</code>, <code>1018h</code>", t("Objekt <code>0x1018</code> mit seinen Subobjekten", "object <code>0x1018</code> with its sub-objects")),
            ("<code>1018:1</code>, <code>0x1018:01</code>", t("nur dieses Subobjekt", "only this sub-object")),
            widths=("42%", "58%")),
        b.shot("search", t("Suche nach position", "Search for position"), box=(0, 0, 1240, 285)))

    b.page(f'<h2 style="margin-top:0">{t("Filtern", "Filter")}</h2>',
        b.two(b.shot("filter", t("Filter mit zwei gewählten Bedingungen", "Filter with two conditions chosen"), box=(49, 94, 560, 430)),
            "<p>" + t(f"Hier bleiben nur Einträge mit Zugriff <code>ro</code>, die sich in ein PDO mappen lassen. Aus 71 Einträgen werden 6.", "Only entries with access <code>ro</code> that can be mapped into a PDO are left here: 6 out of 71.") + "</p><p>"
            + t("Mehrere Werte in einer Zeile erweitern das Ergebnis, zum Beispiel <code>ro</code> und <code>rw</code>. Verschiedene Zeilen schränken es ein.", "Several values in one row widen the result, for example <code>ro</code> and <code>rw</code>. Different rows narrow it.") + "</p><p>"
            + t(f"Die Zahl an der Schaltfläche sagt, wie viele Bedingungen aktiv sind. {ui('Filter_Clear')} hebt alle auf.", f"The number on the button says how many conditions are active. {ui('Filter_Clear')} removes them all.") + "</p>", "100mm 1fr"),
        f'<h2>{t("Befehlspalette", "Command palette")}</h2>',
        b.two("<p>" + t(f"{k('Ctrl', 'K')} öffnet ein Eingabefeld für alles: Tippe einen Index und drücke {k('Enter')}, um zum Objekt zu springen.", f"{k('Ctrl', 'K')} opens one box for everything: type an index and press {k('Enter')} to go to the object.") + "</p><p>"
            + t(f"Oder tippe einen Teil eines Befehls, etwa <code>export</code>. Rechts steht sein Tastenkürzel, falls es eines gibt. Auch zuletzt geöffnete Dateien findest du hier.", f"Or type a part of a command, such as <code>export</code>. Its shortcut is shown on the right if it has one. Recent files are here too.") + "</p>",
            b.shot("palette-commands", t("Befehlspalette mit der Eingabe export", "Command palette with the input export"), box=(300, 60, 640, 190)), "62mm 1fr"),
        f'<h2>{t("Kopieren und mehrere Zeilen auswählen", "Copy, and select several rows")}</h2>',
        b.two(b.shot("menu", t("Kontextmenü eines Objekts", "Context menu of an object"), box=(260, 420, 270, 240)),
            "<p>" + t(f"Ein Rechtsklick auf ein Objekt kopiert seinen Index, <code>Index:Subindex</code> oder die ganze Zeile als CSV oder Markdown.", f"A right click on an object copies its index, <code>index:sub-index</code> or the whole row as CSV or Markdown.") + "</p><p>"
            + t(f"In der Tabelle wählst du mit {k('Shift')} und {k('Ctrl')} mehrere Zeilen aus, mit {k('Ctrl', 'A')} alle. {k('Ctrl', 'C')} kopiert die Adressen aller ausgewählten Zeilen untereinander.", f"In the table, select several rows with {k('Shift')} and {k('Ctrl')}, or all with {k('Ctrl', 'A')}. {k('Ctrl', 'C')} copies the addresses of all selected rows, one per line.") + "</p><p>"
            + t(f"Was du mit mehreren Objekten auf einmal ändern kannst, steht in {b.ref('11')}.", f"What you can change for several objects at once is in {b.ref('11')}.") + "</p>", "58mm 1fr"))

    chapter("7",
        t("Rechts steht alles, was die Datei über das ausgewählte Objekt sagt. Der Quelltext daneben zeigt, wo es steht.",
          "The panel on the right holds everything the file says about the selected object. The source text shows where it says so."),
        b.two(b.shot("details", t("Details von 0x2000 in einer DCF", "Details of 0x2000 in a DCF"), box=(900, 94, 340, 600),
                     marks=[(1, "CopyMenuButton", -.35, .5), (2, "PdoChoice", 1.12, .5), (3, "DetailValueRange", .85, .5), (4, "HighLimitField", .73, .5), (5, "ValueField", .55, .5)]),
            b.legend(
                (t("Kopieren.", "Copy."), t("Index, Adresse oder die ganze Zeile.", "Index, address or the whole row.")),
                (t("Zugriff und PDO-Mapping.", "Access and PDO mapping."), t("Beides änderst du direkt, die Auswahl gilt sofort.", "Change both directly; a choice applies at once.")),
                (t("Wertebereich.", "Value range."), t("Er ergibt sich aus dem Datentyp, hier <code>INTEGER16</code>.", "It follows from the data type, here <code>INTEGER16</code>.")),
                (t("Grenzen.", "Limits."), t("Was der Hersteller zulässt. Zahlen stehen dezimal und hexadezimal da, die Schreibweise der Datei zuerst.", "What the vendor allows. Numbers are shown in decimal and hexadecimal, the notation of the file first.")),
                (t("Konfigurierter Wert.", "Configured value."), t("Nur in DCF und XDC: der Wert für diesen Knoten. Darunter steht, was die Grenzen erlauben.", "Only in DCF and XDC: the value for this node. Below it you see what the limits allow.")), cls="one")
            + b.note(t("<strong><code>$NODEID</code></strong> steht für die Node-ID. In einer DCF rechnet das Programm den Ausdruck aus und zeigt das Ergebnis daneben. In einer EDS bleibt er stehen, weil die Node-ID dort noch nicht feststeht.",
                       "<strong><code>$NODEID</code></strong> stands for the node-ID. In a DCF the application evaluates the expression and shows the result beside it. In an EDS it stays as it is, because the node-ID is not known yet.")), "78mm 1fr"),
        f'<h2>{t("Zugriffsarten", "Access types")}</h2>',
        b.table(None,
            ("<code>ro</code>, <code>const</code>", t("nur lesen; <code>const</code> ändert sich nie", "read only; <code>const</code> never changes")),
            ("<code>wo</code>", t("nur schreiben", "write only")),
            ("<code>rw</code>", t("lesen und schreiben", "read and write")),
            ("<code>rwr</code>, <code>rww</code>", t("lesen und schreiben, im PDO aber nur gesendet (<code>rwr</code>) oder nur empfangen (<code>rww</code>)", "read and write, but in a PDO only sent (<code>rwr</code>) or only received (<code>rww</code>)")),
            widths=("24%", "76%")))

    b.page(f'<h2 style="margin-top:0">{t("Der Quelltext", "The source text")}</h2><p>',
        t(f"Die Schaltfläche {ui('View_Source')} über dem Objektverzeichnis blendet den Text der Datei ein. Er ist mit der Auswahl verbunden: Wählst du ein Objekt, springt der Text zu seinem Abschnitt. Klickst du auf eine Zeile, wird ihr Objekt ausgewählt.",
          f"The button {ui('View_Source')} above the object dictionary shows the text of the file. It is linked to the selection: select an object and the text goes to its section. Click a line and its object is selected."), "</p><br>",
        b.shot("edited", t("Quelltext mit markiertem Abschnitt 1017", "Source text with section 1017 marked"), marks=[(1, "SourceButton", .5, -.35), (2, "SourcePreviewNote", .78, .5), (3, 850, 640)]),
        b.legend(
            (t("Ein- und ausblenden.", "Show and hide."), t("Neben dem Baum ersetzt der Quelltext die Geräteübersicht, neben der Tabelle bekommt er einen eigenen Bereich.", "Beside the tree the source replaces the device overview; beside the table it gets an area of its own.")),
            (t("Vorschau.", "Preview."), t("Bei nicht gespeicherten Änderungen siehst du genau den Text, den das Speichern schreiben würde.", "With unsaved changes you see exactly the text that saving would write.")),
            (t("Abschnitt.", "Section."), t("Die Zeilen des ausgewählten Objekts. Zeilen mit einem Befund tragen links ein Warnzeichen.", "The lines of the selected object. Lines with a finding carry a mark on the left."))),
        b.note(t("<strong>Nur zum Lesen:</strong> Im Quelltext selbst tippst du nicht. Änderungen machst du in den Details, damit die Datei gültig bleibt.",
                 "<strong>Read only:</strong> You do not type in the source text itself. You make changes in the details, which keeps the file valid.")))

    chapter("8",
        t("EdsDcf Studio prüft jede Datei beim Öffnen und nach jeder Änderung. Zu einem Befund bekommst du nicht nur die Meldung, sondern auch die Stelle in der Datei und den Weg zur Lösung.",
          "EdsDcf Studio validates every file when you open it and after every change. For each finding you get more than the message: you also see the place in the file and the way to a solution."),
        b.shot("finding", t("Befund OBJ006 mit Quelltext und Befundkarte", "Finding OBJ006 with source text and finding card"),
               marks=[(1, 360, 745), (2, "CopyFindingButton", -1.6, .5), (3, "ShowInSourceButton", 1.12, .5), (4, "QuickFixButton", 1.08, .5)]),
        b.cap(t("In dieser Datei nennt <code>0x1018</code> vier Subindizes, es gibt aber nur drei.", "In this file <code>0x1018</code> declares four sub-indices, but only three exist.")),
        b.two(f'<h2>{t("So gehst du vor", "What to do")}</h2>' + b.steps(
                t(f"<strong>Wähle einen Befund in der Liste.</strong> Das Objekt wird im Baum ausgewählt. {k('F8')} bringt dich zum nächsten Befund, {k('Shift', 'F8')} zurück.", f"<strong>Select a finding in the list.</strong> Its object is selected in the tree. {k('F8')} takes you to the next finding, {k('Shift', 'F8')} back."),
                t(f"<strong>Lies die Befundkarte.</strong> Sie erklärt, was nicht stimmt und warum es wichtig ist. Unter {ui('Finding_Action')} steht der nächste Schritt.", f"<strong>Read the finding card.</strong> It explains what is wrong and why it matters. {ui('Finding_Action')} gives you the next step."),
                t(f"<strong>Sieh dir die Stelle an.</strong> {ui('Finding_ShowInSource')} öffnet den Dateitext und markiert den Abschnitt des Objekts.", f"<strong>Look at the place in the file.</strong> {ui('Finding_ShowInSource')} opens the file text and marks the section of the object."),
                t("<strong>Behebe den Befund.</strong> Gibt es eine eindeutige Korrektur, bietet die Karte sie als Schaltfläche an. Danach prüft das Programm die Datei neu.", "<strong>Fix the finding.</strong> If there is one clear repair, the card offers it as a button. The file is then validated again.")),
            b.shot("fixed", t("OBJ006 behoben", "OBJ006 fixed"), box=(375, 580, 521, 193))
            + b.cap(t("Nach der Korrektur: <code>SubNumber</code> stimmt, und die Prüfung findet keine Probleme mehr.", "After the fix: <code>SubNumber</code> is right, and the validation finds no more issues.")), "1fr 74mm", "margin-top:0"),
        '<div style="margin-top:-3mm">', b.note(t(f"<strong>Noch ist nichts gespeichert.</strong> Mit {k('Ctrl', 'Z')} nimmst du die Korrektur zurück.", f"<strong>Nothing is saved yet.</strong> Press {k('Ctrl', 'Z')} to take the fix back.")), "</div>")

    b.page(f'<h2 style="margin-top:0">{t("Die Befundliste", "The list of findings")}</h2>',
        b.shot("problems", t("Befundliste, nach Objekt gruppiert", "List of findings grouped by object"), box=(375, 513, 521, 260),
               marks=[(1, "WarningsToggle", 1.03, 0), (2, "ProblemFilterBox", .85, .02), (3, "GroupingBox", .5, 0), (4, "ExportReportButton", -.4, .5), (5, "ValidationOptionsButton", .5, -.1)]),
        b.legend(
            (t("Schweregrad.", "Severity."), t("Blendet Fehler oder Warnungen aus.", "Hides errors or warnings.")),
            (t("Suchen.", "Search."), t("Nach Regelcode, Ort oder Wort in der Meldung.", "By rule code, location or a word of the message.")),
            (t("Gruppieren.", "Group."), t("Nach Schweregrad, Regel oder Objekt.", "By severity, rule or object.")),
            (t("Exportieren.", "Export."), t(f"Alle Befunde als Bericht, siehe {b.ref('18')}.", f"All findings as a report, see {b.ref('18')}.")),
            (t("Optionen.", "Options."), t("Zwei zusätzliche Prüfungen ein- und ausschalten.", "Switch two additional checks on and off."))),
        f'<h2>{t("Was geprüft wird", "What is checked")}</h2>',
        b.table((t("Prüfung", "Check"), t("Findet zum Beispiel", "Finds, for example"), t("Gilt für", "Applies to")),
            (t("Modell", "Model"), t("fehlende Pflichtangaben, unzulässige Werte", "missing mandatory entries, values that are not allowed"), t("alle Formate", "all formats")),
            (t("Dateitext", "File text"), t("falsche Zähler, doppelte Abschnitte, Verweise ins Leere; mit Zeilennummer", "wrong counters, duplicate sections, dangling references; with line numbers"), "EDS, DCF"),
            (ui("Problems_CheckProfile")[1:-1], t("Objekte, die das Geräteprofil verlangt und die fehlen", "objects the device profile requires and that are missing"), "EDS, DCF"),
            (ui("Problems_ReaderDiagnostics")[1:-1], t("Stellen, an denen die Datei von der Norm abweicht, aber noch gelesen werden konnte", "places where the file departs from the standard but could still be read"), t("alle Formate", "all formats")),
            widths=("28%", "52%", "20%")),
        f'<h2>{t("Fehler oder Warnung?", "Error or warning?")}</h2><p>',
        t("Ein <strong>Fehler</strong> verletzt die Norm. Andere Werkzeuge können die Datei ablehnen oder falsch lesen. Eine <strong>Warnung</strong> weist auf etwas hin, das wahrscheinlich nicht gewollt ist. Ein Befund, der erst seit dem letzten Speichern besteht, trägt das Schild „Neu“. So siehst du sofort, ob er von dir stammt.",
          "An <strong>error</strong> breaks the standard. Other tools may refuse the file or read it wrongly. A <strong>warning</strong> points to something that is probably not intended. A finding that exists only since the last save carries the badge “New”, so you see at once whether it comes from you."),
        "</p>",
        b.note(t("<strong>Englische Meldungen:</strong> In der Liste steht der Originaltext der Regel auf Englisch, damit du ihn in Berichten und im Netz wiederfindest. Die Befundkarte erklärt ihn in deiner Sprache.",
                 "<strong>Rule codes:</strong> Every rule of the file text check has a code such as <code>OBJ006</code>. The code is the same in reports, in project rules and on the command line, so you can search for it.")))

    chapter("9",
        t("Vor einer Lieferung oder nach einer Änderung an vielen Dateien prüfst du den ganzen Ordner auf einmal.",
          "Before a delivery, or after a change to many files, validate the whole folder at once."),
        b.shot("folder", t("Ergebnis der Ordnerprüfung", "Result of the folder validation"), box=(0, 0, 1240, 680), marks=[(1, "TotalFilesWithErrors", 1.1, .3), (2, "ProgressLabel", 1.2, .4), (3, "OnlyFindingsCheck", 1.1, .5), (4, 1220, 505), (5, "ExportFolderButton", .5, 1.35)]),
        b.legend(
            (t("Zahlen.", "Numbers."), t("Wie viele Dateien Fehler haben, nur Warnungen oder keine Befunde.", "How many files have errors, only warnings or no findings.")),
            (t("Fortschritt.", "Progress."), t("Während der Prüfung kannst du abbrechen und in anderen Ansichten weiterarbeiten.", "While the check runs you can cancel it, or go on working in other views.")),
            (t("Nur Dateien mit Befunden.", "Only files with findings."), t("Blendet alles aus, was in Ordnung ist.", "Hides everything that is clean.")),
            (t("Öffnen.", "Open."), t("Öffnet die Datei in einem Reiter, mit allen Befunden.", "Opens the file in a tab, with all its findings.")),
            (t("Bericht.", "Report."), t("Schreibt das Ergebnis aller Dateien in einen Bericht.", "Writes the result of all files to one report."))),
        f'<h2>{t("Einen Ordner prüfen", "Validate a folder")}</h2>',
        b.steps(
            t(f"<strong>Klicke auf das Ordnersymbol mit dem Haken</strong> in der Befehlsleiste oder wechsle mit {k('Ctrl', '2')} in die Ansicht {ui('Rail_Folder')}.", f"<strong>Click the folder icon with the check mark</strong> in the command bar, or switch to the view {ui('Rail_Folder')} with {k('Ctrl', '2')}."),
            t("<strong>Wähle den Ordner.</strong> Das Programm prüft alle EDS-, DCF-, XDD- und XDC-Dateien darin, auch in Unterordnern.", "<strong>Choose the folder.</strong> The application checks all EDS, DCF, XDD and XDC files in it, including subfolders."),
            t(f"<strong>Öffne die Dateien mit Befunden,</strong> behebe sie und klicke auf {ui('Folder_ValidateAgain')}.", f"<strong>Open the files with findings,</strong> fix them and click {ui('Folder_ValidateAgain')}.")),
        b.note(t("<strong>„Nicht lesbar“</strong> heißt, dass die Datei so beschädigt ist, dass sie sich nicht öffnen lässt. Der Grund steht unter dem Dateinamen.",
                 "<strong>“Unreadable”</strong> means that the file is damaged so badly that it cannot be opened. The reason is below the file name.")))

    b.page(f'<h2 style="margin-top:0">{t("Projektregeln mit <code>edsdcf-check.json</code>", "Project rules with <code>edsdcf-check.json</code>")}</h2><p>',
        t("Nicht jede Regel passt zu jedem Projekt. Lege eine Datei <code>edsdcf-check.json</code> in den Ordner deiner Gerätebeschreibungen oder in einen darüber. Sie ändert die Schwere von Regeln, schaltet sie ab oder nimmt Dateien von der Ordnerprüfung aus.",
          "Not every rule fits every project. Put a file <code>edsdcf-check.json</code> into the folder of your device descriptions or into one above it. It changes the severity of rules, turns them off or excludes files from the folder validation."), "</p>",
        b.code('''{
  "severity": { "VAL005": "none", "PDO004": "warning" },
  "exclude": [ "vendor/**" ],
  "overrides": [
    { "files": [ "legacy/*.eds" ], "severity": { "OBJ010": "warning" } }
  ]
}'''),
        b.table((t("Eintrag", "Entry"), t("Wirkung", "Effect")),
            ("<code>severity</code>", t("Legt je Regel <code>error</code>, <code>warning</code> oder <code>none</code> fest. <code>none</code> schaltet die Regel ab.", "Sets <code>error</code>, <code>warning</code> or <code>none</code> for each rule. <code>none</code> turns the rule off.")),
            ("<code>exclude</code>", t("Diese Dateien überspringt die Ordnerprüfung. Öffnest du eine davon selbst, wird sie trotzdem geprüft.", "The folder validation skips these files. If you open one yourself, it is validated all the same.")),
            ("<code>overrides</code>", t("Andere Einstellungen für einzelne Dateien. Muster gelten ab dem Ordner der JSON-Datei.", "Different settings for some files. Patterns are relative to the folder of the JSON file.")),
            widths=("20%", "80%")),
        f'<h2>{t("Woran du erkennst, dass Projektregeln gelten", "How you see that project rules apply")}</h2>',
        b.shot("rules", t("Validierung mit dem Schild edsdcf-check.json", "Validation with the chip edsdcf-check.json"), box=(375, 525, 521, 130)),
        b.cap(t("Neben der Zahl der Befunde steht ein Schild mit dem Dateinamen. Ein Klick zeigt die geänderten Regeln. Hier ist <code>PDO004</code> nur noch eine Warnung.",
                "A chip with the file name stands beside the number of findings. A click shows the changed rules. Here <code>PDO004</code> is only a warning.")),
        f'<h2>{t("Gut zu wissen", "Good to know")}</h2>',
        b.bullets(
            t("Für jede Datei gilt die nächstgelegene <code>edsdcf-check.json</code>. Sie wird bei jeder Prüfung neu gelesen.", "For every file the nearest <code>edsdcf-check.json</code> applies. It is read again at every validation."),
            t("Die Regeln wirken auf Befunde mit einem Regelcode in EDS- und DCF-Dateien. Bei XDD und XDC ändern sie nichts.", "The rules affect findings with a rule code in EDS and DCF files. They change nothing for XDD and XDC."),
            t("Dieselbe Datei versteht das Befehlszeilenwerkzeug <code>edsdcf-check</code>. Damit prüfst du in einer CI-Pipeline nach denselben Regeln wie am Bildschirm.", "The command line tool <code>edsdcf-check</code> reads the same file. In a CI pipeline you validate by the same rules as on screen."),
            t("Ist die Datei fehlerhaft, prüft das Programm ohne sie und sagt das im Schild und in jedem Bericht.", "If the file is invalid, the application validates without it and says so in the chip and in every report.")))


def create(b, chapter):
    t, ui, k = b.t, b.ui, b.k
    chapter("10",
        t("Ein neues Gerät beginnt mit einer Vorlage. Sie enthält die Objekte, die das Geräteprofil verlangt, und besteht die Prüfung ohne Fehler.",
          "A new device starts from a template. It contains the objects the device profile requires and passes the validation without errors."),
        b.shot("new", t("Auswahl der Vorlage", "Choosing the template"), box=(49, 51, 1191, 722), marks=[(1, 1075, 215), (2, "ChooseSourceButton", 1.08, .5), (3, "CreateButton", -.15, .5)]),
        b.legend(
            (t("Vorlage.", "Template."), t("Das Schild nennt die CiA-Spezifikation, der Text darunter den Umfang.", "The badge names the CiA specification, the text below it says what is included.")),
            (t("Vorhandene EDS.", "Existing EDS."), t("Nimmt ein fertiges Gerät als Vorlage, zum Beispiel für eine Variante.", "Takes a finished device as the template, for example for a variant.")),
            (t("Erstellen.", "Create."), t("Öffnet das neue Gerät als nicht gespeicherten Reiter.", "Opens the new device as an unsaved tab."))),
        f'<h2>{t("Welche Vorlage?", "Which template?")}</h2>',
        b.table((t("Vorlage", "Template"), t("Für", "For")),
            (t("CiA 301 Generisches Gerät", "CiA 301 Generic device"), t("alles ohne eigenes Profil: nur die Objekte, die jedes CANopen-Gerät hat", "anything without a profile of its own: only the objects every CANopen device has")),
            (t("CiA 401 E/A-Modul", "CiA 401 I/O module"), t("digitale Eingänge oder digitale und analoge Ein- und Ausgänge", "digital inputs, or digital and analogue inputs and outputs")),
            (t("CiA 402 Antrieb", "CiA 402 Drive"), t("Position, Geschwindigkeit oder Drehmoment", "position, velocity or torque")),
            (t("CiA 404 Messgerät", "CiA 404 Measuring device"), t("ein analoger Messkanal", "one analogue measuring channel")),
            (t("CiA 406 Drehgeber", "CiA 406 Encoder"), t("absoluter Multiturn-Drehgeber", "absolute multi-turn encoder")),
            (t("CiA 408 Hydraulikventil", "CiA 408 Hydraulic valve"), t("Sollwert für die Schieberposition oder für den Druck", "setpoint for the spool position or for the pressure")),
            widths=("36%", "64%")))

    b.page(f'<h2 style="margin-top:0">{t("Angaben zum Gerät", "About the device")}</h2>',
        b.two(b.shot("new-end", t("Formular für das neue Gerät", "Form for the new device"), box=(190, 60, 680, 650),
                     marks=[(1, "VendorNameBox", .93, 0), (2, "RevisionNumberBox", .9, 0), (3, "BitRateList", .92, .25), (4, "TxPdosBox", .93, 0)]),
            b.legend(
                (t("Hersteller und Produkt.", "Vendor and product."), t("Der Herstellername ist Pflicht. CiA 306 verlangt ihn.", "The vendor name is required. CiA 306 demands it.")),
                (t("Identität.", "Identity."), t("Die Nummern landen auch im Objekt <code>0x1018</code>. Zur Herstellernummer zeigt das Programm, auf wen sie bei CAN in Automation registriert ist. Ohne Herstellernummer meldet die Prüfung eine Warnung.", "The numbers also go into object <code>0x1018</code>. For the vendor number the application shows who it is registered to at CAN in Automation. Without a vendor number the validation shows a warning.")),
                (t("Bitraten.", "Bit rates."), t("Alle, die das Gerät unterstützt. Mindestens eine.", "All that the device supports. At least one.")),
                (t("Anzahl der PDOs.", "Number of PDOs."), t(f"Zusätzliche PDOs sind noch leer. Du mappst sie wie in {b.ref('13')}.", f"Additional PDOs are still empty. Map them as in {b.ref('13')}.")), cls="one"), "100mm 1fr"),
        f'<h2>{t("Das neue Gerät speichern", "Save the new device")}</h2>',
        b.shot("created", t("Neu erstellter Antrieb", "The newly created drive"), box=(0, 0, 900, 330)),
        b.cap(t("Der Antrieb aus der Vorlage CiA 402. Das Schild „nicht gespeichert“ bleibt, bis du ihn sicherst.", "The drive from the CiA 402 template. The badge “not saved” stays until you save it.")), "<p>",
        t(f"{k('Ctrl', 'S')} fragt nach Ordner und Name. Hier entscheidest du auch zwischen EDS und XDD. Ändern kannst du das später nur durch Umwandeln, siehe {b.ref('16')}.",
          f"{k('Ctrl', 'S')} asks for folder and name. This is also where you choose between EDS and XDD. Later you can change that only by converting, see {b.ref('16')}."), "</p>",
        b.note(t(f"<strong>Variante eines Geräts:</strong> Mit {ui('New_ChooseSource')} übernimmst du alle Objekte und Angaben einer EDS. Ändere dann Produktname, Bestellcode und Nummern. Die ursprüngliche Datei bleibt, wie sie ist.",
                 f"<strong>A variant of a device:</strong> {ui('New_ChooseSource')} takes over all objects and data of an EDS. Then change product name, order code and numbers. The original file stays as it is.")))

    chapter("11",
        t("Was einen Stift trägt, kannst du ändern. Das Programm prüft die Eingabe sofort und hält jeden Schritt fest.",
          "Whatever has a pencil can be changed. The application checks your input at once and remembers every step."),
        b.two(b.shot("edit", t("Eingabe des Standardwerts", "Entering the default value"), box=(900, 480, 340, 160))
              + b.cap(t(f"{k('Enter')} übernimmt, {k('Esc')} verwirft.", f"{k('Enter')} applies, {k('Esc')} cancels.")),
              b.shot("edit-error", t("Abgelehnte Eingabe 70000", "Refused input 70000"), box=(900, 480, 340, 160))
              + b.cap(t("70000 passt nicht in <code>UNSIGNED16</code>. Die Eingabe bleibt offen, damit du sie korrigieren kannst.", "70000 does not fit into <code>UNSIGNED16</code>. The input stays open so that you can correct it."))),
        f'<h2>{t("Werte eingeben", "Entering values")}</h2>',
        b.table((t("Schreibweise", "Notation"), t("Beispiel", "Example"), t("Hinweis", "Note")),
            (t("Dezimal", "Decimal"), "<code>1500</code>", t("negative Zahlen mit Minus", "negative numbers with a minus sign")),
            (t("Hexadezimal", "Hexadecimal"), "<code>0x5DC</code>", t("bleibt in der Datei so stehen, wie du es tippst", "stays in the file as you type it")),
            (t("Mit Node-ID", "With node-ID"), "<code>$NODEID+0x180</code>", t("der Ausdruck beginnt mit <code>$NODEID</code>", "the expression starts with <code>$NODEID</code>")),
            (t("Kommazahl", "Real number"), "<code>1.5</code>, <code>1e3</code>", t("immer mit Punkt, für <code>REAL32</code> und <code>REAL64</code>", "for <code>REAL32</code> and <code>REAL64</code>")),
            (t("Leer", "Empty"), "", t("entfernt einen optionalen Wert", "removes an optional value")),
            widths=("24%", "30%", "46%")),
        f'<h2>{t("Werte außerhalb der Grenzen", "Values outside the limits")}</h2>',
        b.two("<p>" + t("Ein Wert, der nicht zum Datentyp passt, wird abgelehnt. Ein Wert, der nur die Grenzen des Herstellers überschreitet, wird übernommen.", "A value that does not fit the data type is refused. A value that only exceeds the vendor’s limits is accepted.") + "</p><p>"
              + t("Du siehst dann eine Warnung unter dem Wert, und die Prüfung meldet <code>VAL004</code>. So bleibt die Entscheidung bei dir.", "You then see a warning below the value, and the validation reports <code>VAL004</code>. The decision stays with you.") + "</p>",
              b.shot("details-outside", t("Konfigurierter Wert 1500 außerhalb der Grenzen", "Configured value 1500 outside the limits"), box=(900, 520, 340, 160)), "1fr 78mm"),
        f'<h2>{t("Rückgängig machen", "Undo")}</h2><p>',
        t(f"{k('Ctrl', 'Z')} nimmt den letzten Schritt zurück, {k('Ctrl', 'Y')} stellt ihn wieder her. Fahre mit der Maus über den Pfeil in der Befehlsleiste, dann siehst du, welche Änderung gemeint ist.",
          f"{k('Ctrl', 'Z')} takes back the last step, {k('Ctrl', 'Y')} restores it. Point at the arrow in the command bar to see which change it means."), "</p>")

    b.page(f'<h2 style="margin-top:0">{t("Mehrere Objekte auf einmal ändern", "Change several objects at once")}</h2>',
        b.two(b.shot("multi", t("Karte für drei ausgewählte Objekte", "Card for three selected objects"), box=(900, 94, 340, 320)),
            "<p>" + t(f"Wähle in der Tabelle mehrere Zeilen aus. Rechts erscheint eine gemeinsame Karte für Zugriff, PDO-Mapping und die beiden <code>ObjFlags</code>.", f"Select several rows in the table. A common card for access, PDO mapping and the two <code>ObjFlags</code> appears on the right.") + "</p><p>"
            + t("Haben die Objekte verschiedene Werte, steht dort „Gemischt“. Deine Auswahl gilt für alle Zeilen, die sie annehmen können, und zählt als ein Schritt.", "If the objects have different values, it says “Mixed”. Your choice applies to all rows that can take it, and counts as one step.") + "</p>", "78mm 1fr"),
        f'<h2>{t("Angaben zu Gerät und Datei", "Device and file data")}</h2>',
        b.two("<p>" + t("In der Baumansicht stehen in der Mitte die Karten der Datei, solange der Quelltext ausgeblendet ist. Auch hier führt der Stift zur Eingabe.", "In the tree view, with the source hidden, the middle shows the cards of the file. Here too, the pencil leads to the input.") + "</p><p>"
            + t("Weiter unten folgen die Gerätedetails mit Herstellernummer und unterstützten Bitraten, bei einer DCF auch die Inbetriebnahme. Änderst du dort die Node-ID, rechnet das Programm die davon abhängigen Werte neu aus.", "Further down are the device details with vendor number and supported bit rates, and for a DCF the commissioning data. If you change the node-ID there, the application recalculates the values that depend on it.") + "</p><p>"
            + t("Dateiname, Zeichensatz und die Datumsangaben pflegt das Programm beim Speichern selbst.", "File name, encoding and dates are maintained by the application when it saves.") + "</p>",
            b.shot("card", t("Gerätekarte einer DCF", "Device card of a DCF"), box=(380, 100, 500, 330)), "1fr 88mm"),
        f'<h2>{t("Speichern", "Save")}</h2>',
        b.bullets(
            t(f"<strong>{k('Ctrl', 'S')} schreibt nur, was du geändert hast.</strong> Kommentare, Leerzeilen, Reihenfolge und Zeichensatz bleiben. In git siehst du nur die Zeilen, um die es geht.", f"<strong>{k('Ctrl', 'S')} writes only what you changed.</strong> Comments, blank lines, order and encoding stay. In git you see only the lines in question."),
            t("<strong>Die vorherige Fassung</strong> liegt danach als <code>.bak</code> neben der Datei.", "<strong>The previous version</strong> is then beside the file as <code>.bak</code>."),
            t(f"<strong>{k('Ctrl', 'Shift', 'S')} speichert unter einem anderen Namen.</strong> Das Format bleibt dabei gleich.", f"<strong>{k('Ctrl', 'Shift', 'S')} saves under another name.</strong> The format stays the same."),
            t("<strong>Hat ein anderes Programm die Datei geändert,</strong> überschreibt EdsDcf Studio sie nicht. Speichere deine Fassung dann unter einem anderen Namen.", "<strong>If another program changed the file,</strong> EdsDcf Studio does not overwrite it. Save your version under another name then."),
            t("<strong>Passt eine Eingabe nicht,</strong> speichert das Programm nicht, sondern zeigt dir die Stelle.", "<strong>If an input is not valid,</strong> the application does not save but shows you the place.")),
        b.note(t("<strong>Grenzen bei XDD und XDC:</strong> Bestellcode, Revisionsnummer und die Angaben zu Upload- und Download-Dateien lassen sich dort nicht verlustfrei schreiben. Deshalb fehlt an diesen Stellen der Stift.",
                 "<strong>Limits of XDD and XDC:</strong> Order code, revision number and the upload and download files cannot be written there without loss. That is why these places have no pencil.")))

    chapter("12",
        t("Das Objektverzeichnis wächst mit deinem Gerät. Du kannst einzelne Objekte anlegen, verschieben und ganze Gruppen aus anderen Dateien übernehmen.",
          "The object dictionary grows with your device. You can create single objects, move them, and take whole groups over from other files."),
        b.two(b.shot("add", t("Formular für ein neues Objekt", "Form for a new object"), box=(49, 94, 320, 440)),
            b.steps(
                t("<strong>Klicke auf das Plus</strong> über dem Objektverzeichnis.", "<strong>Click the plus</strong> above the object dictionary."),
                t("<strong>Gib den Index ein,</strong> hexadezimal, mit oder ohne <code>0x</code>. Ist er schon vergeben, sagt das Programm es dir.", "<strong>Enter the index</strong> in hexadecimal, with or without <code>0x</code>. If it is taken, the application tells you."),
                t("<strong>Vergib Name, Objekttyp und Datentyp.</strong> Der Datentyp entfällt bei <code>ARRAY</code>, <code>RECORD</code> und <code>DOMAIN</code>.", "<strong>Set name, object type and data type.</strong> An <code>ARRAY</code>, <code>RECORD</code> or <code>DOMAIN</code> has no data type here."),
                t(f"<strong>Klicke auf {ui('Form_Add')}.</strong> Das neue Objekt ist ausgewählt, und du kannst rechts Werte und Grenzen ergänzen.", f"<strong>Click {ui('Form_Add')}.</strong> The new object is selected, and you can add values and limits on the right."))
            + b.note(t("<strong>Subobjekte:</strong> Mit <code>2001:03</code> im Feld „Index“ legst du ein Subobjekt an. Ein Rechtsklick auf das <code>ARRAY</code> oder <code>RECORD</code> führt ebenfalls dorthin.",
                       "<strong>Sub-objects:</strong> Type <code>2001:03</code> into the “Index” box to add a sub-object. A right click on the <code>ARRAY</code> or <code>RECORD</code> gets you there too.")), "78mm 1fr"),
        f'<h2>{t("Womit ein neues Objekt beginnt", "What a new object starts with")}</h2>',
        b.bullets(
            t("Ein <code>VAR</code> ist lesbar und schreibbar (<code>rw</code>) und nicht PDO-mappbar.", "A <code>VAR</code> is readable and writable (<code>rw</code>) and not PDO-mappable."),
            t("Ein <code>ARRAY</code> oder <code>RECORD</code> hat zuerst nur Subindex 0. Dessen Zähler führt das Programm mit.", "An <code>ARRAY</code> or <code>RECORD</code> has only sub-index 0 at first. The application keeps its counter up to date."),
            t("Ein <code>DEFTYPE</code> beschreibt einen Datentyp. Sein Index liegt zwischen 0001 und 025F.", "A <code>DEFTYPE</code> describes a data type. Its index is from 0001 to 025F."),
            t("In welche Objektliste der EDS es gehört, entscheidet das Programm anhand des Index.", "The application decides from the index which object list of the EDS it belongs to.")),
        f'<h2>{t("Duplizieren, verschieben, entfernen", "Duplicate, move, remove")}</h2>',
        b.table((t("Befehl im Kontextmenü", "Command in the context menu"), t("Was passiert", "What happens")),
            (ui("Action_Duplicate")[1:-1], t("Legt eine Kopie mit allen Subobjekten unter einem neuen Index an.", "Creates a copy with all sub-objects at a new index.")),
            (ui("Action_Move")[1:-1], t("Gibt dem Objekt einen neuen Index. PDO-Mappings, die darauf zeigen, ziehen mit um.", "Gives the object a new index. PDO mappings that point to it move along.")),
            (ui("Action_Remove")[1:-1], t(f"Entfernt es ohne Rückfrage. {k('Ctrl', 'Z')} holt es zurück. Subindex 0 lässt sich nicht einzeln entfernen.", f"Removes it without asking. {k('Ctrl', 'Z')} brings it back. Sub-index 0 cannot be removed on its own.")),
            widths=("32%", "68%")))

    b.page(f'<h2 style="margin-top:0">{t("Objekte aus einer anderen Quelle einfügen", "Insert objects from another source")}</h2>',
        b.shot("insert", t("Objekte aus der Vorlage CiA 402 auswählen", "Choosing objects from the CiA 402 template"), box=(49, 94, 1191, 679), marks=[(1, "SourceBox", -.05, .5), (2, 230, 432), (3, "InsertButton", -.12, .5)]),
        b.steps(
            t(f"<strong>Wähle die Quelle.</strong> Klicke auf das Plus und dann auf {ui('Action_InsertObjects')}. Quelle ist eine Vorlage oder über {ui('Insert_ChooseFile')} jede andere Gerätebeschreibung.", f"<strong>Choose the source.</strong> Click the plus and then {ui('Action_InsertObjects')}. The source is a template or, with {ui('Insert_ChooseFile')}, any other device description."),
            t("<strong>Hake die Objekte an.</strong> Was deine Datei schon enthält, ist grau. Es wird nie ersetzt.", "<strong>Tick the objects.</strong> What your file already has is greyed out. It is never replaced."),
            t("<strong>Füge sie ein.</strong> Alle zusammen sind ein Schritt und lassen sich gemeinsam zurücknehmen.", "<strong>Insert them.</strong> Together they are one step and can be taken back together.")),
        f'<h2>{t("Eigene Objektgruppen", "Your own object groups")}</h2><p>',
        t(f"Brauchst du dieselben Objekte in mehreren Geräten, wähle sie in der Tabelle aus und klicke auf {ui('Action_SaveObjectGroup')}. Die Gruppe ist eine gewöhnliche EDS-Datei. Du kannst sie im Team weitergeben und beim Einfügen als Quelle wählen.",
          f"If you need the same objects in several devices, select them in the table and click {ui('Action_SaveObjectGroup')}. The group is an ordinary EDS file. You can share it with your team and choose it as the source when inserting."), "</p>",
        b.note(t(f"<strong>Kompakt gespeicherte Objekte:</strong> Manche EDS-Dateien fassen gleichartige Subobjekte mit <code>CompactSubObj</code> in einem Abschnitt zusammen. Um sie einzeln zu ändern, wähle im Kontextmenü {ui('Action_ExpandObject')}. Die Datei bekommt dann für jedes Subobjekt einen eigenen Abschnitt.",
                 f"<strong>Compact objects:</strong> Some EDS files put sub-objects of the same kind into one section with <code>CompactSubObj</code>. To change them one by one, choose {ui('Action_ExpandObject')} from the context menu. The file then gets a section for every sub-object.")))

    chapter("13",
        t("Die PDO-Ansicht zeichnet jedes Telegramm maßstäblich: 8 Byte breit, jedes gemappte Objekt so lang wie seine Bits. Du siehst sofort, was noch hineinpasst.",
          "The PDO view draws every frame to scale: 8 bytes wide, every mapped object as long as its bits. You see at once what still fits."),
        b.shot("pdo-drag", t("PDO-Ansicht, ein Objekt wird auf RPDO 1 gezogen", "PDO view, an object is being dragged onto RPDO 1"), marks=[(1, "PdosButton", .5, -.5), (2, 330, 757), (3, 850, 232)]),
        b.cap(t("<code>0x6060</code> wird auf RPDO 1 gezogen. Das PDO leuchtet auf, weil dort noch 16 Bit frei sind.", "<code>0x6060</code> is being dragged onto RPDO 1. The PDO lights up because 16 bits are still free there.")),
        f'<h2>{t("Ein Objekt mappen", "Map an object")}</h2>',
        b.steps(
            t("<strong>Blende die PDOs ein.</strong> Die Schaltfläche dafür liegt über dem Objektverzeichnis.", "<strong>Show the PDOs.</strong> The button is above the object dictionary."),
            t("<strong>Wähle das Objekt im Baum oder in der Tabelle.</strong> Ziehen lassen sich nur PDO-mappbare Objekte, für die irgendwo Platz ist.", "<strong>Select the object in the tree or table.</strong> Only PDO-mappable objects that fit somewhere can be dragged."),
            t(f"<strong>Zieh es auf ein PDO.</strong> Ohne Ziehen geht es auch: Klicke am PDO auf {ui('Pdo_Map', '<code>0x6060:00</code>')}.", f"<strong>Drag it onto a PDO.</strong> It also works without dragging: click {ui('Pdo_Map', '<code>0x6060:00</code>')} at the PDO.")),
        b.two(b.shot("pdo-after", t("RPDO 1 mit drei gemappten Objekten", "RPDO 1 with three mapped objects"), box=(396, 201, 479, 318)),
            t("<strong>Fertig gemappt.</strong> Das Objekt belegt jetzt Bit 48 bis 55, und 8 Bit sind noch frei. Den fehlenden Eintrag im Mapping-Parameter <code>0x1600</code> hat das Programm gleich mit angelegt.",
              "<strong>Mapped.</strong> The object now takes bits 48 to 55, and 8 bits are still free. The application also created the missing entry in the mapping parameter <code>0x1600</code>.")
            + b.note(t(f"<strong>Wieder entfernen:</strong> Wähle den Eintrag im PDO und drücke {k('Del')}. Die folgenden Einträge rücken auf.", f"<strong>Remove it again:</strong> Select the entry in the PDO and press {k('Del')}. The entries behind it move up.")), "84mm 1fr", "margin-top:4mm"))

    b.page(f'<h2 style="margin-top:0">{t("Eine PDO-Karte lesen", "Reading a PDO card")}</h2>',
        b.two(b.shot("pdo-long", t("TPDO 2 mit 80 gemappten Bits", "TPDO 2 with 80 mapped bits"), box=(396, 130, 480, 540), marks=[(1, 655, 160), (2, 820, 215), (3, 850, 345), (4, 610, 423), (5, 640, 550)]),
            b.legend(
                (t("Parameter.", "Parameters."), t("Kommunikations- und Mapping-Parameter. Ein Klick auf den Index wählt das Objekt aus.", "Communication and mapping parameter. A click on the index selects the object.")),
                (t("Übertragung.", "Transmission."), t("COB-ID, Übertragungsart, Sperrzeit und Ereignis-Timer, mit der Bedeutung in Worten.", "COB-ID, transmission type, inhibit time and event timer, with their meaning in words.")),
                (t("Telegramm.", "Frame."), t("Das Lineal zählt Bytes. Rot umrandet ist, was nicht mehr in die 64 Bit passt.", "The ruler counts bytes. A red outline marks what no longer fits into the 64 bits.")),
                (t("Einträge.", "Entries."), t("Dieselben Objekte als Liste mit ihren Bits. „Auch in TPDO 1“ ist nur ein Hinweis, bei Antrieben ist das üblich.", "The same objects as a list with their bits. “Also in TPDO 1” is only a hint; this is common in drives.")),
                (t("Ohne Mapping.", "Without mapping."), t("Fehlt der Mapping-Parameter, sagt die Karte das.", "If the mapping parameter is missing, the card says so.")), cls="one"), "86mm 1fr"),
        f'<h2>{t("Empfangen oder senden", "Receive or send")}</h2><p>',
        t("Die Richtung gilt immer aus Sicht des Geräts. Ein <strong>RPDO</strong> empfängt das Gerät, zum Beispiel einen Sollwert. Ein <strong>TPDO</strong> sendet es, zum Beispiel einen Istwert. Deshalb passt ein Objekt mit Zugriff <code>ro</code> nur in ein TPDO.",
          "The direction is always seen from the device. The device receives an <strong>RPDO</strong>, for example a setpoint. It sends a <strong>TPDO</strong>, for example an actual value. That is why an object with access <code>ro</code> fits only into a TPDO."), "</p>",
        f'<h2>{t("Reihenfolge ändern", "Change the order")}</h2><p>',
        t("Wähle einen Eintrag aus. Mit den Pfeilen daneben rückt er nach vorn oder nach hinten. Ziehst du ein neues Objekt auf einen vorhandenen Eintrag, landet es davor.",
          "Select an entry. The arrows beside it move it towards the start or the end. If you drop a new object on an existing entry, it goes before that one."), "</p>",
        f'<h2>{t("EDS oder DCF?", "EDS or DCF?")}</h2><p>',
        t("In einer EDS änderst du das Standard-Mapping des Geräts, in einer DCF das Mapping dieses einen Knotens. Nimmst du in einer DCF einen Eintrag heraus, bleibt sein Subobjekt mit dem Wert 0 stehen, weil das Gerät es weiterhin hat.",
          "In an EDS you change the default mapping of the device, in a DCF the mapping of this one node. If you take out an entry in a DCF, its sub-object stays with the value 0, because the device still has it."), "</p>",
        b.note(t(f"<strong>Abgeschaltete PDOs</strong> tragen ein Schild. Bei ihnen ist Bit 31 der COB-ID gesetzt. {ui('Pdo_MapFixed')} erscheint, wenn der Mapping-Parameter nur lesbar ist.",
                 f"<strong>PDOs that are switched off</strong> carry a chip. Bit 31 of their COB-ID is set. {ui('Pdo_MapFixed')} appears when the mapping parameter is read-only.")))

    chapter("14",
        t("Ein Geräteprofil wie CiA 402 schreibt Objekte vor. Die Profilansicht zeigt, welche davon fehlen, und legt sie auf Wunsch an.",
          "A device profile such as CiA 402 prescribes objects. The profile view shows which of them are missing and creates them if you wish."),
        b.shot("profile", t("Profilansicht mit zwei fehlenden Objekten", "Profile view with two missing objects"), marks=[(1, "ProfileButton", .5, -.5), (2, "ProfileSummary", .7, .5), (3, 895, 208), (4, 700, 335), (5, "ProfileChip", 1.25, .5)]),
        b.cap(t("In diesem Antrieb fehlen zwei Pflichtobjekte. Dieselben zwei meldet auch die Prüfung.", "This drive lacks two required objects. The validation reports the same two.")),
        b.legend(
            (t("Profil einblenden.", "Show the profile."), t("Die dritte Schaltfläche über dem Objektverzeichnis.", "The third button above the object dictionary.")),
            (t("Ergebnis.", "Result."), t("Wie viele der Pflichtobjekte fehlen.", "How many of the required objects are missing.")),
            (t("Hinzufügen.", "Add."), t("Das Plus legt ein Objekt an, die Schaltfläche darüber alle fehlenden auf einmal.", "The plus creates one object, the button above it all missing ones at once.")),
            (t("Pflicht und optional.", "Required and optional."), t("Ein Klick auf ein vorhandenes Objekt wählt es aus. Die optionalen klappst du unten auf.", "A click on an existing object selects it. Unfold the optional ones at the bottom.")),
            (t("Geprüftes Profil.", "Checked profile."), t("Das Schild nennt das Profil, gegen das die Datei geprüft wurde.", "The chip names the profile the file was checked against."))),
        f'<h2>{t("Woher das Programm das Profil kennt", "How the application knows the profile")}</h2><p>',
        t("Das Profil steht im Gerätetyp, Objekt <code>0x1000</code>. Nennt er kein bekanntes Profil, sagt die Ansicht das. Welche Objekte Pflicht sind, hängt auch vom Gerät ab: Ein Antrieb im Positionsmodus braucht andere als einer im Drehmomentmodus.",
          "The profile is in the device type, object <code>0x1000</code>. If it names no known profile, the view says so. Which objects are required also depends on the device: a drive in position mode needs others than one in torque mode."), "</p>",
        b.note(t("<strong>Nur EDS und DCF:</strong> Für XDD und XDC gibt es die Profilansicht nicht. Wandle die Datei in eine EDS oder DCF um, wenn du sie brauchst.",
                 "<strong>EDS and DCF only:</strong> The profile view is not available for XDD and XDC. Convert the file to EDS or DCF if you need it.")))


def use(b, chapter):
    t, ui, k = b.t, b.ui, b.k
    chapter("15",
        t("Die EDS beschreibt den Gerätetyp, die DCF ein bestimmtes Gerät in deinem Netz. EdsDcf Studio leitet sie in einem Schritt ab.",
          "The EDS describes the device type, the DCF one particular device in your network. EdsDcf Studio derives it in one step."),
        b.shot("dcf", t("Formular DCF erstellen", "The Create DCF form"), box=(200, 94, 890, 520), marks=[(1, "NodeIdBox", .93, 0), (2, "BitRateBox", .8, 0), (3, "NodeNameBox", .96, 0), (4, "NetNumberBox", .93, 0)]),
        b.legend(
            ("Node-ID.", t("1 bis 127, jede nur einmal im Netz.", "1 to 127, each only once in the network.")),
            (t("Bitrate.", "Bit rate."), t("Zur Wahl stehen die Bitraten, die das Gerät unterstützt.", "The choice is limited to the bit rates the device supports.")),
            (t("Knotenname.", "Node name."), t("Zum Beispiel der Einbauort. Ohne Namen meldet die Prüfung eine Warnung.", "For example where the device is installed. Without a name the validation shows a warning.")),
            (t("Netzwerk.", "Network."), t("Name und Nummer, falls deine Anlage mehrere Netze hat.", "Name and number, if your plant has several networks."))),
        f'<h2>{t("So gehst du vor", "What to do")}</h2>',
        b.steps(
            t(f"<strong>Öffne die EDS</strong> und klicke in der Gerätekarte auf {ui('Action_CreateDcf')}.", f"<strong>Open the EDS</strong> and click {ui('Action_CreateDcf')} in the device card."),
            t(f"<strong>Fülle das Formular aus</strong> und klicke auf {ui('Dcf_Create')}. Die DCF öffnet sich in einem neuen Reiter, die EDS bleibt unverändert.", f"<strong>Fill in the form</strong> and click {ui('Dcf_Create')}. The DCF opens in a new tab; the EDS stays as it is."),
            t(f"<strong>Trage die Werte für diesen Knoten ein.</strong> Jedes Objekt hat jetzt die Zeile {ui('Detail_Value')}. Der Standardwert bleibt daneben sichtbar.", f"<strong>Enter the values for this node.</strong> Every object now has the row {ui('Detail_Value')}. The default value stays visible beside it."),
            t(f"<strong>Speichere mit {k('Ctrl', 'S')}.</strong> Mit dieser Datei richten Konfigurationswerkzeuge oder ein CANopen-Manager den Knoten ein.", f"<strong>Save with {k('Ctrl', 'S')}.</strong> Configuration tools or a CANopen manager set up the node with this file.")))

    b.page(f'<h2 style="margin-top:0">{t("Die fertige DCF", "The finished DCF")}</h2>',
        b.shot("dcf-created", t("Neu erstellte DCF neben der EDS", "New DCF beside the EDS"), box=(0, 51, 1240, 500), marks=[(1, 530, 72), (2, 700, 285)]),
        b.legend(
            (t("Eigener Reiter.", "A tab of its own."), t("Der Name kommt von der EDS. Beim Speichern kannst du ihn ändern, etwa in <code>valve-5.dcf</code>.", "The name comes from the EDS. You can change it when saving, for example to <code>valve-5.dcf</code>.")),
            (t("Knoten.", "Node."), t("Node-ID, Bitrate und Knotenname änderst du später hier mit dem Stift.", "Change node-ID, bit rate and node name here later with the pencil."))),
        f'<h2>{t("Werte mit <code>$NODEID</code>", "Values with <code>$NODEID</code>")}</h2><p>',
        t("Viele COB-IDs hängen von der Node-ID ab. In der EDS steht dann ein Ausdruck, in der DCF zusätzlich das Ergebnis für diesen Knoten:",
          "Many COB-IDs depend on the node-ID. The EDS then holds an expression, the DCF also the result for this node:"), "</p>",
        b.table((t("Objekt", "Object"), t("Standardwert in der EDS", "Default value in the EDS"), t("Konfigurierter Wert für Node-ID 5", "Configured value for node-ID 5")),
            ("<code>0x1400:01</code>", "<code>$NODEID+0x200</code>", "<code>0x205</code>"),
            ("<code>0x1800:01</code>", "<code>$NODEID+0x180</code>", "<code>0x185</code>"), widths=("26%", "37%", "37%")), "<p>",
        t("Änderst du die Node-ID der DCF, rechnet das Programm diese Werte im selben Schritt neu aus. Die Statusleiste sagt, wie viele es waren.",
          "If you change the node-ID of the DCF, the application recalculates these values in the same step. The status bar says how many there were."), "</p>",
        f'<h2>{t("Mehrere gleiche Geräte", "Several identical devices")}</h2><p>',
        t(f"Erstelle für jeden Knoten eine eigene DCF aus derselben EDS. Mit dem Vergleich in {b.ref('17')} siehst du danach, worin sich zwei Knoten unterscheiden.",
          f"Create a DCF of its own for every node from the same EDS. The comparison in {b.ref('17')} then shows how two nodes differ."), "</p>",
        b.note(t(f"<strong>Nur geänderte Werte ansehen:</strong> Der Filter hat bei einer DCF die Auswahl {ui('Filter_Configured')}.", f"<strong>See only configured values:</strong> For a DCF the filter offers {ui('Filter_Configured')}.")))

    chapter("16",
        t("Manche Werkzeuge lesen nur EDS, andere nur XDD. EdsDcf Studio wandelt in beide Richtungen um und sagt genau, was dabei verloren geht.",
          "Some tools read only EDS, others only XDD. EdsDcf Studio converts in both directions and says exactly what is lost."),
        b.shot("convert", t("XDD aus einer EDS mit der Liste der Abweichungen", "XDD from an EDS with the list of differences"), box=(0, 0, 1240, 530), marks=[(1, 540, 95), (2, "ConversionToggle", 1.1, .5), (3, "ConversionEntries", .93, .1)]),
        b.legend(
            (t("Neuer Reiter.", "New tab."), t("Das Ergebnis ist ein neues Dokument, noch nicht gespeichert. Die Quelle bleibt unverändert.", "The result is a new document, not saved yet. The source stays as it is.")),
            (t("Abweichungen.", "Differences."), t("Die Zahl steht immer da, die Liste blendest du ein und aus.", "The number is always there; show or hide the list.")),
            (t("Einträge.", "Entries."), t("Was nicht übernommen, geändert oder hinzugefügt wurde. Ein Klick springt zum Objekt.", "What was not carried over, changed or added. A click goes to the object."))),
        f'<h2>{t("Mögliche Umwandlungen", "Possible conversions")}</h2>',
        b.table((t("Umwandlung", "Conversion"), t("Beide beschreiben", "Both describe")),
            (t("EDS nach XDD, XDD nach EDS", "EDS to XDD, XDD to EDS"), t("einen Gerätetyp", "a device type")),
            (t("DCF nach XDC, XDC nach DCF", "DCF to XDC, XDC to DCF"), t("einen konfigurierten Knoten", "a configured node")),
            widths=("50%", "50%")),
        f'<h2>{t("So gehst du vor", "What to do")}</h2>',
        b.steps(
            t(f"<strong>Klicke in der Gerätekarte auf {ui('Action_Convert', 'XDD')}.</strong> Der Name der Schaltfläche richtet sich nach dem Format der Datei.", f"<strong>Click {ui('Action_Convert', 'XDD')} in the device card.</strong> The caption depends on the format of the file."),
            t("<strong>Sieh dir die Abweichungen an.</strong> Kommentare und herstellereigene Schlüssel einer EDS haben in XDD zum Beispiel keinen Platz.", "<strong>Look at the differences.</strong> Comments and vendor-specific keys of an EDS, for example, have no place in XDD."),
            t("<strong>Speichere das Ergebnis,</strong> wenn nichts Wichtiges fehlt.", "<strong>Save the result</strong> if nothing important is missing.")),
        b.note(t("<strong>Behalte die Originaldatei.</strong> Eine Hin- und Rückumwandlung stellt nicht wieder her, was das andere Format nicht aufnehmen konnte.", "<strong>Keep the original file.</strong> Converting there and back does not restore what the other format could not hold.")))

    chapter("17",
        t("Was hat sich zwischen zwei Fassungen geändert? Der Vergleich antwortet Objekt für Objekt statt Zeile für Zeile, auch über Formate hinweg.",
          "What changed between two versions? The comparison answers object by object instead of line by line, across formats too."),
        b.shot("compare", t("Vergleich zweier EDS-Dateien", "Comparison of two EDS files"), box=(0, 0, 1240, 560), marks=[(1, "LeftBox", .75, .5), (2, "SwapButton", .5, 1.35), (3, "DescriptionsToggle", .5, -.45), (4, 1118, 398), (5, "TakeSeveralRightButton", 1.7, .5)]),
        b.legend(
            (t("Zwei Seiten.", "Two sides."), t("Wähle ein offenes Dokument oder über das Ordnersymbol eine Datei.", "Choose an open document, or a file with the folder icon.")),
            (t("Tauschen.", "Swap."), t("Vertauscht links und rechts.", "Exchanges left and right.")),
            (t("Arten.", "Kinds."), t("Werte, Struktur und beschreibende Texte einzeln ein- und ausblenden.", "Show or hide values, structure and descriptive text separately.")),
            (t("Übernehmen.", "Take over."), t("Die Pfeile kopieren den Unterschied nach links oder rechts.", "The arrows copy the difference to the left or right.")),
            (t("Alle auf einmal.", "All at once."), t("Übernimmt alles, was die Liste gerade zeigt, oder die ausgewählten Zeilen.", "Takes over everything the list shows, or the selected rows."))),
        f'<h2>{t("Vergleichen und übernehmen", "Compare and take over")}</h2>',
        b.steps(
            t(f"<strong>Öffne die Ansicht mit {k('Ctrl', '3')}</strong> und wähle links die alte, rechts die neue Fassung.", f"<strong>Open the view with {k('Ctrl', '3')}</strong> and choose the old version on the left, the new one on the right."),
            t("<strong>Lies die Liste.</strong> Jede Zeile nennt das Objekt und darunter die Werte beider Seiten. Ein Doppelklick zeigt es im Dokument.", "<strong>Read the list.</strong> Every row names the object and below it the values of both sides. A double click shows it in its document."),
            t(f"<strong>Übernimm, was du brauchst.</strong> {k('Alt', '→')} kopiert die ausgewählten Zeilen nach rechts, {k('Alt', '←')} nach links. Das ist eine gewöhnliche Änderung: Du kannst sie zurücknehmen und musst sie speichern.", f"<strong>Take over what you need.</strong> {k('Alt', '→')} copies the selected rows to the right, {k('Alt', '←')} to the left. This is an ordinary change: you can undo it, and you have to save it.")),
        b.note(t("<strong>Was nicht als Unterschied zählt:</strong> Reihenfolge, Kommentare und Schreibweise. <code>0x10</code> und <code>16</code> sind gleich. Bei verschiedenen Formaten wird nur verglichen, was beide ausdrücken können.",
                 "<strong>What does not count as a difference:</strong> order, comments and notation. <code>0x10</code> and <code>16</code> are equal. For different formats, only what both can express is compared.")))

    b.page(f'<h2 style="margin-top:0">{t("Als Vergleichswerkzeug für git", "As a diff tool for git")}</h2><p>',
        t("Liegen deine Gerätebeschreibungen in git, zeigt EdsDcf Studio, was ein Commit am Gerät geändert hat. Richte es einmal ein:",
          "If your device descriptions are in git, EdsDcf Studio shows what a commit changed in the device. Set it up once:"), "</p>",
        b.code("git config --global difftool.edsdcf.cmd 'EdsDcfStudio --diff \"$LOCAL\" \"$REMOTE\"'"), "<p>",
        t("Ersetze <code>EdsDcfStudio</code> durch den vollen Pfad, wenn das Programm nicht im <code>PATH</code> liegt:", "Replace <code>EdsDcfStudio</code> with the full path if the application is not on the <code>PATH</code>:"), "</p>",
        b.table(None, ("Microsoft Store", "<code>edsdcf-studio</code>"), ("macOS", "<code>\"/Applications/EdsDcf Studio.app/Contents/MacOS/EdsDcfStudio\"</code>"), widths=("26%", "74%")),
        f'<h2>{t("Danach vergleichst du so", "Then compare like this")}</h2>',
        b.code(t("# Arbeitskopie mit dem letzten Stand im Index\n", "# working tree against the index\n") + "git difftool -y -t edsdcf -- '*.eds' '*.dcf'\n\n" + t("# zwei Commits\n", "# two commits\n") + "git difftool -y -t edsdcf HEAD~1 HEAD -- '*.xdd' '*.xdc'"),
        b.bullets(
            t("Für jede geänderte Datei öffnet sich ein Fenster. Schließe es, dann zeigt git die nächste.", "A window opens for every changed file. Close it and git shows the next one."),
            t("Links steht die ältere Fassung. Sie ist eine Kopie, die git danach löscht.", "The older version is on the left. It is a copy that git deletes afterwards."),
            t("Ist rechts die Datei aus deiner Arbeitskopie, kannst du Unterschiede dorthin übernehmen und speichern.", "If the file on the right is from your working tree, you can take differences over into it and save."),
            t("Bei neuen und gelöschten Dateien fehlt eine Seite. Die Statusleiste sagt das.", "New and deleted files have only one side. The status bar says so.")),
        f'<h2>{t("Ohne git", "Without git")}</h2><p>', t("Derselbe Aufruf vergleicht zwei beliebige Dateien:", "The same call compares any two files:"), "</p>",
        b.code("EdsDcfStudio --diff device-1.0.eds device-1.1.eds"),
        f'<h2>{t("Den Vergleich weitergeben", "Share the comparison")}</h2><p>',
        t(f"{ui('Action_ExportReport')} über der Liste schreibt sie als HTML oder Markdown. Das passt zum Beispiel in die Versionshinweise eines Geräts oder in eine Freigabe.",
          f"{ui('Action_ExportReport')} above the list writes it as HTML or Markdown, for example for the release notes of a device or an approval."), "</p>",
        b.note(t(f"<strong>EDS gegen DCF:</strong> Auch das geht. Das Programm vergleicht dann die konfigurierten Werte der DCF mit den Standardwerten der EDS. So siehst du, was an diesem Knoten vom Auslieferungszustand abweicht.",
                 f"<strong>EDS against DCF:</strong> This works too. The application then compares the configured values of the DCF with the default values of the EDS, so you see where this node departs from the factory settings.")))

    chapter("18",
        t("Für Kollegen ohne EdsDcf Studio, für die Dokumentation oder für ein Prüfprotokoll schreibst du Berichte in gängigen Formaten.",
          "For colleagues without EdsDcf Studio, for documentation or for a test record, you write reports in common formats."),
        b.table((t("Bericht", "Report"), t("Wo", "Where"), t("Formate", "Formats")),
            (t("<strong>Prüfbericht</strong> einer Datei", "<strong>Validation report</strong> of a file"), t("Zeile „Validierung“, Symbol mit dem Pfeil", "“Validation” line, icon with the arrow"), "HTML, Markdown, SARIF, JSON"),
            (t("<strong>Ordnerbericht</strong>", "<strong>Folder report</strong>"), t(f"Ansicht {ui('Rail_Folder')}", f"View {ui('Rail_Folder')}"), "HTML, Markdown, SARIF, JSON"),
            (t("<strong>Vergleichsbericht</strong>", "<strong>Comparison report</strong>"), t(f"Ansicht {ui('Rail_Compare')}", f"View {ui('Rail_Compare')}"), "HTML, Markdown"),
            (t("<strong>Objektverzeichnis</strong>", "<strong>Object dictionary</strong>"), t(f"Befehlspalette, {ui('Palette_ExportDictionary')}", f"Command palette, {ui('Palette_ExportDictionary')}"), "HTML, Markdown, CSV"),
            (t("<strong>PDO-Tabelle</strong>", "<strong>PDO table</strong>"), t("PDO-Ansicht, oben rechts", "PDO view, top right"), "HTML, Markdown"),
            widths=("30%", "42%", "28%")),
        f'<h2>{t("Das Objektverzeichnis als Tabelle", "The object dictionary as a table")}</h2>',
        b.shot("report-dictionary", t("HTML-Bericht des Objektverzeichnisses", "HTML report of the object dictionary")),
        b.cap(t("Der Anfang des HTML-Berichts. Er folgt dem hellen oder dunklen Design des Browsers und lässt sich drucken.", "The start of the HTML report. It follows the light or dark theme of the browser and can be printed.")),
        f'<h2>{t("Welches Format wofür", "Which format for what")}</h2>',
        b.table(None,
            ("<strong>HTML</strong>", t("zum Lesen, Drucken und Verschicken; eine einzelne Datei ohne Verweise nach außen", "to read, print and send; a single file without external references")),
            ("<strong>Markdown</strong>", t("für Wikis, Merge Requests und Dokumentation in git", "for wikis, pull requests and documentation in git")),
            ("<strong>CSV</strong>", t("für Tabellenprogramme und eigene Auswertungen; UTF-8, mit Komma getrennt", "for spreadsheets and your own evaluation; UTF-8, separated by commas")),
            ("<strong>SARIF</strong>", t("für Code-Scanning, zum Beispiel in GitHub: Befunde erscheinen an der Zeile", "for code scanning, for example in GitHub: findings appear at their line")),
            ("<strong>JSON</strong>", t("für eigene Skripte, mit gleichbleibenden Feldnamen", "for your own scripts, with stable property names")),
            widths=("18%", "82%")))

    b.page(f'<h2 style="margin-top:0">{t("Der Prüfbericht", "The validation report")}</h2>',
        b.shot("report-validation", t("HTML-Prüfbericht", "HTML validation report")),
        b.cap(t("Neben den Befunden nennt der Bericht, welche Prüfungen gelaufen sind, die Programmversion und den Zeitpunkt.", "Besides the findings, the report names the checks that ran, the application version and the time.")),
        f'<h2>{t("Die PDO-Tabelle", "The PDO table")}</h2>',
        b.shot("report-pdos", t("HTML-Bericht der PDOs", "HTML report of the PDOs"), box=(0, 0, 1100, 510)),
        b.cap(t("Auf die Übersicht folgt je PDO eine Tabelle mit den gemappten Objekten.", "The overview is followed by a table of the mapped objects for every PDO.")),
        b.bullets(
            t("Ein Bericht enthält immer alle Befunde, auch die gerade ausgeblendeten.", "A report always contains all findings, including those that are hidden at the moment."),
            t("Nicht gespeicherte Änderungen sind enthalten: Der Bericht zeigt das Dokument, wie du es siehst.", "Unsaved changes are included: the report shows the document as you see it.")),
        b.note(t("<strong>Berichte sind immer auf Englisch,</strong> unabhängig von der Sprache des Programms. So bleiben sie vergleichbar und lassen sich maschinell auswerten.",
                 "<strong>Reports are always in English,</strong> whatever the language of the application. This keeps them comparable and easy to process.")))


def appendix(b, chapter):
    t, ui, k = b.t, b.ui, b.k

    def m(text):
        return f"<kbd>{text}</kbd>"

    chapter("A", t("Alle Tastenkürzel auf einer Seite.", "All keyboard shortcuts on one page."),
        b.table((t("Aktion", "Action"), "Windows, Linux", "macOS"),
            (t("Neu, Öffnen", "New, open"), f"{k('Ctrl', 'N')}, {k('Ctrl', 'O')}", f"{m('⌘ N')}, {m('⌘ O')}"),
            (t("Speichern, Speichern unter", "Save, save as"), f"{k('Ctrl', 'S')}, {k('Ctrl', 'Shift', 'S')}", f"{m('⌘ S')}, {m('⇧ ⌘ S')}"),
            (t("Reiter schließen", "Close tab"), k("Ctrl", "W"), m("⌘ W")),
            (t("Rückgängig", "Undo"), k("Ctrl", "Z"), m("⌘ Z")),
            (t("Wiederholen", "Redo"), f"{k('Ctrl', 'Y')} {t('oder', 'or')} {k('Ctrl', 'Shift', 'Z')}", m("⇧ ⌘ Z")),
            (t("Wert bearbeiten", "Edit value"), k("F2"), m("F2")),
            (t("Eingabe übernehmen, verwerfen", "Apply input, cancel input"), f"{k('Enter')}, {k('Esc')}", f"{m('↩')}, {m('esc')}"),
            (t("Objekt oder PDO-Eintrag entfernen", "Remove object or PDO entry"), k("Del"), m("⌘ ⌫")+t(", im PDO ", ", in a PDO ")+m("⌫")),
            (t("Befehlspalette, zum Index springen", "Command palette, go to index"), k("Ctrl", "K"), m("⌘ K")),
            (t("Suchen", "Search"), k("Ctrl", "F"), m("⌘ F")),
            (t("Nächster, vorheriger Befund", "Next, previous finding"), f"{k('F8')}, {k('Shift', 'F8')}", f"{m('F8')}, {m('⇧ F8')}"),
            (t("Dokumente, Ordnerprüfung, Vergleich", "Documents, folder validation, compare"), f"{k('Ctrl', '1')}, {k('2')}, {k('3')}", f"{m('⌘ 1')}, {m('2')}, {m('3')}"),
            (t("Unterschied nach links, rechts übernehmen", "Take a difference over to the left, right"), f"{k('Alt', '←')}, {k('Alt', '→')}", f"{m('⌥ ←')}, {m('⌥ →')}"),
            (t("Vergrößern, verkleinern, Originalgröße", "Zoom in, zoom out, actual size"), f"{k('Ctrl', '+')}, {k('Ctrl', '−')}, {k('Ctrl', '0')}", f"{m('⌘ +')}, {m('⌘ −')}, {m('⌘ 0')}"),
            (t("Alle Zeilen auswählen (Tabelle)", "Select all rows (table)"), k("Ctrl", "A"), m("⌘ A")),
            (t("Mehrere Zeilen auswählen (Tabelle)", "Select several rows (table)"), f"{k('Shift')} {t('oder', 'or')} {k('Ctrl')} + {t('Klick', 'click')}", f"{m('⇧')} {t('oder', 'or')} {m('⌘')} + {t('Klick', 'click')}"),
            (t("Adressen kopieren (Tabelle)", "Copy addresses (table)"), k("Ctrl", "C"), m("⌘ C")),
            (t("Dieses Handbuch öffnen", "Open this manual"), k("F1"), m("F1")),
            widths=("38%", "37%", "25%")),
        b.note(t(f"<strong>Während du tippst,</strong> gehören {k('Ctrl', 'Z')} und {k('Ctrl', 'Y')} zum Textfeld. Drücke {k('Enter')} oder {k('Esc')}, dann gelten sie wieder für das Dokument.",
                 f"<strong>While you are typing,</strong> {k('Ctrl', 'Z')} and {k('Ctrl', 'Y')} belong to the text box. Press {k('Enter')} or {k('Esc')}, and they apply to the document again.")))

    chapter("B", t("Alle drei Einstellungen gelten sofort und bleiben beim nächsten Start erhalten.", "All three settings apply at once and are kept for the next start."),
        b.two(b.shot("language", t("Auswahl der Sprache", "Choosing the language"), box=(960, 0, 280, 380)),
            f'<h2 style="margin-top:0">{t("Sprache", "Language")}</h2><p>'
            + t("Klicke auf die Flagge rechts in der Befehlsleiste. EdsDcf Studio spricht Deutsch, Englisch, Französisch, Spanisch, Italienisch, Chinesisch, Koreanisch und Japanisch.", "Click the flag at the right of the command bar. EdsDcf Studio speaks English, German, French, Spanish, Italian, Chinese, Korean and Japanese.") + "</p><p>"
            + t(f"{ui('Language_System')} folgt der Sprache des Betriebssystems. Fachbegriffe aus den Dateien wie <code>UNSIGNED32</code> bleiben in jeder Sprache gleich.", f"{ui('Language_System')} follows the language of the operating system. Technical terms from the files such as <code>UNSIGNED32</code> are the same in every language.") + "</p>"
            + f'<h2>{t("Zoom", "Zoom")}</h2><p>'
            + t(f"{k('Ctrl', '+')} und {k('Ctrl', '−')} ändern die Größe der ganzen Oberfläche von 50 bis 200 %. {k('Ctrl', '0')} oder ein Klick auf die Prozentzahl unten rechts stellt 100 % wieder her.", f"{k('Ctrl', '+')} and {k('Ctrl', '−')} change the size of the whole interface from 50 to 200%. {k('Ctrl', '0')} or a click on the percentage at the bottom right restores 100%.") + "</p>", "68mm 1fr"),
        f'<h2>{t("Design", "Theme")}</h2>',
        b.shot("dark", t("Hauptfenster im dunklen Design", "Main window in the dark theme"), box=(0, 0, 1240, 640)),
        b.cap(t("Das dunkle Design. Mit dem Symbol neben der Flagge wählst du hell, dunkel oder wie das Betriebssystem.", "The dark theme. The icon beside the flag switches between light, dark and the setting of the operating system.")))

    chapter("C", t("Wenn etwas nicht klappt, findest du hier, was du selbst tun kannst und wie du ein Problem meldest.", "If something does not work, this page says what you can do and how to report a problem."),
        b.two(b.shot("about", t("Info-Fenster", "About panel"), box=(822, 43, 405, 530)),
            "<p>" + t("Das <strong>i</strong> ganz rechts in der Befehlsleiste öffnet die Info. Dort findest du:", "The <strong>i</strong> at the far right of the command bar opens the About panel. There you find:") + "</p>"
            + b.bullets(
                t(f"<strong>Version und System.</strong> {ui('About_Copy')} legt alles in die Zwischenablage.", f"<strong>Version and system.</strong> {ui('About_Copy')} puts it all on the clipboard."),
                t(f"<strong>Handbuch.</strong> Öffnet dieses PDF, wie {k('F1')}. Es liegt dem Programm bei und braucht kein Netz.", f"<strong>Manual.</strong> Opens this PDF, like {k('F1')}. It comes with the application and needs no network."),
                t(f"<strong>{ui('About_ReportIssue')[1:-1]}.</strong> Führt zur Fehlerliste des Projekts auf GitHub.", f"<strong>{ui('About_ReportIssue')[1:-1]}.</strong> Leads to the project’s issue tracker on GitHub."))
            + f'<h2>{t("Nach einem Absturz", "After a crash")}</h2><p>'
            + t(f"Stürzt das Programm ab, schreibt es <code>crash-report.txt</code> in den Ordner der Einstellungen. Beim nächsten Start weist die Statusleiste darauf hin, und in der Info erscheint eine Karte mit {ui('About_CrashCopy')} und {ui('About_CrashDelete')}.", f"If the application crashes, it writes <code>crash-report.txt</code> to the settings folder. At the next start the status bar mentions it, and the About panel shows a card with {ui('About_CrashCopy')} and {ui('About_CrashDelete')}.") + "</p><p>"
            + t("Der Bericht bleibt auf deinem Rechner. Du entscheidest, ob du ihn einer Meldung beilegst.", "The report stays on your computer. You decide whether to attach it to an issue.") + "</p>", "82mm 1fr"),
        f'<h2>{t("Häufige Fragen", "Frequent questions")}</h2>',
        b.table(None,
            (t("Ein Wert hat keinen Stift.", "A value has no pencil."), t(f"Das Format kann die Änderung nicht verlustfrei aufnehmen, siehe {b.ref('11')}.", f"The format cannot take the change without loss, see {b.ref('11')}.")),
            (t("Ein Objekt lässt sich nicht ziehen.", "An object cannot be dragged."), t("Entweder ist „PDO-Mapping“ nicht angehakt, oder in keinem PDO dieser Richtung ist genug Platz.", "Either “PDO mapping” is not ticked, or no PDO of that direction has enough room.")),
            (t("Nach dem Öffnen fehlen Objekte.", "Objects are missing after opening."), t(f"Prüfe, ob noch ein Suchtext oder ein Filter aktiv ist.", "Check whether a search text or a filter is still active.")),
            (t("Die Datei lässt sich nicht öffnen.", "The file does not open."), t("Die Statusleiste nennt den Grund.", "The status bar gives the reason.")),
            widths=("36%", "64%")),
        b.note(t('<strong>Problem melden:</strong> <a href="https://github.com/dborgards/eds-dcf-studio/issues">github.com/dborgards/eds-dcf-studio/issues</a>. Hilfreich sind die Schritte bis zum Fehler, die kopierten Details und, wenn möglich, eine Beispieldatei ohne vertrauliche Angaben.',
                 '<strong>Report a problem:</strong> <a href="https://github.com/dborgards/eds-dcf-studio/issues">github.com/dborgards/eds-dcf-studio/issues</a>. Helpful are the steps that lead to it, the copied details and, if possible, a sample file without confidential data.')))

    terms = [
        (t("Zugriffsart", "Access type"), t("Wer das Objekt lesen und schreiben darf, zum Beispiel <code>ro</code> oder <code>rw</code>.", "Who may read and write the object, for example <code>ro</code> or <code>rw</code>.")),
        ("Array", t("Objekt mit mehreren Subobjekten desselben Datentyps.", "Object with several sub-objects of the same data type.")),
        (t("Bitrate", "Bit rate"), t("Geschwindigkeit des CAN-Netzes. Alle Geräte brauchen dieselbe.", "Speed of the CAN network. All devices need the same one.")),
        ("CAN", t("Controller Area Network, das Bussystem, auf dem CANopen aufbaut. Ein Telegramm trägt bis zu 8 Byte.", "Controller Area Network, the bus system CANopen is built on. A frame carries up to 8 bytes.")),
        ("CiA", t("CAN in Automation, der Verband, der die CANopen-Spezifikationen herausgibt.", "CAN in Automation, the organisation that publishes the CANopen specifications.")),
        ("COB-ID", t("Kennung einer Nachricht im Netz, bei PDOs mit zusätzlichen Bits, etwa zum Abschalten.", "Identifier of a message in the network; for PDOs with additional bits, for example to switch them off.")),
        ("DCF", t("Device Configuration File: ein Gerät mit den Werten für einen bestimmten Knoten.", "Device Configuration File: a device with the values for one particular node.")),
        ("EDS", t("Electronic Data Sheet: Beschreibung eines Gerätetyps.", "Electronic Data Sheet: the description of a device type.")),
        (t("Ereignis-Timer", "Event timer"), t("Spätestens nach dieser Zeit wird ein TPDO erneut gesendet.", "After this time at the latest, a TPDO is sent again.")),
        (t("Geräteprofil", "Device profile"), t("Festlegung für eine Geräteart, zum Beispiel CiA 402 für Antriebe.", "Specification for a kind of device, for example CiA 402 for drives.")),
        ("Heartbeat", t("Lebenszeichen, das ein Gerät regelmäßig sendet. Objekt <code>0x1017</code> legt den Abstand fest.", "Sign of life a device sends regularly. Object <code>0x1017</code> sets the interval.")),
        (t("Index, Subindex", "Index, sub-index"), t("Adresse eines Objekts und seiner Teile, geschrieben wie <code>0x1018:01</code>.", "Address of an object and its parts, written like <code>0x1018:01</code>.")),
        ("LSS", t("Layer Setting Services: Node-ID und Bitrate über das Netz einstellen.", "Layer Setting Services: set node-ID and bit rate over the network.")),
        (t("Mapping-Parameter", "Mapping parameter"), t("Objekt, das festlegt, was ein PDO überträgt, zum Beispiel <code>0x1600</code> für RPDO 1.", "Object that defines what a PDO carries, for example <code>0x1600</code> for RPDO 1.")),
        ("Node-ID", t("Nummer eines Geräts im Netz, 1 bis 127.", "Number of a device in the network, 1 to 127.")),
        (t("Objektverzeichnis", "Object dictionary"), t("Alle Daten, die ein CANopen-Gerät nach außen anbietet.", "All data that a CANopen device offers.")),
        ("PDO", t("Process Data Object: überträgt Prozessdaten schnell und ohne Rückfrage. RPDO empfängt, TPDO sendet das Gerät.", "Process Data Object: carries process data quickly and without confirmation. The device receives an RPDO and sends a TPDO.")),
        ("Record", t("Objekt mit Subobjekten verschiedener Datentypen.", "Object with sub-objects of different data types.")),
        ("SDO", t("Service Data Object: liest und schreibt einzelne Objekte, meist zur Konfiguration.", "Service Data Object: reads and writes single objects, mostly for configuration.")),
        (t("Sperrzeit", "Inhibit time"), t("Mindestabstand zwischen zwei Sendungen desselben PDOs.", "Shortest time between two transmissions of the same PDO.")),
        ("SYNC", t("Taktnachricht, nach der sich synchrone PDOs richten.", "Clock message that synchronous PDOs follow.")),
        (t("Übertragungsart", "Transmission type"), t("Legt fest, wann ein PDO gesendet wird: mit SYNC, bei einem Ereignis oder auf Anforderung.", "Defines when a PDO is sent: with SYNC, on an event or on request.")),
        ("Vendor-ID", t("Herstellernummer, vergeben von CAN in Automation. Sie steht in <code>0x1018:01</code>.", "Vendor number, assigned by CAN in Automation. It is in <code>0x1018:01</code>.")),
        ("XDD, XDC", t("Die XML-Gegenstücke zu EDS und DCF nach CiA 311.", "The XML counterparts of EDS and DCF according to CiA 311.")),
    ]
    terms.sort(key=lambda r: r[0].lower().replace("ü", "u").replace("ä", "a"))
    chapter("D", t("Die wichtigsten Begriffe, kurz erklärt.", "The most important terms in brief."),
        b.table(None, *((f"<strong>{a}</strong>", d) for a, d in terms), widths=("26%", "74%"), cls="gloss"))
