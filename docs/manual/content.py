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
            ("5", t("Dateien öffnen, Reiter, Beispiele", "Opening files, tabs, examples")),
            ("6", t("Objekte finden: Baum, Tabelle, Filter", "Finding objects: tree, table, filter")),
            ("7", t("Objektdetails und Quelltext", "Object details and source text")),
            ("8", t("Befunde verstehen und beheben", "Understand and fix findings")),
            ("9", t("Ordner prüfen, Projektregeln", "Folder validation, project rules")),
            ("10", t("Node-IDs und CAN-IDs prüfen", "Check node-IDs and CAN-IDs"))]),
        ("b", t("Erstellen und ändern", "Create and edit"), t("Ein Gerät anlegen und seine Beschreibung pflegen.", "Create a device and maintain its description."), [
            ("11", t("Neues Gerät aus einem Geräteprofil", "A new device from a device profile")),
            ("12", t("Werte bearbeiten und speichern", "Edit values and save")),
            ("13", t("Objekte hinzufügen, verschieben, einfügen", "Add, move and insert objects")),
            ("14", t("PDOs ansehen und mappen", "View and map PDOs")),
            ("15", t("PDO-Telegramme simulieren und testen", "Simulate and test PDO frames")),
            ("16", t("SRDOs von CANopen Safety", "SRDOs of CANopen Safety")),
            ("17", t("Pflichtobjekte des Geräteprofils", "Objects the device profile requires"))]),
        ("c", t("Einsetzen und weitergeben", "Use and share"), t("Konfigurationen ableiten, Versionen beurteilen, Berichte schreiben.", "Derive configurations, judge versions, write reports."), [
            ("18", t("DCF für einen Knoten erstellen", "Create a DCF for a node")),
            ("19", t("Zwischen EDS und XDD umwandeln", "Convert between EDS and XDD")),
            ("20", t("Zwei Dateien vergleichen, auch aus git", "Compare two files, also from git")),
            ("21", t("Ist die neue Version kompatibel?", "Is the new version compatible?")),
            ("22", t("Eine Konfiguration migrieren", "Migrate a configuration")),
            ("23", t("Zielsysteme: Lässt sich die Datei einlesen?", "Target systems: can they import the file?")),
            ("24", t("Berichte und Tabellen exportieren", "Export reports and tables"))]),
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
        + f'<div style="--f:var(--petrol)"><h3>{t("Lesen und prüfen", "Read and validate")}</h3>{t("Objektverzeichnis durchsuchen, Befunde mit Erklärung ansehen, ganze Ordner und ihre Node-IDs prüfen.", "Search the object dictionary, see findings with an explanation, validate whole folders and their node-IDs.")}</div>'
        + f'<div style="--f:var(--amber)"><h3>{t("Erstellen und ändern", "Create and edit")}</h3>{t("Geräte aus Vorlagen anlegen, Werte und Objekte ändern, PDOs mappen und simulieren.", "Create devices from templates, change values and objects, map and simulate PDOs.")}</div>'
        + f'<div style="--f:var(--blue)"><h3>{t("Einsetzen und weitergeben", "Use and share")}</h3>{t("DCF ableiten und migrieren, Formate umwandeln, Versionen vergleichen, Berichte schreiben.", "Derive and migrate a DCF, convert formats, compare versions, write reports.")}</div></div>',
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

    def new(chapter, title, text):
        return f"<strong>{title}</strong>", text, b.ref(chapter)

    b.page(f'<h2 style="margin-top:0">{t("Neu in den Versionen 1.4 bis 1.6", "New in versions 1.4 to 1.6")}</h2><p>',
        t("Du kennst EdsDcf Studio schon? Die Oberfläche ist aufgeräumt: Alle Ansichten haben jetzt Namen, und eine Suche findet Objekte und Funktionen. Diese Tabelle zeigt, was dazugekommen ist.",
          "You already know EdsDcf Studio? The interface has been tidied up: every view has a name now, and one search finds objects and functions. This table shows what has been added."), "</p>",
        b.table((t("Funktion", "Feature"), t("Wofür", "What for"), t("Mehr dazu", "Read more")),
            new("24", t("DBC-Datei", "DBC file"), t("PDOs für einen Bus-Analyser schreiben und mit einer vorhandenen Datei vergleichen", "write the PDOs for a bus analyser, and compare them with a file you already have")),
            new("16", t("Prüfsummen einer EDS", "Signatures in an EDS"), t("auch ohne feste Node-ID prüfen, mit Vorschau", "check them without a fixed node-ID, with a preview")),
            new("4", t("Leiste mit Ansichten", "Bar of views"), t("Übersicht, PDOs, CAN-IDs, Quelltext und mehr, mit Namen unter den Reitern", "overview, PDOs, CAN-IDs, source and more, by name below the tabs")),
            new("6", t("Eine Suche für alles", "One search for everything"), t("findet auch Funktionen, die gerade nicht gehen, und sagt den Grund", "also finds functions that cannot run right now, and says why")),
            new("5", t("Schreibgeschützt öffnen", "Open for review"), t("eine Datei ansehen, ohne sie versehentlich zu ändern", "look at a file without changing it by accident")),
            new("5", t("Beispiele", "Examples"), t("sieben fertige Dateien zum Ausprobieren", "seven ready-made files to try things out")),
            new("10", "CAN-IDs", t("Belegung und Bitraten im Gerät und im Netz", "use in a device or a network, and conflicts of the bit rates")),
            new("12", t("Identität", "Identity"), t("Gerätekopf und Objekt <code>0x1018</code> vergleichen und angleichen", "compare the device header with object <code>0x1018</code> and align them")),
            new("14", t("PDO-Übersicht", "PDO summary"), t("alle PDOs mit belegten und freien Bits in einer Tabelle", "all PDOs with their used and free bits in one table")),
            new("12", t("Mehrere Objekte zugleich", "Several objects at once"), t("jetzt auch Standardwerte und Grenzen ändern", "now also set or remove default values and limits")),
            new("12", t("Reguläre Ausdrücke", "Regular expressions"), t("Muster suchen und Teile davon wieder einsetzen", "search for patterns and reuse parts of them in the new text")),
            new("13", "<code>DEFSTRUCT</code>", t("eigene Strukturen anlegen und die Datentypen ihrer Mitglieder nach Namen wählen", "create your own structures and choose the data types of their members by name")),
            new("16", t("SRDO-Paare ordnen", "Order SRDO pairs"), t("ein Paar nach vorn oder hinten schieben", "move a pair forwards or backwards")),
            new("19", t("Im anderen Format speichern", "Save in the other format"), t("„Speichern unter“ schreibt eine EDS auch als XDD, eine DCF auch als XDC und umgekehrt", "“Save as” also writes an EDS as XDD, a DCF as XDC, and the other way round")),
            new("2", "Installation", t("Installer für Windows, <code>.dmg</code> für macOS und eine Fassung für den Mac App Store", "installer for Windows, <code>.dmg</code> for macOS and a version for the Mac App Store")),
            new("24", t("Vier neue Berichte", "Four new reports"), t("Gerätebericht, Lieferantenprüfbericht, CAN-ID-Tabelle und Gerätearchiv", "device report, supplier acceptance report, CAN-ID table and device archive")),
            widths=("29%", "56%", "15%")),
        f'<h2>{t("Was jetzt woanders ist", "What has moved")}</h2>',
        b.table((t("Bisher", "Before"), t("Jetzt", "Now")),
            (t("Symbole über dem Objektverzeichnis", "Icons above the object dictionary"), t("Leiste mit Ansichten unter den Reitern", "bar of views below the tabs")),
            (t("Exportbefehle an verschiedenen Stellen", "Export commands in several places"), t(f"Menü {ui('Menu_Export')} am rechten Ende dieser Leiste", f"menu {ui('Menu_Export')} at the right end of that bar")),
            (t("„Prüfen“ in der Befehlsleiste", "“Validate” in the command bar"), t("Symbol mit dem kreisförmigen Pfeil in der Zeile „Validierung“", "icon with the circular arrow in the “Validation” line")),
            (t("Ordnersymbol in der Befehlsleiste", "Folder icon in the command bar"), t(f"Ansicht {ui('Rail_FolderShort')} am linken Rand", f"view {ui('Rail_FolderShort')} at the left edge")),
            (t("Karte „Zielkompatibilität“ in der Übersicht", "“Target compatibility” card in the overview"), t(f"Ansicht {ui('View_Targets')}", f"view {ui('View_Targets')}")),
            widths=("48%", "52%")))

    chapter("2",
        t("Unter Windows ist der Microsoft Store der einfachste Weg. Ohne Store nimmst du dort den Installer. Für macOS gibt es ein Disk-Image (<code>.dmg</code>), für Linux ein AppImage, und für alle Systeme Archive, die ohne Installation laufen.",
          "On Windows, the Microsoft Store is the easiest way; without the Store, use the installer. For macOS there is a disk image (<code>.dmg</code>), for Linux an AppImage, and for every system archives that run without installation."),
        f'<h2>{t("Windows aus dem Microsoft Store", "Windows from the Microsoft Store")}</h2><p>',
        t('Suche im Store nach „EdsDcf Studio“ oder öffne <a href="https://apps.microsoft.com/detail/9P1F1LP0388K">apps.microsoft.com/detail/9P1F1LP0388K</a>. Der Store hält das Programm aktuell und verknüpft die vier Dateitypen. Im Terminal startest du es mit <code>edsdcf-studio</code>.',
          'Search the Store for “EdsDcf Studio” or open <a href="https://apps.microsoft.com/detail/9P1F1LP0388K">apps.microsoft.com/detail/9P1F1LP0388K</a>. The Store keeps the application up to date and registers the four file types. In a terminal, start it with <code>edsdcf-studio</code>.'),
        f'</p><h2>{t("Downloads für Windows, macOS und Linux", "Downloads for Windows, macOS and Linux")}</h2><p>',
        t('Alle Dateien liegen auf <a href="https://github.com/dborgards/eds-dcf-studio/releases/latest">github.com/dborgards/eds-dcf-studio/releases</a>. Alles Nötige ist enthalten, auch die .NET-Laufzeit.',
          'All files are on <a href="https://github.com/dborgards/eds-dcf-studio/releases/latest">github.com/dborgards/eds-dcf-studio/releases</a>. They contain everything needed, including the .NET runtime.'),
        '</p>',
        b.table((t("System", "System"), t("Name endet auf", "Name ends with"), t("So startest du es", "How to start it")),
            ("Windows", t("<code>win-x64-setup.exe</code>, bei ARM-Prozessoren <code>win-arm64-setup.exe</code>", "<code>win-x64-setup.exe</code>, for ARM processors <code>win-arm64-setup.exe</code>"), t("Installer ausführen, danach im Startmenü öffnen", "Run the installer, then open it from the Start menu")),
            (t("Windows, Archiv", "Windows, archive"), "<code>win-x64.zip</code>, <code>win-arm64.zip</code>", t("Entpacken, <code>EdsDcfStudio.exe</code> starten", "Extract, run <code>EdsDcfStudio.exe</code>")),
            ("macOS", t("<code>osx-arm64.dmg</code> für Apple Silicon,<br><code>osx-x64.dmg</code> für Intel", "<code>osx-arm64.dmg</code> for Apple silicon,<br><code>osx-x64.dmg</code> for Intel"), t("<code>.dmg</code> öffnen (oder das Archiv entpacken), <code>EdsDcf Studio.app</code> in den Ordner Programme ziehen", "Open the <code>.dmg</code> (or extract the archive), drag <code>EdsDcf Studio.app</code> to Applications")),
            ("Linux", t("<code>.AppImage</code>, für <code>linux-x64</code> und <code>linux-arm64</code>", "<code>.AppImage</code>, for <code>linux-x64</code> and <code>linux-arm64</code>"), t("Ausführbar machen und starten, ohne Entpacken", "Make it executable and run it, nothing to extract")),
            (t("Linux, Archiv", "Linux, archive"), "<code>linux-x64</code>, <code>linux-arm64</code>", t("Entpacken, <code>./EdsDcfStudio</code> starten", "Extract, run <code>./EdsDcfStudio</code>")),
            widths=("19%", "37%", "44%")),
        "<p>", t("<strong>Der Windows-Installer</strong> richtet das Programm für dein Benutzerkonto ein, ohne Administratorrechte, oder auf Wunsch für alle Benutzer. Entfernen kannst du es in den Windows-Einstellungen.",
          "<strong>The Windows installer</strong> sets the application up for your user account, without administrator rights, or for all users if you wish. You can remove it in the Windows settings."), "</p><p>",
        t('<strong>Mit Chocolatey:</strong> <code>choco install edsdcf-studio</code> in einem Terminal mit Administratorrechten installiert das <a href="https://community.chocolatey.org/packages/edsdcf-studio">Paket</a> mit Eintrag im Startmenü. Entfernen: <code>choco uninstall edsdcf-studio</code>.',
          '<strong>With Chocolatey:</strong> <code>choco install edsdcf-studio</code> in a terminal with administrator rights installs the <a href="https://community.chocolatey.org/packages/edsdcf-studio">package</a> with a Start menu entry. To remove it: <code>choco uninstall edsdcf-studio</code>.'), "</p>",
        f'<h2>{t("Der erste Start", "The first start")}</h2><p>',
        t("<strong>macOS:</strong> Die App ist signiert und von Apple geprüft (notarisiert). Der Mac fragt nur einmal nach.",
          "<strong>macOS:</strong> The app is signed and notarized by Apple. The Mac only asks once."), "</p><p>",
        t("<strong>Windows:</strong> Installer und Archiv sind nicht signiert, deshalb kann Windows SmartScreen warnen. Prüfe zuerst den Download, wie auf der nächsten Seite beschrieben. Danach kannst du ihn trotzdem ausführen. Die Fassung aus dem Microsoft Store ist signiert.",
          "<strong>Windows:</strong> Installer and archive are not signed, so Windows SmartScreen may warn. Verify the download first, as described on the next page. Then you can run it anyway. The version from the Microsoft Store is signed."), "</p><p>",
        t("<strong>Linux:</strong> Mach ein AppImage einmal ausführbar, mit <code>chmod +x DATEI</code> oder in seinen Eigenschaften.",
          "<strong>Linux:</strong> Make an AppImage executable once, with <code>chmod +x FILE</code> or in its properties."), "</p>",
        b.note(t(f"<strong>Aktualisieren:</strong> Der Store erledigt das selbst, bei Chocolatey nimmst du <code>choco upgrade edsdcf-studio</code>. Beide bekommen eine neue Fassung etwas später. Sonst startest du den neuen Windows-Installer oder tauschst das Programm aus. Ob es eine gibt, zeigt {ui('Action_OpenReleases')} im Menü {ui('Menu_Help')}: Der Eintrag öffnet die Download-Seite im Browser. Das Programm selbst greift nie auf das Netz zu. Deine Einstellungen bleiben erhalten.",
                 f"<strong>Updating:</strong> The Store does it for you; with Chocolatey, use <code>choco upgrade edsdcf-studio</code>. Both get a new version a little later. Otherwise run the new Windows installer, or replace the application yourself. {ui('Action_OpenReleases')} in the menu {ui('Menu_Help')} shows whether there is one: it opens the download page in the browser. The application itself never uses the network. Your settings are kept.")))

    b.page(f'<h2 style="margin-top:0">{t("Download prüfen", "Verify the download")}</h2><p>',
        t("Neben den Downloads liegt <code>SHA256SUMS.txt</code> mit den Prüfsummen. Im Ordner mit beiden Dateien prüfst du unter Linux so:",
          "Beside the downloads there is <code>SHA256SUMS.txt</code> with the checksums. On Linux, check them in the folder that holds both files:"), "</p>",
        b.code("sha256sum --check --ignore-missing SHA256SUMS.txt"), "<p>",
        t("Auf dem Mac zeigt <code>shasum -a 256 DATEI</code> die Prüfsumme, unter Windows <code>Get-FileHash DATEI</code> in der PowerShell. Vergleiche sie mit der Zeile in <code>SHA256SUMS.txt</code>. Mit der GitHub-Befehlszeile siehst du außerdem, dass die Datei wirklich aus diesem Projekt stammt:",
          "On a Mac, <code>shasum -a 256 FILE</code> shows the checksum; on Windows, use <code>Get-FileHash FILE</code> in PowerShell. Compare it with the line in <code>SHA256SUMS.txt</code>. The GitHub command line also shows that the file really comes from this project:"), "</p>",
        b.code(t("gh attestation verify DATEI --repo dborgards/eds-dcf-studio", "gh attestation verify FILE --repo dborgards/eds-dcf-studio")),
        f'<h2>{t("Dateien per Doppelklick öffnen", "Open files with a double click")}</h2>',
        b.bullets(
            t("<strong>Microsoft Store:</strong> Die Dateitypen <code>.eds</code>, <code>.dcf</code>, <code>.xdd</code> und <code>.xdc</code> sind schon verknüpft.",
              "<strong>Microsoft Store:</strong> The file types <code>.eds</code>, <code>.dcf</code>, <code>.xdd</code> and <code>.xdc</code> are already registered."),
            t("<strong>Windows-Installer:</strong> Das Programm steht für alle vier Dateitypen unter „Öffnen mit“. Mit „Immer“ öffnet der Doppelklick sie hier. Von selbst nimmt der Installer keinem anderen Programm einen Dateityp weg.",
              "<strong>Windows installer:</strong> The application is under “Open with” for all four file types. Choose “Always” to open them here with a double click. The installer takes no file type away from another application by itself."),
            t("<strong>Windows-Archiv und Chocolatey:</strong> Klicke die Datei mit der rechten Maustaste an und wähle „Öffnen mit“.",
              "<strong>Windows archive and Chocolatey:</strong> Right-click the file and choose “Open with”."),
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

    b.page(f'<h2 style="margin-top:0">{t("Die Fassung aus dem Mac App Store", "The version from the Mac App Store")}</h2><p>',
        t("Sie kann fast dasselbe wie die <code>.dmg</code> und wird vom App Store aktuell gehalten. Sie braucht einen Mac mit Apple Silicon und macOS 15 oder neuer. Für andere Macs nimmst du die <code>.dmg</code>.",
          "It does almost the same as the <code>.dmg</code>, and the App Store keeps it up to date. It needs a Mac with Apple silicon and macOS 15 or later. For other Macs, use the <code>.dmg</code>."), "</p><p>",
        t("Eines ist anders: Programme aus dem App Store dürfen nur auf Dateien und Ordner zugreifen, die du selbst auswählst. Öffnest du eine DCF, sieht das Programm die EDS daneben noch nicht.",
          "One thing is different: applications from the App Store may only access files and folders that you choose yourself. When you open a DCF, the application does not see the EDS beside it yet."), "</p>",
        f'<h2>{t("Einen Ordner freigeben", "Allow a folder")}</h2>',
        b.steps(
            t(f"<strong>Wähle im Menü {ui('Menu_File')} den Befehl {ui('Action_AllowFolder')}.</strong> Findet das Programm die EDS zu einer DCF nicht, gibt es ihn auch im Schild zur EDS in der Zeile „Validierung“.",
              f"<strong>In the menu {ui('Menu_File')}, choose {ui('Action_AllowFolder')}.</strong> If the application cannot find the EDS of a DCF, the command is also in the chip for the EDS in the “Validation” line."),
            t("<strong>Wähle den Ordner mit deinen Gerätebeschreibungen.</strong> Alle Ordner darin sind damit auch freigegeben.",
              "<strong>Choose the folder with your device descriptions.</strong> This also allows every folder inside it."),
            t("<strong>Arbeite weiter.</strong> Offene Dateien aus dem Ordner werden gleich neu geprüft. Die Freigabe gilt auch nach einem Neustart.",
              "<strong>Carry on.</strong> Open files from the folder are validated again at once. The access is kept after a restart.")),
        b.note(t("<strong>Projektregeln:</strong> Liegt <code>edsdcf-check.json</code> in einem Ordner über deinen Dateien, gib diesen oberen Ordner frei. Sonst prüft das Programm ohne die Regeln.",
                 "<strong>Project rules:</strong> If <code>edsdcf-check.json</code> is in a folder above your files, allow that upper folder. Otherwise the application validates without the rules.")),
        f'<h2>{t("Was ohne Freigabe anders ist", "What is different without it")}</h2>',
        b.table((t("Thema", "Topic"), t("Ohne freigegebenen Ordner", "Without an allowed folder")),
            (t("DCF und EDS", "DCF and EDS"), t("Die DCF wird nicht gegen ihre EDS geprüft. Die Statusleiste sagt es beim Öffnen.", "The DCF is not checked against its EDS. The status bar says so when you open it.")),
            (t("Projektregeln", "Project rules"), t("Sie werden nicht angewendet. Auch das steht in der Statusleiste.", "They are not applied. The status bar says this too.")),
            (t("Sicherungskopie", "Backup copy"), t("Speichern geht wie gewohnt. Die <code>.bak</code> liegt aber im Ordner <code>Backups</code> bei den Einstellungen.", "Saving works as usual, but the <code>.bak</code> is in the folder <code>Backups</code> beside the settings.")),
            (t("Testfälle, Migration", "Test cases, migration"), t("Testfälle und Migrationsregeln liegen neben der Gerätedatei. Dafür braucht das Programm den Ordner.", "Test cases and migration rules are kept beside the device file. The application needs the folder for them.")),
            widths=("26%", "74%")), "<p>",
        t("Die Ordnerprüfung braucht keinen eigenen Schritt: Der Ordner, den du dort auswählst, ist damit freigegeben.",
          "Folder validation needs no extra step: choosing the folder there allows it."), "</p>",
        f'<h2>{t("Gut zu wissen", "Good to know")}</h2>',
        b.bullets(
            t("Der Vergleich über die Befehlszeile und mit <code>git difftool</code> geht in dieser Fassung nicht. Nimm dafür die <code>.dmg</code>.",
              "Comparing from the command line and with <code>git difftool</code> does not work in this version. Use the <code>.dmg</code> for that."),
            t("Die Einstellungen liegen in <code>~/Library/Containers/net.eds-dcf.studio/Data</code>, dort unter <code>Library/Application Support/EdsDcfStudio</code>.",
              "The settings are in <code>~/Library/Containers/net.eds-dcf.studio/Data</code>, there under <code>Library/Application Support/EdsDcfStudio</code>.")))

    chapter("3",
        t("Eine Datei öffnen, das Ergebnis der Prüfung lesen, einen Wert ändern und speichern: Damit hast du das Wichtigste gesehen.",
          "Open a file, read the validation result, change a value and save: that covers the essentials."),
        b.shot("welcome", t("Startseite", "Welcome page"), box=(0, 0, 1240, 700), marks=[(1, 648, 380), (2, 1033, 380), (3, "LanguageButton", .5, 1.4), (4, 620, 563)]),
        b.legend(
            (t("Neu.", "New."), t(f"Legt eine Gerätebeschreibung aus einer Vorlage an, siehe {b.ref('11')}.", f"Creates a device description from a template, see {b.ref('11')}.")),
            (t("Öffnen.", "Open."), t("Wählt eine vorhandene Datei. Du kannst sie auch ins Fenster ziehen.", "Picks an existing file. You can also drag it into the window.")),
            (t("Sprache.", "Language."), t("Acht Sprachen, der Wechsel gilt sofort. Links daneben stellst du hell oder dunkel ein.", "Eight languages, the change applies at once. The button on the left switches between light and dark.")),
            (t("Beispiele.", "Examples."), t(f"Fertige Dateien, wenn du gerade keine eigene zur Hand hast, siehe {b.ref('5')}.", f"Ready-made files if you have none of your own at hand, see {b.ref('5')}."))),
        f'<h2>{t("Eine Datei öffnen und prüfen", "Open and validate a file")}</h2>',
        b.steps(
            t(f"<strong>Klicke auf {ui('Action_Open')}</strong> und wähle eine EDS-, DCF-, XDD- oder XDC-Datei.", f"<strong>Click {ui('Action_Open')}</strong> and pick an EDS, DCF, XDD or XDC file."),
            t(f"<strong>Lies die Zeile {ui('Issues_Header')} unten.</strong> Die Datei wurde beim Öffnen schon geprüft. Dort steht entweder {ui('Issues_None')} oder die Zahl der Fehler und Warnungen.",
              f"<strong>Read the {ui('Issues_Header')} line at the bottom.</strong> The file was already validated when it opened. The line says either {ui('Issues_None')} or how many errors and warnings there are."),
            t("<strong>Klicke auf einen Befund,</strong> falls es welche gibt. Rechts erklärt eine Karte, was nicht stimmt und was zu tun ist.", "<strong>Click a finding</strong> if there is one. A card on the right explains what is wrong and what to do."),
            t("<strong>Wähle links ein Objekt.</strong> Rechts erscheinen Typ, Zugriff und Werte.", "<strong>Select an object on the left.</strong> Its type, access and values appear on the right.")))

    b.page(f'<h2 style="margin-top:0">{t("Einen Wert ändern und speichern", "Change a value and save")}</h2>',
        b.shot("edit", t("Der Standardwert von 0x1017 wird bearbeitet", "The default value of 0x1017 is being edited"),
               marks=[(1, 376, 371), (2, "EditBox", -.09, .5), (3, "SaveButton", .5, 1.25)]),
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
            t(f"Du entwickelst ein Gerät? {b.ref('11')} beginnt mit der passenden Vorlage.", f"You develop a device? <a href=\"#ch11\">Chapter 11</a> starts with the right template."),
            t(f"Du nimmst ein Gerät in Betrieb? {b.ref('18')} macht aus der EDS eine DCF.", f"You commission a device? <a href=\"#ch18\">Chapter 18</a> turns the EDS into a DCF.")))


def read(b, chapter):
    t, ui, k = b.t, b.ui, b.k
    chapter("4",
        t("Links wählst du ein Objekt, rechts siehst du seine Details. In der Mitte steht das Gerät, darunter das Ergebnis der Prüfung.",
          "Select an object on the left and see its details on the right. The device is in the middle, with the validation result below."),
        b.shot("overview", t("Hauptfenster mit geöffneter Datei sample-node.dcf", "Main window with the open file sample-node.dcf"),
               marks=[(1, 1095, 25), (2, 36, 270), (3, 292, 72), (4, 800, 112), (5, 330, 600), (6, 730, 345), (7, 1070, 640), (8, 775, 764), (9, 1070, 787)]),
        b.cap(t("Die Beispieldatei <code>sample-node.dcf</code> mit dem ausgewählten Objekt <code>0x1018</code>.", "The sample file <code>sample-node.dcf</code> with object <code>0x1018</code> selected.")),
        b.legend(
            (t("Befehlsleiste.", "Command bar."), t("Menü, Neu, Öffnen, Speichern, Rückgängig und die Suche. Ganz rechts stellst du Design und Sprache um.", "Menu, new, open, save, undo and the search. At the far right you change theme and language.")),
            (t("Bereiche.", "Areas."), t(f"Dokumente, Ordner, Vergleich und Migration. {k('Ctrl', '1')} bis {k('4')} wechseln dorthin.", f"Documents, folder, compare and migration. {k('Ctrl', '1')} to {k('4')} switch to them.")),
            (t("Reiter.", "Tabs."), t("Jede geöffnete Datei hat ihren eigenen. Ein Punkt neben dem Namen heißt: Es gibt nicht gespeicherte Änderungen.", "Every open file has its own. A dot beside the name means that there are unsaved changes.")),
            (t("Ansichten.", "Views."), t("Was die Mitte zeigt. Rechts daneben stehen die Menüs zum Exportieren und Weiterverwenden.", "What the middle shows. To their right are the menus for exporting and reusing.")),
            (t("Objektverzeichnis.", "Object dictionary."), t("Alle Objekte als Baum oder Tabelle. Der Farbbalken zeigt den Bereich, zum Beispiel das Kommunikationsprofil.", "All objects as a tree or a table. The colour bar shows the area, for example the communication profile.")),
            (t("Übersicht.", "Overview."), t("Hersteller, Produkt, Node-ID und die Angaben zur Datei. Ein Stift heißt: Diesen Wert kannst du ändern.", "Vendor, product, node-ID and the facts about the file. A pencil means that you can change the value.")),
            (t("Objekt.", "Object."), t("Typ, Zugriff, Standardwert und Grenzen des ausgewählten Objekts, bei einer DCF auch der konfigurierte Wert.", "Type, access, default value and limits of the selected object, in a DCF also the configured value.")),
            (t("Validierung.", "Validation."), t("Fehler und Warnungen der Datei, laufend aktualisiert.", "Errors and warnings of the file, always up to date.")),
            (t("Statusleiste.", "Status bar."), t("Was zuletzt passiert ist, dazu Version und Zoom.", "What happened last, with the version and the zoom."))))

    b.page(f'<h2 style="margin-top:0">{t("Die Ansichten einer Datei", "The views of a file")}</h2>',
        b.shot("targets", t("Leiste mit den Ansichten", "Bar with the views"), box=(73, 92, 1167, 44)),
        b.table((t("Ansicht", "View"), t("Zeigt", "Shows"), t("Mehr dazu", "Read more")),
            (f"<strong>{ui('View_Overview')[1:-1]}</strong>", t("Gerät, Identität und Angaben zur Datei", "device, identity and the facts about the file"), b.ref("12")),
            (f"<strong>{ui('View_Pdos')[1:-1]}</strong>", t("was die PDOs übertragen, mit Simulator", "what the PDOs carry, with a simulator"), b.ref("14")),
            (f"<strong>{ui('View_Srdos')[1:-1]}</strong>", t("sicherheitsrelevante Telegramme, nur bei Dateien mit SRDOs", "safety-relevant frames, only for files with SRDOs"), b.ref("16")),
            (f"<strong>{ui('View_CanIds')[1:-1]}</strong>", t("welche CAN-IDs das Gerät belegt", "which CAN-IDs the device uses"), b.ref("10")),
            (f"<strong>{ui('View_Profile')[1:-1]}</strong>", t("Pflichtobjekte des Geräteprofils", "the objects the device profile requires"), b.ref("17")),
            (f"<strong>{ui('View_NodeIds')[1:-1]}</strong>", t("was die Formeln für jede Node-ID ergeben", "what the formulas give for every node-ID"), b.ref("10")),
            (f"<strong>{ui('View_Targets')[1:-1]}</strong>", t("Hinweise zum Import in andere Werkzeuge, nur bei EDS und DCF", "hints for the import into other tools, only for EDS and DCF"), b.ref("23")),
            (f"<strong>{ui('View_Source')[1:-1]}</strong>", t("den Text der Datei", "the text of the file"), b.ref("7")),
            widths=("20%", "62%", "18%")), "<p>",
        t("Ein Klick wechselt die Ansicht. Neben der Tabelle des Objektverzeichnisses öffnet sie sich als eigener Bereich. Das Kreuz am Ende der Namen schließt ihn wieder.",
          "A click changes the view. Beside the table of the object dictionary it opens as an area of its own. The cross at the end of the names closes it again."), "</p>",
        f'<h2>{t("Exportieren und Weiterverwenden", "Export and reuse")}</h2>',
        b.two(b.shot("exportmenu", t("Menü Exportieren", "Menu Export"), box=(835, 94, 405, 340))
              + b.cap(t(f"Alle Berichte und Tabellen der Datei, siehe {b.ref('24')}.", f"All reports and tables of the file, see {b.ref('24')}.")),
              b.shot("reusemenu", t("Menü Weiterverwenden", "Menu Reuse"), box=(870, 94, 370, 232))
              + b.cap(t(f"Vergleichen ({b.ref('20')}, mit einer DBC-Datei {b.ref('24')}), DCF erstellen ({b.ref('18')}), neues Gerät ({b.ref('11')}), umwandeln ({b.ref('19')}) und migrieren ({b.ref('22')}).",
                        f"Compare ({b.ref('20')}, with a DBC file {b.ref('24')}), create a DCF ({b.ref('18')}), a new device ({b.ref('11')}), convert ({b.ref('19')}) and migrate ({b.ref('22')})."))
              + "<p>" + t("Grau ist, was bei dieser Datei nicht geht. Hier fehlt eine Konfiguration, die sich migrieren ließe.", "What does not work for this file is grey. Here there is no configuration to migrate.") + "</p>"),
        b.note(t(f"<strong>Schneller zum Ziel:</strong> {k('Ctrl', 'K')} öffnet die Suche. Tippe einen Index wie <code>1018</code> oder den Namen einer Funktion.",
                 f"<strong>The fast way:</strong> {k('Ctrl', 'K')} opens the search. Type an index such as <code>1018</code> or the name of a function.")))

    b.page(f'<h2 style="margin-top:0">{t("Farben und Zeichen", "Colours and marks")}</h2>',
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
        f'<h2>{t("Das Menü", "The menu")}</h2>',
        b.two(b.shot("mainmenu", t("Geöffnetes Menü mit den Befehlen zu Datei", "The open menu with the commands of File"), box=(0, 0, 620, 460)),
            "<p>" + t("Unter Windows und Linux öffnet die Schaltfläche ganz links das Menü. Es enthält alle Befehle, sortiert nach Datei, Bearbeiten, Ansicht, Gehe zu und Hilfe, mit ihren Tastenkürzeln.", "On Windows and Linux, the button at the far left opens the menu. It holds all commands, sorted into File, Edit, View, Go and Help, with their shortcuts.") + "</p><p>"
            + t("Auf dem Mac stehen dieselben Einträge in der Menüleiste am oberen Bildschirmrand.", "On a Mac the same entries are in the menu bar at the top of the screen.") + "</p>", "98mm 1fr"))

    chapter("5",
        t("Du kannst beliebig viele Dateien gleichzeitig öffnen, auch in verschiedenen Formaten. Beim nächsten Start sind sie wieder da.",
          "You can open as many files as you like at the same time, in different formats too. They are back at the next start."),
        b.shot("tabs", t("Drei geöffnete Dateien, eine davon geändert", "Three open files, one of them changed"), marks=[(1, 82, 72), (2, "ModifiedDot", .5, -2.2), (3, 718, 72)], box=(0, 0, 1240, 560)),
        b.legend(
            (t("Format.", "Format."), t("Das Schild am Reiter nennt EDS, DCF, XDD oder XDC.", "The badge on the tab says EDS, DCF, XDD or XDC.")),
            (t("Geändert.", "Changed."), t("Der Punkt verschwindet, sobald du speicherst oder die Änderungen zurücknimmst.", "The dot goes when you save or take the changes back.")),
            (t("Schließen.", "Close."), t(f"Mit dem Kreuz oder {k('Ctrl', 'W')}. Bei nicht gespeicherten Änderungen fragt das Programm nach und bietet an, sie zu speichern.", f"With the cross or {k('Ctrl', 'W')}. If there are unsaved changes, the application asks and offers to save them."))),
        f'<h2>{t("Vier Wege, eine Datei zu öffnen", "Four ways to open a file")}</h2>',
        b.bullets(
            t(f"{ui('Action_Open')} in der Befehlsleiste oder {k('Ctrl', 'O')}", f"{ui('Action_Open')} in the command bar or {k('Ctrl', 'O')}"),
            t("Datei aus dem Explorer oder Finder ins Fenster ziehen", "Drag a file from Explorer or Finder into the window"),
            t("Doppelklick oder „Öffnen mit“ im Dateimanager", "Double click or “Open with” in the file manager"),
            t(f"Zuletzt geöffnete Dateien auf der Startseite oder in der Suche ({k('Ctrl', 'K')})", f"Recent files on the welcome page or in the search ({k('Ctrl', 'K')})")),
        f'<h2>{t("Die letzte Sitzung", "The last session")}</h2><p>',
        t("Startest du ohne Datei, öffnen sich die Reiter vom letzten Mal in derselben Reihenfolge. Eine Datei, die es nicht mehr gibt, wird übersprungen; die Statusleiste nennt die Zahl. Was du nicht gespeichert hattest, ist nicht dabei: Die Datei kommt so zurück, wie sie auf der Festplatte liegt.",
          "If you start without a file, the tabs of the last time open in the same order. A file that is gone is skipped; the status bar says how many. What you had not saved is not included: the file comes back as it is on disk."), "</p>",
        f'<h2>{t("Zeichensatz", "Character encoding")}</h2><p>',
        t(f"Die Dateikarte nennt den Zeichensatz, mit dem die Datei gelesen wurde. Ältere EDS-Dateien enthalten oft Umlaute, ohne den Zeichensatz zu nennen. Dann steht dort „angenommen“. Gespeichert wird immer im selben Zeichensatz.",
          f"The file card names the encoding the file was read with. Older EDS files often contain special characters without naming an encoding. The card then says “assumed”. The file is always saved in the same encoding."), "</p>")

    b.page(f'<h2 style="margin-top:0">{t("Nur ansehen: schreibgeschützt öffnen", "Just looking: open for review")}</h2><p>',
        t(f"Du sollst eine Datei begutachten, aber nicht ändern? Nimm {ui('Review_Open')} auf der Startseite, im Menü „Datei“ oder über die Suche.",
          f"You have to review a file but not change it? Use {ui('Review_Open')} on the welcome page, in the File menu or through the search."), "</p><br>",
        b.shot("review", t("Schreibgeschützt geöffnete DCF", "A DCF opened for review"), box=(73, 51, 1167, 330), marks=[(1, 415, 72), (2, 845, 260)]),
        b.legend(
            (t("Schild am Reiter.", "Badge on the tab."), t("So erkennst du die Datei, auch wenn viele Reiter offen sind.", "It marks the file, even with many tabs open.")),
            (t("Keine Stifte.", "No pencils."), t("Werte und Objekte lassen sich nicht ändern. Suchen, prüfen, vergleichen und Berichte schreiben geht wie sonst.", "Values and objects cannot be changed. Search, validation, comparison and reports work as usual."))),
        b.bullets(
            t("Willst du die Datei doch bearbeiten, schließe diesen Reiter und öffne sie normal. Dieselbe Datei kann nicht zugleich schreibgeschützt und bearbeitbar offen sein.", "To edit the file after all, close this tab and open it in the normal way. The same file cannot be open for review and for editing at once."),
            t("Beim nächsten Start öffnet das Programm schreibgeschützte Dateien nicht von selbst wieder.", "Files opened for review do not come back by themselves at the next start.")),
        f'<h2>{t("Mit Beispielen üben", "Practise with examples")}</h2>',
        b.two(b.shot("examples", t("Beispiele auf der Startseite", "Examples on the welcome page"), box=(255, 455, 650, 220)),
            "<p>" + t("Die Startseite bietet sieben Beispiele an. Klicke auf „Beispiele entdecken“ und wähle eines aus. Es öffnet sich gleich in der passenden Ansicht. Beispiele liegen in einem temporären Ordner. Speicherst du eine Änderung, fragt das Programm deshalb nach einem festen Ort.", "The welcome page offers seven examples. Click “Explore examples” and choose one. It opens in the view that fits it. Examples lie in a temporary folder, so the application asks for a permanent place when you save a change.") + "</p>", "100mm 1fr"),
        b.table(None,
            (ui("Demo_Invalid")[1:-1], t(f"eine Produktnummer, die an zwei Stellen verschieden ist ({b.ref('12')})", f"a product number that differs in two places ({b.ref('12')})")),
            (f'{ui("Demo_Drive")[1:-1]}<br>{ui("Demo_Valve")[1:-1]}', t(f"die PDOs eines Antriebs ({b.ref('14')}) und das Profil eines Ventils ({b.ref('17')})", f"the PDOs of a drive ({b.ref('14')}) and the profile of a valve ({b.ref('17')})")),
            (f'{ui("Demo_Compare")[1:-1]}<br>{ui("Demo_Migrate")[1:-1]}', t(f"zwei Versionen eines Ventils ({b.ref('20')}) und eine Maschine, die umsteigen soll ({b.ref('22')})", f"two versions of a valve ({b.ref('20')}) and a machine that has to move on ({b.ref('22')})")),
            (ui("Demo_Network")[1:-1], t(f"zwei Knoten, die sich im selben Netz stören ({b.ref('10')})", f"two nodes that disturb each other in one network ({b.ref('10')})")),
            (ui("Demo_Safety")[1:-1], t(f"ein Drehgeber mit CANopen Safety ({b.ref('16')})", f"an encoder with CANopen Safety ({b.ref('16')})")),
            widths=("40%", "60%")),
        b.note(t(f"<strong>Es sind Kopien</strong> in einem temporären Ordner. Du kannst alles ausprobieren. Was du behalten willst, sicherst du mit {k('Ctrl', 'Shift', 'S')} an einem anderen Ort.",
                 f"<strong>They are copies</strong> in a temporary folder. Try whatever you like. To keep one, save it somewhere else with {k('Ctrl', 'Shift', 'S')}.")))

    chapter("6",
        t("Ein Objektverzeichnis hat schnell mehrere hundert Einträge. Mit Tabelle, Filter und Suche kommst du zum richtigen.",
          "An object dictionary easily has several hundred entries. Table, filter and search take you to the right one."),
        b.shot("table", t("Objektverzeichnis als Tabelle", "Object dictionary as a table"), box=(0, 51, 1240, 560), marks=[(1, "TableViewButton", .5, -.3), (2, "ObjectTableHeader", .985, .25), (3, "RowSummary", -.25, .5)]),
        b.legend(
            (t("Umschalten.", "Switch."), t("Baum und Tabelle zeigen dieselben Objekte. Die Auswahl bleibt beim Wechsel erhalten.", "Tree and table show the same objects. The selection is kept when you switch.")),
            (t("Sortieren.", "Sort."), t("Klicke auf eine Spalte. Der zweite Klick kehrt die Reihenfolge um.", "Click a column. The second click reverses the order.")),
            (t("Zählen.", "Count."), t("So viele Einträge bleiben nach Suche und Filter übrig.", "This many entries remain after search and filter."))),
        f'<h2>{t("Die Liste filtern", "Filter the list")}</h2><p>',
        t(f"{k('Ctrl', 'F')} setzt den Cursor in das Feld über der Objektliste. Baum und Tabelle zeigen dann nur noch, was passt. Du kannst einen Teil des Namens eingeben oder eine Adresse in jeder üblichen Schreibweise:",
          f"{k('Ctrl', 'F')} puts the cursor into the box above the object list. Tree and table then show only what matches. Type a part of the name or an address in any common notation:"), "</p>",
        b.table((t("Eingabe", "Input"), t("Findet", "Finds")),
            ("<code>position</code>", t("alle Einträge mit „position“ im Namen", "all entries with “position” in their name")),
            ("<code>1018</code>, <code>0x1018</code>, <code>1018h</code>", t("Objekt <code>0x1018</code> mit seinen Subobjekten", "object <code>0x1018</code> with its sub-objects")),
            ("<code>1018:1</code>, <code>0x1018:01</code>", t("nur dieses Subobjekt", "only this sub-object")),
            widths=("42%", "58%")),
        b.shot("search", t("Suche nach position", "Search for position"), box=(0, 94, 1240, 285)))

    b.page(f'<h2 style="margin-top:0">{t("Nach Eigenschaften filtern", "Filter by properties")}</h2>',
        b.two(b.shot("filter", t("Filter mit zwei gewählten Bedingungen", "Filter with two conditions chosen"), box=(73, 134, 560, 430)),
            "<p>" + t(f"Hier bleiben nur Einträge mit Zugriff <code>ro</code>, die sich in ein PDO mappen lassen. Aus 71 Einträgen werden 6.", "Only entries with access <code>ro</code> that can be mapped into a PDO are left here: 6 out of 71.") + "</p><p>"
            + t("Mehrere Werte in einer Zeile erweitern das Ergebnis, zum Beispiel <code>ro</code> und <code>rw</code>. Verschiedene Zeilen schränken es ein.", "Several values in one row widen the result, for example <code>ro</code> and <code>rw</code>. Different rows narrow it.") + "</p><p>"
            + t(f"Die Zahl an der Schaltfläche sagt, wie viele Bedingungen aktiv sind. {ui('Filter_Clear')} hebt alle auf.", f"The number on the button says how many conditions are active. {ui('Filter_Clear')} removes them all.") + "</p>", "100mm 1fr"),
        f'<h2>{t("Eine Suche für Objekte und Funktionen", "One search for objects and functions")}</h2>',
        b.two("<p>" + t(f"{k('Ctrl', 'K')} führt in das Suchfeld ganz oben. Tippe einen Index und drücke {k('Enter')}, um zum Objekt zu springen, oder sag, was du tun willst.", f"{k('Ctrl', 'K')} takes you to the search box at the top. Type an index and press {k('Enter')} to go to the object, or say what you want to do.") + "</p><p>"
            + t("Es findet Funktionen auch unter anderen Wörtern, hier <code>excel</code>. Rechts steht, wo die Funktion sonst zu finden ist. Was gerade nicht geht, ist grau und nennt den Grund.", "It finds functions by other words too, here <code>excel</code>. On the right you see where else the function is. What cannot run right now is grey and gives the reason.") + "</p>",
            b.shot("palette-words", t("Suche mit der Eingabe excel", "Search with the input excel"), box=(310, 0, 620, 205)), "70mm 1fr"),
        f'<h2>{t("Kopieren und mehrere Zeilen auswählen", "Copy, and select several rows")}</h2>',
        b.two(b.shot("menu", t("Kontextmenü eines Objekts", "Context menu of an object"), box=(270, 475, 280, 300)),
            "<p>" + t(f"Ein Rechtsklick auf ein Objekt kopiert es, seinen Index, <code>Index:Subindex</code> oder die ganze Zeile als CSV oder Markdown.", f"A right click on an object copies it, its index, <code>index:sub-index</code> or the whole row as CSV or Markdown.") + "</p><p>"
            + t(f"In Baum und Tabelle wählst du mit {k('Shift')} und {k('Ctrl')} mehrere Zeilen aus, mit {k('Ctrl', 'A')} alle. {k('Ctrl', 'C')} kopiert die Objekte zum Einfügen in EdsDcf Studio ({b.ref('13')}) und ihre Adressen als Text für andere Programme.", f"In tree and table, select several rows with {k('Shift')} and {k('Ctrl')}, or all with {k('Ctrl', 'A')}. {k('Ctrl', 'C')} copies the objects, to paste them in EdsDcf Studio ({b.ref('13')}), and their addresses as text for other programs.") + "</p><p>"
            + t(f"Was du mit mehreren Objekten auf einmal ändern kannst, steht in {b.ref('12')}.", f"What you can change for several objects at once is in {b.ref('12')}.") + "</p>", "58mm 1fr"))

    chapter("7",
        t("Rechts steht alles, was die Datei über das ausgewählte Objekt sagt. Der Quelltext daneben zeigt, wo es steht.",
          "The panel on the right holds everything the file says about the selected object. The source text shows where it says so."),
        b.two(b.shot("details", t("Details von 0x2000 in einer DCF", "Details of 0x2000 in a DCF"), box=(922, 134, 318, 640),
                     marks=[(1, "CopyMenuButton", -.35, .5), (2, "PdoChoice", 1.12, .5), (3, "DetailValueRange", 1.0, .5), (4, "HighLimitField", .73, .5), (5, "ValueField", .66, .3)]),
            b.legend(
                (t("Kopieren und Aktionen.", "Copy and actions."), t(f"Links Index, Adresse oder Zeile kopieren. {ui('Object_Actions')} enthält alles, was du mit dem Objekt tun kannst, etwa umbenennen oder verschieben.", f"Copy the index, address or row. {ui('Object_Actions')} holds everything you can do with the object, such as rename or move.")),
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
        t(f"Die Ansicht {ui('View_Source')} blendet den Text der Datei ein. Er ist mit der Auswahl verbunden: Wählst du ein Objekt, springt der Text zu seinem Abschnitt. Klickst du auf eine Zeile, wird ihr Objekt ausgewählt.",
          f"The view {ui('View_Source')} shows the text of the file. It is linked to the selection: select an object and the text goes to its section. Click a line and its object is selected."), "</p><br>",
        b.shot("edited", t("Quelltext mit markiertem Abschnitt 1017", "Source text with section 1017 marked"), marks=[(1, "SourceButton", .5, -.4), (2, "SourcePreviewNote", .78, .5), (3, 850, 665)]),
        b.legend(
            (t("Einblenden.", "Show."), t("Neben dem Baum ersetzt der Quelltext die Übersicht, neben der Tabelle bekommt er einen eigenen Bereich.", "Beside the tree the source replaces the overview; beside the table it gets an area of its own.")),
            (t("Vorschau.", "Preview."), t("Bei nicht gespeicherten Änderungen siehst du genau den Text, den das Speichern schreiben würde.", "With unsaved changes you see exactly the text that saving would write.")),
            (t("Abschnitt.", "Section."), t("Die Zeilen des ausgewählten Objekts. Zeilen mit einem Befund tragen links ein Warnzeichen.", "The lines of the selected object. Lines with a finding carry a mark on the left."))),
        b.note(t("<strong>Nur zum Lesen:</strong> Im Quelltext selbst tippst du nicht. Änderungen machst du in den Details, damit die Datei gültig bleibt.",
                 "<strong>Read only:</strong> You do not type in the source text itself. You make changes in the details, which keeps the file valid.")))

    b.page(f'<h2 style="margin-top:0">{t("Wo ein Objekt verwendet wird", "Where an object is used")}</h2>',
        b.two(b.shot("references", t("Abschnitt Verwendet in", "Section Where used"), box=(922, 592, 318, 168)),
            "<p>" + t(f"Unter {ui('Detail_References')} stehen in den Details alle Stellen der Datei, die das Objekt nennen. Hier überträgt TPDO 1 das Statuswort an zwei Stellen. Ein Klick führt dorthin.",
                      f"In the details, {ui('Detail_References')} lists every place in the file that names the object. Here TPDO 1 carries the status word in two places. A click takes you there.") + "</p><p>"
            + t("Bei einem Subobjekt zählen nur Stellen, die genau seinen Subindex nennen. Adressen in Kommentaren und in herstellereigenen Werten findet das Programm nicht.",
                "For a sub-object only places that name its sub-index count. The application does not find addresses in comments or in vendor-specific values.") + "</p>", "78mm 1fr"),
        f'<h2>{t("Was gefunden wird", "What is found")}</h2>',
        b.table(None,
            (t("PDO- und SRDO-Mapping", "PDO and SRDO mapping"), t("Einträge ab <code>0x1600</code>, <code>0x1A00</code> und <code>0x1381</code>, mit Standardwert und konfiguriertem Wert", "entries from <code>0x1600</code>, <code>0x1A00</code> and <code>0x1381</code> on, with default and configured value")),
            (t("Multiplex-PDOs", "Multiplexed PDOs"), t("die Listen ab <code>0x1FA0</code> (Scanner) und <code>0x1FD0</code> (Dispatcher)", "the lists from <code>0x1FA0</code> (scanner) and <code>0x1FD0</code> (dispatcher) on")),
            (t("Eigene Datentypen", "Data types of your own"), t("Objekte und Mitglieder eines <code>DEFSTRUCT</code>, die einen <code>DEFTYPE</code> der Datei nennen", "objects and members of a <code>DEFSTRUCT</code> that name a <code>DEFTYPE</code> of the file")),
            (t("Verknüpfungen", "Links"), t("<code>ObjectLinks</code> und <code>InvertedSRAD</code>", "<code>ObjectLinks</code> and <code>InvertedSRAD</code>")),
            (t("Module und dynamische Kanäle", "Modules and dynamic channels"), t("führen in EDS und DCF zur Zeile im Quelltext", "lead to the line in the source text of an EDS or DCF")),
            widths=("34%", "66%")),
        f'<h2>{t("Verschieben und entfernen ohne Überraschung", "Move and remove without surprises")}</h2>',
        b.two(b.shot("leftbehind-form", t("Formular Verschieben mit Warnung", "Move form with a warning"), box=(80, 218, 306, 204))
              + b.cap(t("Vorher: Das Formular nennt Verweise, die nicht mitgehen.", "Before: the form names references that will not follow.")),
              b.shot("leftbehind", t("Karte Verweise ins Leere", "Card References left behind"), box=(926, 170, 312, 208))
              + b.cap(t("Danach: Eine Karte führt zu jeder Stelle, die noch die alte Adresse nennt.", "After: a card leads to every place that still names the old address."))),
        "<p style='margin-top:4mm'>",
        t(f"PDO- und SRDO-Mappings, die Listen der Multiplex-PDOs, eigene Datentypen und Verknüpfungen ziehen beim Verschieben mit um. Nicht mit gehen Ausdrücke mit <code>$NODEID</code> und ein Block einer Multiplex-Liste, von dem nur ein Subobjekt umzieht. Was das Programm nicht sicher mitführen kann, meldet es. Beim Entfernen erscheint dieselbe Karte. Sie verschwindet, sobald alle Stellen korrigiert sind oder du die Änderung mit {k('Ctrl', 'Z')} zurücknimmst.",
          f"PDO and SRDO mappings, the lists of multiplexed PDOs, data types of your own and links follow a move. Expressions with <code>$NODEID</code> do not, nor does a block of a multiplexed list when only one of its sub-objects moves. What the application cannot safely take along, it reports. The same card appears after you remove an object. It goes away once every place is corrected, or when you take the change back with {k('Ctrl', 'Z')}."), "</p>")

    chapter("8",
        t("EdsDcf Studio prüft jede Datei beim Öffnen und nach jeder Änderung. Zu einem Befund bekommst du nicht nur die Meldung, sondern auch die Stelle in der Datei und den Weg zur Lösung.",
          "EdsDcf Studio validates every file when you open it and after every change. For each finding you get more than the message: you also see the place in the file and the way to a solution."),
        b.shot("finding", t("Befund OBJ006 mit Quelltext und Befundkarte", "Finding OBJ006 with source text and finding card"),
               marks=[(1, 900, 752), (2, "CopyFindingButton", -1.6, .5), (3, "ShowInSourceButton", 1.12, .5), (4, "QuickFixButton", 1.08, .5)]),
        b.cap(t("In dieser Datei nennt <code>0x1018</code> vier Subindizes, es gibt aber nur drei.", "In this file <code>0x1018</code> declares four sub-indices, but only three exist.")),
        b.two(f'<h2>{t("So gehst du vor", "What to do")}</h2>' + b.steps(
                t(f"<strong>Wähle einen Befund in der Liste.</strong> Das Objekt wird im Baum ausgewählt. {k('F8')} bringt dich zum nächsten Befund, {k('Shift', 'F8')} zurück.", f"<strong>Select a finding in the list.</strong> Its object is selected in the tree. {k('F8')} takes you to the next finding, {k('Shift', 'F8')} back."),
                t(f"<strong>Lies die Befundkarte.</strong> Sie erklärt, was nicht stimmt und warum es wichtig ist. Unter {ui('Finding_Action')} steht der nächste Schritt.", f"<strong>Read the finding card.</strong> It explains what is wrong and why it matters. {ui('Finding_Action')} gives you the next step."),
                t(f"<strong>Sieh dir die Stelle an.</strong> {ui('Finding_ShowInSource')} öffnet den Dateitext und markiert den Abschnitt des Objekts.", f"<strong>Look at the place in the file.</strong> {ui('Finding_ShowInSource')} opens the file text and marks the section of the object."),
                t("<strong>Behebe den Befund.</strong> Gibt es eine eindeutige Korrektur, bietet die Karte sie als Schaltfläche an. Danach prüft das Programm die Datei neu.", "<strong>Fix the finding.</strong> If there is one clear repair, the card offers it as a button. The file is then validated again.")),
            b.shot("fixed", t("OBJ006 behoben", "OBJ006 fixed"), box=(400, 580, 521, 193))
            + b.cap(t("Nach der Korrektur: <code>SubNumber</code> stimmt, und die Prüfung findet keine Probleme mehr.", "After the fix: <code>SubNumber</code> is right, and the validation finds no more issues.")), "1fr 74mm", "margin-top:0"),
        '<div style="margin-top:-3mm">', b.note(t(f"<strong>Noch ist nichts gespeichert.</strong> Mit {k('Ctrl', 'Z')} nimmst du die Korrektur zurück.", f"<strong>Nothing is saved yet.</strong> Press {k('Ctrl', 'Z')} to take the fix back.")), "</div>")

    b.page(f'<h2 style="margin-top:0">{t("Die Befundliste", "The list of findings")}</h2>',
        b.shot("problems", t("Befundliste, nach Objekt gruppiert", "List of findings grouped by object"), box=(400, 512, 521, 172),
               marks=[(1, "WarningsToggle", 1.03, 0), (2, "ProblemFilterBox", .85, .02), (3, "GroupingBox", .1, 0), (4, "ValidateButton", -.5, .5), (5, "ExportReportButton", .5, -.1), (6, "ValidationOptionsButton", .9, -.1)]),
        b.legend(
            (t("Schweregrad.", "Severity."), t("Blendet Fehler oder Warnungen aus.", "Hides errors or warnings.")),
            (t("Suchen.", "Search."), t("Nach Regelcode, Ort oder Wort in der Meldung.", "By rule code, location or a word of the message.")),
            (t("Gruppieren.", "Group."), t("Nach Schweregrad, Regel oder Objekt.", "By severity, rule or object.")),
            (t("Erneut prüfen.", "Validate again."), t("Nur nötig, wenn sich eine Regeldatei oder die EDS zur DCF geändert hat.", "Only needed when a rules file or the EDS of the DCF has changed.")),
            (t("Exportieren.", "Export."), t(f"Alle Befunde als Bericht, siehe {b.ref('24')}.", f"All findings as a report, see {b.ref('24')}.")),
            (t("Optionen.", "Options."), t("Drei zusätzliche Prüfungen ein- und ausschalten.", "Switch three additional checks on and off."))),
        f'<h2>{t("Was geprüft wird", "What is checked")}</h2>',
        b.table((t("Prüfung", "Check"), t("Findet zum Beispiel", "Finds, for example"), t("Gilt für", "Applies to")),
            (t("Modell", "Model"), t("fehlende Pflichtangaben, unzulässige Werte", "missing mandatory entries, values that are not allowed"), t("alle Formate", "all formats")),
            (t("Dateitext", "File text"), t("falsche Zähler, doppelte Abschnitte, Verweise ins Leere; mit Zeilennummer", "wrong counters, duplicate sections, dangling references; with line numbers"), "EDS, DCF"),
            (ui("Problems_CheckProfile")[1:-1], t("Objekte, die das Geräteprofil verlangt und die fehlen", "objects the device profile requires and that are missing"), t("alle Formate", "all formats")),
            ("CAN-IDs", t("zu lange, reservierte und doppelt vergebene CAN-IDs, auch aus Formeln mit <code>$NODEID</code>", "CAN-IDs that are too long, reserved or used twice, also from formulas with <code>$NODEID</code>"), t("alle Formate", "all formats")),
            (ui("Problems_ReaderDiagnostics")[1:-1], t("Stellen, an denen die Datei von der Norm abweicht, aber noch gelesen werden konnte", "places where the file departs from the standard but could still be read"), "EDS, DCF"),
            (ui("Problems_CheckDataSheet")[1:-1], t("Widersprüche zur Gerätebeschreibung, siehe nächste Seite", "contradictions to the device description, see the next page"), "DCF, XDC"),
            widths=("28%", "52%", "20%")),
        f'<h2>{t("Fehler oder Warnung?", "Error or warning?")}</h2><p>',
        t("Ein <strong>Fehler</strong> verletzt die Norm. Andere Werkzeuge können die Datei ablehnen oder falsch lesen. Eine <strong>Warnung</strong> weist auf etwas hin, das wahrscheinlich nicht gewollt ist. Ein Befund, der erst seit dem letzten Speichern besteht, trägt das Schild „Neu“. So siehst du sofort, ob er von dir stammt.",
          "An <strong>error</strong> breaks the standard. Other tools may refuse the file or read it wrongly. A <strong>warning</strong> points to something that is probably not intended. A finding that exists only since the last save carries the badge “New”, so you see at once whether it comes from you."),
        "</p>",
        b.note(t("<strong>Englische Meldungen:</strong> In der Liste steht der Originaltext der Regel auf Englisch, damit du ihn in Berichten und im Netz wiederfindest. Die Befundkarte erklärt ihn in deiner Sprache.",
                 "<strong>Rule codes:</strong> Every rule of the file text check has a code such as <code>OBJ006</code>. The code is the same in reports, in project rules and on the command line, so you can search for it.")))

    b.page(f'<h2 style="margin-top:0">{t("Eine DCF gegen ihre EDS prüfen", "Check a DCF against its EDS")}</h2><p>',
        t("Eine DCF enthält eine Kopie dessen, was die EDS über das Gerät sagt. Ist die EDS inzwischen neuer, kann die DCF für sich in Ordnung sein und trotzdem nicht mehr zum Gerät passen. Deshalb vergleicht das Programm beide. Eine XDC prüft es genauso gegen ihre XDD.",
          "A DCF holds a copy of what the EDS says about the device. If the EDS has moved on, the DCF can be fine by itself and still not fit the device any more. That is why the application compares the two. An XDC is checked against its XDD in the same way."), "</p><br>",
        b.shot("datasheet", t("Befund REF006: Wert außerhalb der Grenzen der EDS", "Finding REF006: value outside the limits of the EDS"), box=(0, 51, 1240, 722),
               marks=[(1, "DataSheetChipButton", .5, -.4), (2, 890, 718), (3, "FindingCard", .5, .035)]),
        b.legend(
            (t("Verwendete EDS.", "EDS in use."), t("Das Schild nennt die Datei. Ist es grau, wurde nicht geprüft. Ein Klick nennt den Grund.", "The chip names the file. If it is grey, nothing was checked. A click gives the reason.")),
            (t("Befunde.", "Findings."), t("Sie tragen Codes von <code>REF001</code> bis <code>REF009</code>.", "Their codes run from <code>REF001</code> to <code>REF009</code>.")),
            (t("Erklärung.", "Explanation."), t("Hier erlaubt die EDS höchstens 250, eingestellt sind 280.", "Here the EDS allows 250 at most, and 280 is set."))),
        f'<h2>{t("Welche Datei gilt", "Which file counts")}</h2>',
        b.bullets(
            t("<strong>DCF:</strong> die EDS, die im Eintrag <code>LastEDS</code> steht. Sie muss im selben Ordner liegen.", "<strong>DCF:</strong> the EDS named in the entry <code>LastEDS</code>. It has to be in the same folder."),
            t("<strong>XDC:</strong> die XDD mit demselben Namen im selben Ordner.", "<strong>XDC:</strong> the XDD with the same name in the same folder."),
            t(f"<strong>Eine andere Datei:</strong> Klicke auf das Schild und dann auf {ui('DataSheet_Choose')}. Die Wahl gilt, bis du den Reiter schließt.", f"<strong>Another file:</strong> Click the chip and then {ui('DataSheet_Choose')}. The choice lasts until you close the tab.")),
        b.note(t("<strong>Gemeldet werden nur Widersprüche:</strong> unbekannte oder fehlende Objekte, andere Typen, Zugriffe, Standardwerte und Grenzen, eine andere Revision oder Bitrate. Gehört die EDS zu einem anderen Gerät, ist das der einzige Befund. Andere Namen und Beschreibungen siehst du im Vergleich.",
                 "<strong>Only contradictions are reported:</strong> unknown or missing objects, other types, access, default values and limits, another revision or bit rate. If the EDS belongs to another device, that is the only finding. Other names and descriptions show in the comparison.")))

    chapter("9",
        t("Vor einer Lieferung oder nach einer Änderung an vielen Dateien prüfst du den ganzen Ordner auf einmal.",
          "Before a delivery, or after a change to many files, validate the whole folder at once."),
        b.shot("folder", t("Ergebnis der Ordnerprüfung", "Result of the folder validation"), box=(0, 0, 1240, 690), marks=[(1, "TotalFilesWithErrors", 1, .15), (2, "ProgressLabel", 1.2, .4), (3, "OnlyFindingsCheck", 1.1, .5), (4, 1222, 497), (5, "ExportFolderButton", .5, 1.35), (6, "OtherFolderButton", -.35, .5)]),
        b.legend(
            (t("Zahlen.", "Numbers."), t("Wie viele Dateien Fehler haben, nur Warnungen oder keine Befunde.", "How many files have errors, only warnings or no findings.")),
            (t("Fortschritt.", "Progress."), t("Während der Prüfung kannst du abbrechen und in anderen Ansichten weiterarbeiten.", "While the check runs you can cancel it, or go on working in other views.")),
            (t("Nur Dateien mit Befunden.", "Only files with findings."), t("Blendet alles aus, was keinen Befund hat und an keinem Netzwerkkonflikt beteiligt ist.", "Hides every file without findings that has no part in a network conflict.")),
            (t("Öffnen.", "Open."), t("Öffnet die Datei in einem Reiter, mit allen Befunden.", "Opens the file in a tab, with all its findings.")),
            (t("Bericht.", "Report."), t("Schreibt das Ergebnis aller Dateien in einen Bericht.", "Writes the result of all files to one report.")),
            (t("Anderer Ordner.", "Another folder."), t("Das Ordnersymbol wählt den nächsten Ordner.", "The folder icon picks the next folder."))),
        f'<h2>{t("Einen Ordner prüfen", "Validate a folder")}</h2>',
        b.steps(
            t(f"<strong>Wechsle zu {ui('Rail_FolderShort')}</strong> am linken Rand oder mit {k('Ctrl', '2')}, und klicke auf {ui('Action_ValidateFolder')}.", f"<strong>Go to {ui('Rail_FolderShort')}</strong> at the left edge or with {k('Ctrl', '2')}, and click {ui('Action_ValidateFolder')}."),
            t("<strong>Wähle den Ordner.</strong> Das Programm prüft alle EDS-, DCF-, XDD- und XDC-Dateien darin, auch in Unterordnern.", "<strong>Choose the folder.</strong> The application checks all EDS, DCF, XDD and XDC files in it, including subfolders."),
            t(f"<strong>Öffne die Dateien mit Befunden,</strong> behebe sie und klicke auf {ui('Folder_ValidateAgain')}.", f"<strong>Open the files with findings,</strong> fix them and click {ui('Folder_ValidateAgain')}.")),
        "<p>", t(f"Liegen mehrere DCF oder XDC im Ordner, vergleicht das Programm sie auch miteinander: {b.ref('10')} beschreibt die Karte {ui('Network_Title')}.", f"If the folder holds several DCF or XDC files, the application also compares them with each other: {b.ref('10')} describes the card {ui('Network_Title')}."), "</p>",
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
        b.two(b.shot("rules", t("Validierung mit dem Schild edsdcf-check.json", "Validation with the chip edsdcf-check.json"), box=t((400, 355, 521, 260), (632, 341, 461, 230))),
            "<p>" + t("In der Zeile „Validierung“ steht ein Schild mit dem Dateinamen. Ein Klick zeigt die geänderten Regeln. Hier ist <code>PDO004</code> nur noch eine Warnung.",
                "The “Validation” line has a chip with the file name. A click shows the changed rules. Here <code>PDO004</code> is only a warning.") + "</p>", "100mm 1fr"),
        f'<h2>{t("Gut zu wissen", "Good to know")}</h2>',
        b.bullets(
            t("Für jede Datei gilt die nächstgelegene <code>edsdcf-check.json</code>. Sie wird bei jeder Prüfung neu gelesen.", "For every file the nearest <code>edsdcf-check.json</code> applies. It is read again at every validation."),
            t("Die Regeln wirken auf Befunde mit einem Regelcode in EDS- und DCF-Dateien. Bei XDD und XDC gelten sie nur für das Geräteprofil, die CAN-IDs und die Prüfung einer XDC gegen ihre XDD.", "The rules affect findings with a rule code in EDS and DCF files. For XDD and XDC they only apply to the device profile, the CAN-IDs and to the check of an XDC against its XDD."),
            t("Dieselbe Datei versteht das Befehlszeilenwerkzeug <code>edsdcf-check</code>. Damit prüfst du in einer CI-Pipeline nach denselben Regeln wie am Bildschirm.", "The command line tool <code>edsdcf-check</code> reads the same file. In a CI pipeline you validate by the same rules as on screen."),
            t("Ist die Datei fehlerhaft, prüft das Programm ohne sie und sagt das im Schild und in jedem Bericht.", "If the file is invalid, the application validates without it and says so in the chip and in every report.")))


    chapter("10",
        t("Eine Formel wie <code>$NODEID+0x180</code> kann bei Knoten 5 stimmen und bei Knoten 100 scheitern. Und zwei richtige Dateien können sich im selben Netz stören. Beides findest du hier.",
          "A formula like <code>$NODEID+0x180</code> can be right for node 5 and fail for node 100. And two correct files can disturb each other in one network. This chapter finds both."),
        f'<h2>{t("Formeln für alle Node-IDs", "Formulas for every node-ID")}</h2>',
        b.shot("nodeids", t("Ansicht der $NODEID-Formeln", "View of the $NODEID formulas"), box=(73, 76, 847, 440), marks=[(1, "NodeIdsButton", .5, -.4), (2, "NodeIdsSummary", .97, .5), (3, 890, 300)]),
        b.legend(
            (t("Einblenden.", "Show."), t(f"Die Ansicht {ui('View_NodeIds')} unter den Reitern.", f"The view {ui('View_NodeIds')} below the tabs.")),
            (t("Ergebnis.", "Result."), t("Jede Formel wird für Node-ID 1 bis 127 ausgewertet. Formeln mit einem Problem stehen oben.", "Every formula is evaluated for node-ID 1 to 127. Formulas with a problem come first.")),
            (t("Problem.", "Problem."), t("Was nicht stimmt und bei welchen Node-IDs. Ein Klick wählt das Objekt aus.", "What is wrong, and for which node-IDs. A click selects the object."))),
        f'<h2>{t("Was die Ansicht findet", "What the view finds")}</h2>',
        b.bullets(
            t("ein Ergebnis, das nicht in den Datentyp passt oder außerhalb der Grenzen liegt", "a result that does not fit the data type or is outside the limits"),
            t("eine CAN-ID, die mehr als 11 Bit braucht oder die CiA 301 für etwas anderes vorsieht", "a CAN-ID that needs more than 11 bits, or that CiA 301 reserves for something else"),
            t("dieselbe CAN-ID an zwei Stellen desselben Geräts, wenn eine davon sendet", "the same CAN-ID in two places of one device, when one of them sends")),
        b.note(t(f"<strong>In einer DCF</strong> warnt auch die Gerätekarte, wenn eine Formel mit der eingestellten Node-ID kein Ergebnis hat. Der konfigurierte Wert bleibt dann, wie er war, und du entscheidest.",
                 f"<strong>In a DCF</strong> the device card also warns when a formula has no result with the node-ID that is set. The configured value then stays as it was, and you decide.")))

    b.page(f'<h2 style="margin-top:0">{t("Die CAN-IDs eines Geräts", "The CAN-IDs of a device")}</h2><p>',
        t(f"Die Ansicht {ui('View_CanIds')} listet auf, welche CAN-IDs eine Datei belegt: SYNC, TIME, EMCY, SDO, PDO und SRDO.",
          f"The view {ui('View_CanIds')} lists the CAN-IDs a file uses: SYNC, TIME, EMCY, SDO, PDO and SRDO."), "</p><br>",
        b.two(b.shot("canids", t("CAN-IDs eines Antriebs mit Node-ID 5", "CAN-IDs of a drive with node-ID 5"), box=(400, 134, 521, 600), marks=[(1, 870, 230), (2, 495, 354), (3, 735, 354), (4, 800, 490)]),
            b.legend(
            (t("Landkarte.", "Map."), t("Ein Balken steht für 128 CAN-IDs, eine 29-Bit-CAN-ID bekommt einen eigenen. Ein Klick zeigt nur diesen Bereich.", "A bar stands for 128 CAN-IDs; a 29-bit CAN-ID gets one of its own. A click shows only that range.")),
            (t("Format.", "Format."), t("11 Bit, 29 Bit oder beide.", "11 bits, 29 bits or both.")),
            (t("Filter.", "Filter."), t("Nach CAN-ID, Objekt oder Dienst.", "By CAN-ID, object or service.")),
            (t("Eintrag.", "Entry."), t("CAN-ID, Dienst, Richtung, Zustand und Rohwert. Ein Klick wählt das Objekt aus.", "CAN-ID, service, direction, state and raw value. A click selects the object.")), cls="one"), "100mm 1fr"),
        f'<h2>{t("Die Zustände", "The states")}</h2>',
        b.table(None,
            (ui("Inspect_Active")[1:-1], t("Die CAN-ID ist belegt.", "The CAN-ID is in use.")),
            (ui("Inspect_Disabled")[1:-1], t("Bit 31 der COB-ID ist gesetzt, das PDO ist also abgeschaltet.", "Bit 31 of the COB-ID is set, so the PDO is switched off.")),
            (ui("Inspect_Conflict")[1:-1], t("Das Gerät sendet an zwei Stellen mit derselben CAN-ID.", "The device sends with the same CAN-ID in two places.")),
            (ui("Inspect_Unresolved")[1:-1], t(f"In der EDS steht eine Formel. Welche CAN-ID daraus wird, zeigt erst eine DCF, siehe {b.ref('18')}.", f"The EDS holds a formula. Only a DCF shows which CAN-ID it becomes, see {b.ref('18')}.")),
            widths=("24%", "76%")))

    b.page(f'<h2 style="margin-top:0">{t("Konflikte zwischen Geräten", "Conflicts between devices")}</h2><p>',
        t(f"Lege die DCF- und XDC-Dateien eines Netzes in einen Ordner und prüfe ihn, siehe {b.ref('9')}. Über der Dateiliste steht dann die Karte {ui('Network_Title')}.",
          f"Put the DCF and XDC files of a network into one folder and validate it, see {b.ref('9')}. The card {ui('Network_Title')} then stands above the list of files."), "</p><br>",
        b.shot("network", t("Drei Konflikte zwischen vier Ventilen", "Three conflicts between four valves"), box=(73, 270, 1167, 480), marks=[(1, 1090, 347), (2, 1090, 396), (3, 1090, 445), (4, 300, 625)]),
        b.legend(
            (t("Doppelte Node-ID.", "Duplicate node-ID."), t("<code>valve-6.dcf</code> ist eine Kopie, deren Node-ID niemand geändert hat.", "<code>valve-6.dcf</code> is a copy whose node-ID nobody changed.")),
            (t("Doppelte CAN-ID.", "Duplicate CAN-ID."), t("Zwei Geräte senden mit derselben CAN-ID. Die Liste nennt das Objekt dazu.", "Two devices send with the same CAN-ID. The list names the object.")),
            (t("Verschiedene Bitraten.", "Different bit rates."), t("Ein Ventil ist auf 500 kbit/s eingestellt, die anderen auf 250.", "One valve is set to 500 kbit/s, the others to 250.")),
            (t("Jede Datei für sich", "Each file by itself"), t("ist in Ordnung. Der Konflikt zeigt sich erst im Vergleich.", "is fine. The conflict only shows when they are compared."))),
        f'<h2>{t("Welche Dateien zu einem Netz gehören", "Which files belong to one network")}</h2>',
        b.bullets(
            t("Alle DCF und XDC im geprüften Ordner und seinen Unterordnern, die dieselbe Netzwerknummer haben. Keine Nummer zählt wie eine eigene.", "All DCF and XDC files in the validated folder and its subfolders that have the same network number. No number counts like a number of its own."),
            t("Willst du nur ein Netz ansehen, prüfe nur dessen Ordner. Ein Ordner über mehreren Maschinen meldet sonst Konflikte zwischen ihnen.", "To look at a single network, validate its folder only. Otherwise a folder above several machines reports conflicts between them."),
            t("Eine DCF und die daraus umgewandelte XDC mit gleichem Namen, gleicher Node-ID und gleichem Knotennamen zählen als ein Gerät. Widersprechen sich die beiden, zum Beispiel bei einer CAN-ID, ist das ein eigener Konflikt.", "A DCF and the XDC converted from it count as one device if name, node-ID and node name are the same. If the two contradict each other, for example in a CAN-ID, that is a conflict of its own.")),
        f'<h2>{t("Was verglichen wird", "What is compared")}</h2><p>',
        t("Verglichen werden die CAN-IDs von SYNC, TIME, EMCY, SDO, PDO und SRDO, die ein Gerät sendet. Mehrere Geräte dürfen dieselbe CAN-ID empfangen. Abgeschaltete PDOs zählen nicht. Bei den Bitraten bleibt ein Gerät außen vor, dessen Datei keine gültige nennt.",
          "The comparison covers the CAN-IDs of SYNC, TIME, EMCY, SDO, PDO and SRDO that a device sends. Several devices may receive the same CAN-ID. PDOs that are switched off do not count. For the bit rates, a device whose file states no valid one is left out."), "</p>",
        b.note(t("<strong>Im Bericht:</strong> Der Ordnerbericht nennt die Konflikte in einem eigenen Teil. Sie zählen nicht zu den Fehlern einer Datei.",
                 "<strong>In the report:</strong> The folder report has a part of its own for the conflicts. They do not count as errors of a file.")))

    b.page(f'<h2 style="margin-top:0">{t("Alle CAN-IDs eines Netzes", "All CAN-IDs of a network")}</h2><p>',
        t(f"Die Schaltfläche {ui('Inspect_Map')} in der Ordnerprüfung zeigt die CAN-IDs aller Geräte in einer Tabelle. So findest du auch eine freie CAN-ID für ein weiteres Gerät.",
          f"The button {ui('Inspect_Map')} of the folder validation shows the CAN-IDs of all devices in one table. It also helps you find a free CAN-ID for another device."), "</p><br>",
        b.shot("allocation", t("CAN-ID-Belegung von vier Ventilen", "CAN-ID allocation of four valves"), box=(0, 0, 1140, 345), marks=[(1, 100, 67), (2, 480, 67), (3, 240, 122), (4, 1100, 275)]),
        b.legend(
            (t("Netz.", "Network."), t("Nur ein Netz zeigen, wenn der Ordner mehrere enthält.", "Show a single network if the folder holds several.")),
            (t("Format und Filter.", "Format and filter."), t("Wie in der Ansicht einer Datei, dazu nach Knoten und Dateiname.", "As in the view of one file, and by node and file name too.")),
            (t("Bereiche.", "Ranges."), t("Wie viele der 128 CAN-IDs belegt sind. Rot heißt, dass es darin einen Konflikt gibt.", "How many of the 128 CAN-IDs are in use. Red means that there is a conflict in it.")),
            (t("Zeile.", "Row."), t("Ein Klick öffnet die Datei und wählt das Objekt aus.", "A click opens the file and selects the object."))),
        f'<h2>{t("Weitergeben und automatisch prüfen", "Share it, and check it automatically")}</h2>',
        b.bullets(
            t(f"{ui('Network_AllRows')} schreibt die Tabelle als CSV, JSON oder PDF. Sie enthält immer alle Zeilen, auch die ausgefilterten.", f"{ui('Network_AllRows')} writes the table as CSV, JSON or PDF. It always contains all rows, including those a filter hides."),
            t(f"{ui('Palette_ExportNetworkDbc')} in der Karte {ui('Network_Title')} schreibt die PDOs des Netzes für einen Bus-Analyser, siehe {b.ref('24')}.", f"{ui('Palette_ExportNetworkDbc')} in the card {ui('Network_Title')} writes the PDOs of the network for a bus analyser, see {b.ref('24')}."),
            t("In einer CI-Pipeline findet <code>edsdcf-check network</code> dieselben Konflikte.", "In a CI pipeline, <code>edsdcf-check network</code> finds the same conflicts.")),
        b.note(t("<strong>Unvollständig?</strong> Lässt sich eine Datei nicht lesen oder fehlt einer DCF die Node-ID, steht das rot über der Tabelle. Dann können Konflikte fehlen.",
                 "<strong>Incomplete?</strong> If a file cannot be read, or a DCF has no node-ID, a red line above the table says so. Conflicts may then be missing.")))


def create(b, chapter):
    t, ui, k = b.t, b.ui, b.k
    chapter("11",
        t("Ein neues Gerät beginnt mit einer Vorlage. Sie enthält die Objekte, die das Geräteprofil verlangt, und besteht die Prüfung ohne Fehler.",
          "A new device starts from a template. It contains the objects the device profile requires and passes the validation without errors."),
        b.shot("new", t("Auswahl der Vorlage", "Choosing the template"), box=(73, 51, 1167, 722), marks=[(1, 1083, 200), (2, "ChooseSourceButton", 1.08, .5), (3, "CreateButton", -.15, .5)]),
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
        b.two(b.shot("new-end", t("Formular für das neue Gerät", "Form for the new device"), box=(204, 60, 680, 640),
                     marks=[(1, "VendorNameBox", .93, 0), (2, "RevisionNumberBox", .9, 0), (3, "BitRateList", .92, .25), (4, "TxPdosBox", .93, 0)]),
            b.legend(
                (t("Hersteller und Produkt.", "Vendor and product."), t("Der Herstellername ist Pflicht. CiA 306 verlangt ihn.", "The vendor name is required. CiA 306 demands it.")),
                (t("Identität.", "Identity."), t("Die Nummern landen auch im Objekt <code>0x1018</code>. Zur Herstellernummer zeigt das Programm, auf wen sie bei CAN in Automation registriert ist. Ohne Herstellernummer meldet die Prüfung eine Warnung.", "The numbers also go into object <code>0x1018</code>. For the vendor number the application shows who it is registered to at CAN in Automation. Without a vendor number the validation shows a warning.")),
                (t("Bitraten.", "Bit rates."), t("Alle, die das Gerät unterstützt. Mindestens eine.", "All that the device supports. At least one.")),
                (t("Anzahl der PDOs.", "Number of PDOs."), t(f"Zusätzliche PDOs sind noch leer. Du mappst sie wie in {b.ref('14')}.", f"Additional PDOs are still empty. Map them as in {b.ref('14')}.")), cls="one"), "100mm 1fr"),
        f'<h2>{t("Das neue Gerät speichern", "Save the new device")}</h2>',
        b.shot("created", t("Neu erstellter Antrieb", "The newly created drive"), box=(0, 51, 922, 325)),
        b.cap(t("Der Antrieb aus der Vorlage CiA 402. Das Schild „nicht gespeichert“ bleibt, bis du ihn sicherst.", "The drive from the CiA 402 template. The badge “not saved” stays until you save it.")), "<p>",
        t(f"{k('Ctrl', 'S')} fragt nach Ordner und Name. Hier entscheidest du auch zwischen EDS und XDD. Ändern kannst du das später nur durch Umwandeln, siehe {b.ref('19')}.",
          f"{k('Ctrl', 'S')} asks for folder and name. This is also where you choose between EDS and XDD. Later you can change that only by converting, see {b.ref('19')}."), "</p>",
        b.note(t(f"<strong>Variante eines Geräts:</strong> Mit {ui('New_ChooseSource')} oder {ui('Action_NewFromDevice')} im Menü {ui('Menu_Reuse')} übernimmst du alle Objekte und Angaben einer EDS. Ändere dann Produktname, Bestellcode und Nummern. Die ursprüngliche Datei bleibt, wie sie ist.",
                 f"<strong>A variant of a device:</strong> {ui('New_ChooseSource')}, or {ui('Action_NewFromDevice')} in the menu {ui('Menu_Reuse')}, takes over all objects and data of an EDS. Then change product name, order code and numbers. The original file stays as it is.")))

    chapter("12",
        t("Was einen Stift trägt, kannst du ändern. Das Programm prüft die Eingabe sofort und hält jeden Schritt fest.",
          "Whatever has a pencil can be changed. The application checks your input at once and remembers every step."),
        b.two(b.shot("edit", t("Eingabe des Standardwerts", "Entering the default value"), box=(922, 552, 318, 165))
              + b.cap(t(f"{k('Enter')} übernimmt, {k('Esc')} verwirft.", f"{k('Enter')} applies, {k('Esc')} cancels.")),
              b.shot("edit-error", t("Abgelehnte Eingabe 70000", "Refused input 70000"), box=(922, 552, 318, 165))
              + b.cap(t("70000 passt nicht in <code>UNSIGNED16</code>. Die Eingabe bleibt offen, damit du sie korrigieren kannst.", "70000 does not fit into <code>UNSIGNED16</code>. The input stays open so that you can correct it."))),
        f'<h2>{t("Werte eingeben", "Entering values")}</h2>',
        b.table((t("Schreibweise", "Notation"), t("Beispiel", "Example"), t("Hinweis", "Note")),
            (t("Dezimal", "Decimal"), "<code>1500</code>", t("negative Zahlen mit Minus", "negative numbers with a minus sign")),
            (t("Hexadezimal", "Hexadecimal"), "<code>0x5DC</code>", t("bleibt in der Datei so stehen, wie du es tippst", "stays in the file as you type it")),
            (t("Mit Node-ID", "With node-ID"), "<code>$NODEID+0x180</code>", t("die CAN-ID folgt der Node-ID, siehe Kapitel 10", "the CAN-ID follows the node-ID, see chapter 10")),
            (t("Kommazahl", "Real number"), "<code>1.5</code>, <code>1e3</code>", t("immer mit Punkt, für <code>REAL32</code> und <code>REAL64</code>", "for <code>REAL32</code> and <code>REAL64</code>")),
            (t("Leer", "Empty"), "", t("entfernt einen optionalen Wert", "removes an optional value")),
            widths=("24%", "30%", "46%")),
        f'<h2>{t("Werte außerhalb der Grenzen", "Values outside the limits")}</h2>',
        b.two("<p>" + t("Ein Wert, der nicht zum Datentyp passt, wird abgelehnt. Ein Wert, der nur die Grenzen des Herstellers überschreitet, wird übernommen.", "A value that does not fit the data type is refused. A value that only exceeds the vendor’s limits is accepted.") + "</p><p>"
              + t("Du siehst dann eine Warnung unter dem Wert, und die Prüfung meldet <code>VAL004</code>. So bleibt die Entscheidung bei dir.", "You then see a warning below the value, and the validation reports <code>VAL004</code>. The decision stays with you.") + "</p>",
              b.shot("details-outside", t("Konfigurierter Wert 1500 außerhalb der Grenzen", "Configured value 1500 outside the limits"), box=(922, 420, 318, 165)), "1fr 78mm"),
        f'<h2>{t("Rückgängig machen", "Undo")}</h2><p>',
        t(f"{k('Ctrl', 'Z')} nimmt den letzten Schritt zurück, {k('Ctrl', 'Y')} stellt ihn wieder her. Fahre mit der Maus über den Pfeil in der Befehlsleiste, dann siehst du, welche Änderung gemeint ist.",
          f"{k('Ctrl', 'Z')} takes back the last step, {k('Ctrl', 'Y')} restores it. Point at the arrow in the command bar to see which change it means."), "</p>")

    b.page(f'<h2 style="margin-top:0">{t("Mehrere Objekte auf einmal ändern", "Change several objects at once")}</h2>',
        b.two(b.shot("multi", t("Karte für drei ausgewählte Objekte", "Card for three selected objects"), box=(922, 134, 318, 489)),
            "<p>" + t(f"Wähle im Baum oder in der Tabelle mehrere Zeilen aus. Rechts erscheint eine gemeinsame Karte für Zugriff, PDO-Mapping, Standardwert, Grenzen, die beiden <code>ObjFlags</code> und die Befehle für alle Objekte.", f"Select several rows in the tree or the table. A common card appears on the right, with access, PDO mapping, default value, limits, the two <code>ObjFlags</code> and the commands for all objects.") + "</p><p>"
            + t("Haben die Objekte verschiedene Werte, steht dort „Gemischt“. Deine Auswahl gilt für alle Zeilen, die sie annehmen können, und zählt als ein Schritt.", "If the objects have different values, it says “Mixed”. Your choice applies to all rows that can take it, and counts as one step.") + "</p><p>"
            + t(f"<strong>Standardwert und Grenzen:</strong> Der Stift setzt für alle denselben Wert. Passt er zu einem der Datentypen nicht, ändert sich keine Zeile. {ui('Selection_RemoveDefaults')} und {ui('Selection_RemoveLimits')} leeren die Angaben.", f"<strong>Default value and limits:</strong> The pencil sets the same value for all. If it does not fit one of the data types, no row changes. {ui('Selection_RemoveDefaults')} and {ui('Selection_RemoveLimits')} clear the entries.") + "</p><p>"
            + t("Wie du Werte umrechnest, Objekte umbenennst und Texte ersetzt, steht auf den nächsten Seiten.", "The next pages show how to calculate values, rename objects and replace text.") + "</p>", "78mm 1fr"),
        f'<h2>{t("Angaben zu Gerät und Datei", "Device and file data")}</h2>',
        b.two("<p>" + t("Die Karten der Datei stehen in der Ansicht „Übersicht“. Auch hier führt der Stift zur Eingabe.", "The cards of the file are in the view “Overview”. Here too, the pencil leads to the input.") + "</p><p>"
            + t("Weiter unten folgen die Gerätedetails mit Herstellernummer und unterstützten Bitraten, bei einer DCF auch die Inbetriebnahme. Änderst du dort die Node-ID, rechnet das Programm die davon abhängigen Werte neu aus.", "Further down are the device details with vendor number and supported bit rates, and for a DCF the commissioning data. If you change the node-ID there, the application recalculates the values that depend on it.") + "</p><p>"
            + t("Dateiname, Zeichensatz und die Datumsangaben pflegt das Programm beim Speichern selbst.", "File name, encoding and dates are maintained by the application when it saves.") + "</p>",
            b.shot("card", t("Gerätekarte einer DCF", "Device card of a DCF"), box=(405, 142, 500, 325)), "1fr 88mm"))

    b.page(f'<h2 style="margin-top:0">{t("Konfigurierte Werte umrechnen", "Calculate configured values")}</h2>',
        b.two(b.shot("scale", t("Karte mit Faktor 1.1", "Card with the factor 1.1"), box=(926, 168, 312, 560), marks=[(1, "SelectionValueField", .6, .75), (2, "SelectionFactorBox", .85, 0), (3, "SelectionScalePreview", .8, .5)]),
            "<p>" + t("In einer DCF oder XDC setzt die Karte auch die konfigurierten Werte aller ausgewählten Objekte.", "In a DCF or XDC the card also sets the configured values of all selected objects.") + "</p>"
            + b.legend(
                (t("Ein Wert für alle.", "One value for all."), t(f"Der Stift setzt überall denselben Wert. {ui('Selection_UseDefaults')} nimmt für jede Zeile ihren eigenen Standardwert.", f"The pencil sets the same value everywhere. {ui('Selection_UseDefaults')} takes the default value of each row.")),
                (t("Faktor und Summand.", "Factor and addend."), t("Erst wird multipliziert, dann addiert. Bei ganzen Zahlen wird gerundet.", "The factor comes first, then the addend. Whole numbers are rounded.")),
                (t("Vorschau.", "Preview."), t("Du siehst die ersten Ergebnisse, bevor sich etwas ändert.", "You see the first results before anything changes.")), cls="one")
            + b.note(t("<strong>Alles oder nichts:</strong> Kann eine Zeile den neuen Wert nicht aufnehmen, bleibt jede unverändert, und die Karte nennt den Grund. Werte außerhalb der Grenzen sind nur eine Warnung.",
                       "<strong>All or nothing:</strong> If one row cannot hold the new value, none changes, and the card gives the reason. Values outside the limits are only a warning.")), "74mm 1fr"),
        f'<h2>{t("Umbenennen, duplizieren, verschieben, entfernen", "Rename, duplicate, move, remove")}</h2>',
        b.two("<p>" + t(f"Die vier Schaltflächen unten auf der Karte arbeiten mit allen ausgewählten Zeilen. {k('F2')} öffnet das Umbenennen direkt.", f"The four buttons further down the card work on all selected rows. {k('F2')} opens the rename form directly.") + "</p>"
            + b.bullets(
                t("<strong>Umbenennen:</strong> <code>{name}</code> steht für den bisherigen Namen, <code>{n}</code> für eine laufende Nummer.", "<strong>Rename:</strong> <code>{name}</code> stands for the current name, <code>{n}</code> for a running number."),
                t("<strong>Duplizieren und verschieben:</strong> Du gibst den neuen Index des ersten Objekts ein, die anderen behalten ihren Abstand.", "<strong>Duplicate and move:</strong> You enter the new index of the first object; the others keep their distance."),
                t("<strong>Ausnahmen:</strong> Subindex 0 und Pflichtobjekte bleiben, wo es nötig ist. Die Karte und das Formular sagen das vorher.", "<strong>Exceptions:</strong> Sub-index 0 and mandatory objects stay where necessary. The card and the form say so beforehand.")),
            b.shot("rename", t("Drei Objekte umbenennen", "Renaming three objects"), box=(80, 216, 306, 254)), "1fr 74mm"))

    b.page(f'<h2 style="margin-top:0">{t("Die Identität an zwei Stellen", "The identity in two places")}</h2><p>',
        t("Hersteller-, Produkt- und Revisionsnummer stehen zweimal in der Datei: im Gerätekopf und im Objekt <code>0x1018</code>. Weichen sie voneinander ab, erkennt ein Steuerungsprogramm das Gerät womöglich nicht. Die Übersicht stellt beide gegenüber.",
          "Vendor, product and revision number are in the file twice: in the device header and in object <code>0x1018</code>. If they differ, a control program may not recognise the device. The overview sets them side by side."), "</p><br>",
        b.two(b.shot("identity", t("Karte Identität mit einer Abweichung", "Card Identity with a mismatch"), box=(408, 356, 500, 384), marks=[(1, 893, 440), (2, 850, 645), (3, "ApplyIdentityButton", 1.08, .5)]),
            b.legend(
                (t("Ergebnis.", "Result."), t("Identisch, Abweichung oder fehlt. Bei einer DCF zählt der konfigurierte Wert.", "Match, mismatch or missing. In a DCF the configured value counts.")),
                (t("Entscheidung.", "Decision."), t("Zu jeder Abweichung wählst du, welcher Wert gelten soll. Voreingestellt bleiben beide, wie sie sind.", "For every mismatch you choose which value should apply. By default both stay as they are.")),
                (t("Übernehmen.", "Apply."), t("Ändert alles Gewählte in einem Schritt.", "Changes everything you chose in one step.")), cls="one"), "100mm 1fr"),
        f'<h2>{t("Welcher Wert ist der richtige?", "Which value is right?")}</h2>',
        b.bullets(
            t("Das Gerät meldet im Netz, was in <code>0x1018</code> steht. Frag im Zweifel die Firmware oder den Hersteller, nicht die Datei.", "In the network the device reports what is in <code>0x1018</code>. If in doubt, ask the firmware or the manufacturer, not the file."),
            t("Bei einer EDS meldet auch die Prüfung die Abweichung, als Warnung <code>MND005</code>.", "For an EDS the validation reports the mismatch too, as the warning <code>MND005</code>."),
            t("Für die Seriennummer gibt es im Gerätekopf kein Feld. Dort steht „Fehlt“ oder „Nicht bewertet“.", "The device header has no field for the serial number. It says “Missing” or “Not assessed” there.")),
        b.note(t(f"<strong>Ausprobieren:</strong> Das Beispiel {ui('Demo_Invalid')} auf der Startseite zeigt genau diesen Fall.", f"<strong>Try it:</strong> The example {ui('Demo_Invalid')} on the welcome page shows this very case.")),
        f'<h2>{t("Speichern", "Save")}</h2>',
        b.bullets(
            t(f"<strong>{k('Ctrl', 'S')} schreibt nur, was du geändert hast.</strong> Kommentare, Leerzeilen, Reihenfolge und Zeichensatz bleiben. In git siehst du nur die Zeilen, um die es geht.", f"<strong>{k('Ctrl', 'S')} writes only what you changed.</strong> Comments, blank lines, order and encoding stay. In git you see only the lines in question."),
            t(f"<strong>Die vorherige Fassung</strong> liegt danach als <code>.bak</code> neben der Datei. Für den Mac App Store siehe {b.ref('2')}.", f"<strong>The previous version</strong> is then beside the file as <code>.bak</code>. For the Mac App Store see {b.ref('2')}."),
            t(f"<strong>{k('Ctrl', 'Shift', 'S')} speichert unter einem anderen Namen.</strong> Auch im anderen Format, siehe {b.ref('19')}.", f"<strong>{k('Ctrl', 'Shift', 'S')} saves under another name.</strong> Also in the other format, see {b.ref('19')}."),
            t("<strong>Hat ein anderes Programm die Datei geändert,</strong> überschreibt EdsDcf Studio sie nicht. Speichere deine Fassung dann unter einem anderen Namen.", "<strong>If another program changed the file,</strong> EdsDcf Studio does not overwrite it. Save your version under another name then."),
            t("<strong>Passt eine Eingabe nicht,</strong> speichert das Programm nicht, sondern zeigt dir die Stelle.", "<strong>If an input is not valid,</strong> the application does not save but shows you the place.")),
        b.note(t("<strong>Grenzen bei XDD und XDC:</strong> Für Upload- und Download-Dateien ist dort kein Platz. Die Revisionsnummer steht als Firmware-Version in der Datei und lässt sich nur ändern, wenn sie eine Zahl ist, also nicht bei <code>V1.04</code>. An diesen Stellen fehlt der Stift.",
                 "<strong>Limits of XDD and XDC:</strong> There is no place for upload and download files. The revision number is in the file as its firmware version and can be changed only if that is a number, so not with <code>V1.04</code>. These places have no pencil.")))

    b.page(f'<h2 style="margin-top:0">{t("Suchen und Ersetzen", "Find and replace")}</h2><p>',
        t(f"{k('Ctrl', 'H')} öffnet eine Seite, die einen Text in den Namen und Werten aller Objekte ersetzt. Auf dem Mac ist es {k('⌥', '⌘', 'F')}. Sind mehrere Zeilen ausgewählt, sucht sie zuerst nur dort.",
          f"{k('Ctrl', 'H')} opens a page that replaces a text in the names and values of all objects. On a Mac it is {k('⌥', '⌘', 'F')}. If several rows are selected, it starts with those only."), "</p><br>",
        b.shot("replace", t("Suchen und Ersetzen mit zwei Treffern", "Find and replace with two matches"), box=(235, 112, 850, 335), marks=[(1, "ScopeBox", 1.02, 0), (2, "PatternBox", 1.12, .5), (3, 850, 400)]),
        b.legend(
            (t("Suchen in.", "Search in."), t("Namen und Werte zusammen oder nur eines davon: Name, Standardwert, Grenzwerte, konfigurierter Wert oder <code>Denotation</code>.", "Names and values together or just one of them: name, default value, limits, configured value or <code>Denotation</code>.")),
            (t("Genauer suchen.", "Narrow it down."), t("Groß- und Kleinschreibung beachten, oder nur ganze Namen und Werte. Das hilft bei kurzen Texten wie <code>0</code>.", "Match the case, or whole names and values only. This helps with short texts such as <code>0</code>.")),
            (t("Vorschau.", "Preview."), t("Jede Änderung steht vorher da. Nimm den Haken weg, wo sie nicht passt. Was ungültig wäre, ist grau und nennt den Grund.", "Every change is listed first. Untick those you do not want. What would be invalid is grey and gives the reason."))),
        b.note(t(f"<strong>Ein Schritt:</strong> Alle Ersetzungen zusammen nimmst du mit einem {k('Ctrl', 'Z')} zurück. Kommentare, Verknüpfungen und die Angaben zu Gerät und Datei durchsucht die Seite nicht.",
                 f"<strong>One step:</strong> One {k('Ctrl', 'Z')} takes back all replacements together. The page does not search comments, links or the device and file data.")),
        f'<h2>{t("Mit regulären Ausdrücken", "With regular expressions")}</h2><p>',
        t(f"Mit dem Haken {ui('Replace_Pattern')} beschreibst du ein Muster statt eines festen Textes. Was eine Klammer findet, setzt du im neuen Text mit <code>$1</code>, <code>$2</code> und so weiter wieder ein.",
          f"With the tick {ui('Replace_Pattern')} you describe a pattern instead of a fixed text. What a pair of brackets finds, you put into the new text with <code>$1</code>, <code>$2</code> and so on."), "</p><br>",
        b.shot("replacepattern", t("Zwei Namen mit einem regulären Ausdruck umstellen", "Rearranging two names with a regular expression"), box=(235, t(205, 188), 850, 235)),
        b.cap(t("<code>(.+)</code> findet hier „Position“ und „Velocity“, <code>$1</code> setzt das Wort wieder ein.", "Here <code>(.+)</code> finds “Position” and “Velocity”, and <code>$1</code> puts the word back in.")), "<p>",
        t("Rückverweise wie <code>\\1</code> und Lookarounds wie <code>(?=…)</code> gibt es nicht. Dann erscheint unter den Feldern ein Hinweis, und nichts wird ersetzt.",
          "References back such as <code>\\1</code> and lookarounds such as <code>(?=…)</code> are not available. A message then appears below the boxes, and nothing is replaced."), "</p>")

    chapter("13",
        t("Das Objektverzeichnis wächst mit deinem Gerät. Du kannst einzelne Objekte anlegen, verschieben und ganze Gruppen aus anderen Dateien übernehmen.",
          "The object dictionary grows with your device. You can create single objects, move them, and take whole groups over from other files."),
        b.two(b.shot("add", t("Formular für ein neues Objekt", "Form for a new object"), box=(73, 134, 320, 490)),
            b.steps(
                t("<strong>Klicke auf „Hinzufügen“</strong> über dem Objektverzeichnis.", "<strong>Click “Add”</strong> above the object dictionary."),
                t("<strong>Gib den Index ein,</strong> hexadezimal, mit oder ohne <code>0x</code>. Ist er schon vergeben, sagt das Programm es dir.", "<strong>Enter the index</strong> in hexadecimal, with or without <code>0x</code>. If it is taken, the application tells you."),
                t("<strong>Vergib Name, Objekttyp und Datentyp.</strong> Der Datentyp entfällt bei <code>ARRAY</code>, <code>RECORD</code> und <code>DOMAIN</code>.", "<strong>Set name, object type and data type.</strong> An <code>ARRAY</code>, <code>RECORD</code> or <code>DOMAIN</code> has no data type here."),
                t(f"<strong>Klicke auf {ui('Form_Add')}.</strong> Das neue Objekt ist ausgewählt, und du kannst rechts Werte und Grenzen ergänzen.", f"<strong>Click {ui('Form_Add')}.</strong> The new object is selected, and you can add values and limits on the right."))
            + b.note(t("<strong>Subobjekte:</strong> Mit <code>2001:03</code> im Feld „Index“ legst du ein Subobjekt an. Bei einem <code>ARRAY</code> oder <code>RECORD</code> führt auch „Aktionen“ dorthin.",
                       "<strong>Sub-objects:</strong> Type <code>2001:03</code> into the “Index” box to add a sub-object. For an <code>ARRAY</code> or <code>RECORD</code>, “Actions” gets you there too.")), "73mm 1fr"),
        f'<h2>{t("Womit ein neues Objekt beginnt", "What a new object starts with")}</h2>',
        b.bullets(
            t("Ein <code>VAR</code> ist lesbar und schreibbar (<code>rw</code>) und nicht PDO-mappbar.", "A <code>VAR</code> is readable and writable (<code>rw</code>) and not PDO-mappable."),
            t("Ein <code>ARRAY</code> oder <code>RECORD</code> hat zuerst nur Subindex 0. Dessen Zähler führt das Programm mit.", "An <code>ARRAY</code> or <code>RECORD</code> has only sub-index 0 at first. The application keeps its counter up to date."),
            t("Ein <code>DEFTYPE</code> oder <code>DEFSTRUCT</code> beschreibt einen Datentyp. Sein Index liegt zwischen 0001 und 025F.", "A <code>DEFTYPE</code> or <code>DEFSTRUCT</code> describes a data type. Its index is from 0001 to 025F."),
            t("In welche Objektliste der EDS es gehört, entscheidet das Programm anhand des Index.", "The application decides from the index which object list of the EDS it belongs to.")),
        f'<h2>{t("Duplizieren, verschieben, entfernen", "Duplicate, move, remove")}</h2>',
        b.table((t("Unter „Aktionen“", "In “Actions”"), t("Was passiert", "What happens")),
            (ui("Action_Duplicate")[1:-1], t("Legt eine Kopie mit allen Subobjekten unter einem neuen Index an.", "Creates a copy with all sub-objects at a new index.")),
            (ui("Action_Move")[1:-1], t("Gibt dem Objekt einen neuen Index. PDO- und SRDO-Mappings und Multiplex-Listen, die darauf zeigen, ziehen mit um. Für alles andere siehe Kapitel 7.", "Gives the object a new index. PDO and SRDO mappings and multiplexed lists that point to it move along. For everything else see chapter 7.")),
            (ui("Action_Remove")[1:-1], t(f"Entfernt es ohne Rückfrage. {k('Ctrl', 'Z')} holt es zurück. Subindex 0 lässt sich nicht einzeln entfernen.", f"Removes it without asking. {k('Ctrl', 'Z')} brings it back. Sub-index 0 cannot be removed on its own.")),
            widths=("32%", "68%")))

    b.page(f'<h2 style="margin-top:0">{t("Objekte kopieren und einfügen", "Copy and paste objects")}</h2>',
        b.two(b.steps(
                t(f"<strong>Wähle ein oder mehrere Objekte</strong> im Baum oder in der Tabelle und drücke {k('Ctrl', 'C')}. Ein Subobjekt steht für sein ganzes Objekt.", f"<strong>Select one or more objects</strong> in the tree or the table and press {k('Ctrl', 'C')}. A sub-object stands for its whole object."),
                t(f"<strong>Wechsle in den anderen Reiter</strong> und drücke dort {k('Ctrl', 'V')}. Es kann auch dieselbe Datei sein oder ein zweites Fenster des Programms.", f"<strong>Go to the other tab</strong> and press {k('Ctrl', 'V')} there. It can also be the same file, or a second window of the application."),
                t("<strong>Gib einen neuen Index ein,</strong> falls einer schon belegt ist. Das Programm schlägt den nächsten freien vor.", "<strong>Enter a new index</strong> if one is already in use. The application suggests the next free one.")),
            b.shot("paste", t("Drei Objekte einfügen, der Index ist belegt", "Pasting three objects, the index is in use"), box=(80, 216, 306, t(217, 204))), "1fr 78mm"),
        b.bullets(
            t("Ein vorhandenes Objekt wird nie ersetzt. Alle eingefügten Objekte zusammen sind ein Schritt.", "An existing object is never replaced. All pasted objects together are one step."),
            t("Das geht auch zwischen den Formaten, zum Beispiel von einer EDS in eine XDD. Aus einer DCF kommen die konfigurierten Werte mit, wenn das Ziel eine DCF oder XDC ist.", "It works across formats too, for example from an EDS to an XDD. From a DCF the configured values come along if the target is a DCF or XDC."),
            t("PDO-Mappings in kopierten Objekten behalten die Adressen, die sie nennen. Verknüpfungen (<code>ObjectLinks</code>) kommen nicht mit.", "PDO mappings inside copied objects keep the addresses they name. Links (<code>ObjectLinks</code>) are not copied.")),
        f'<h2>{t("Den Objekttyp ändern", "Change the object type")}</h2><p>',
        t(f"Der Stift neben {ui('Detail_ObjectType')} ändert, was ein Objekt ist. Der Index bleibt.", f"The pencil beside {ui('Detail_ObjectType')} changes what an object is. The index stays."), "</p>",
        b.table((t("Von", "From"), t("Nach", "To"), t("Was passiert", "What happens")),
            ("<code>ARRAY</code>, <code>RECORD</code>", "<code>VAR</code>", t("Das Subobjekt mit dem niedrigsten Subindex nach 0 wird zum Wert. Die anderen fallen weg, die Statusleiste nennt ihre Zahl.", "The sub-object with the lowest sub-index above 0 becomes the value. The others go; the status bar says how many.")),
            ("<code>VAR</code>", "<code>DOMAIN</code>", t("Grenzen sowie PDO- und SRDO-Mapping entfallen.", "Limits and the PDO and SRDO mapping are dropped.")),
            ("<code>DOMAIN</code>", "<code>VAR</code>", t("Der Datentyp wird <code>UNSIGNED32</code>.", "The data type becomes <code>UNSIGNED32</code>.")),
            (t("kompaktes <code>VAR</code>", "compact <code>VAR</code>"), "<code>ARRAY</code>", t(f"Eine <code>VAR</code> mit <code>CompactSubObj</code> verletzt die Norm. {ui('Action_ExpandObject')} unter „Aktionen“ macht daraus ein <code>ARRAY</code>.", f"A <code>VAR</code> with <code>CompactSubObj</code> breaks the standard. {ui('Action_ExpandObject')} in “Actions” makes it an <code>ARRAY</code>.")),
            widths=("24%", "16%", "60%")), "<p>",
        t("Ein <code>ARRAY</code> oder <code>RECORD</code> wird über den Umweg <code>VAR</code> zum <code>DOMAIN</code>. Zu oder von einem <code>DEFTYPE</code> oder <code>DEFSTRUCT</code> führt kein Weg, weil beide in einem eigenen Indexbereich liegen.",
          "An <code>ARRAY</code> or <code>RECORD</code> becomes a <code>DOMAIN</code> by way of <code>VAR</code>. There is no way to or from a <code>DEFTYPE</code> or <code>DEFSTRUCT</code>, because they have an index range of their own."), "</p>",
        b.note(t(f"<strong>Etwas zu viel entfernt?</strong> {k('Ctrl', 'Z')} bringt auch die weggefallenen Subobjekte zurück.", f"<strong>Removed too much?</strong> {k('Ctrl', 'Z')} brings back the sub-objects too.")))

    b.page(f'<h2 style="margin-top:0">{t("Eigene Strukturen", "Your own structures")}</h2><p>',
        t("Ein <code>DEFSTRUCT</code> beschreibt, wie ein eigener zusammengesetzter Datentyp aufgebaut ist: Jedes Mitglied nennt einen Datentyp. Werte des Geräts stehen darin nicht.",
          "A <code>DEFSTRUCT</code> describes how a composite data type of your own is built: every member names a data type. It holds no values of the device."), "</p><br>",
        b.two(b.shot("defstruct", t("Mitglied eines DEFSTRUCT mit dem Datentyp UNSIGNED32", "Member of a DEFSTRUCT with the data type UNSIGNED32"), box=(926, 134, 314, t(446, 430)), marks=[(1, "MemberTypeField", .72, .5), (2, 1165, t(556, 545))]),
            b.steps(
                t("<strong>Lege das Objekt an.</strong> Klicke auf „Hinzufügen“, gib einen freien Index zwischen 0001 und 025F ein und wähle den Objekttyp <code>DEFSTRUCT</code>.", "<strong>Create the object.</strong> Click “Add”, enter a free index from 0001 to 025F and choose the object type <code>DEFSTRUCT</code>."),
                t("<strong>Füge die Mitglieder hinzu,</strong> zum Beispiel mit <code>0060:01</code> im Feld „Index“. Das Formular fragt nach dem Datentyp des Mitglieds.", "<strong>Add the members,</strong> for example with <code>0060:01</code> in the “Index” box. The form asks for the data type of the member."),
                t("<strong>Ändere den Datentyp</strong> später mit dem Stift.", "<strong>Change the data type</strong> later with the pencil."))
            + "<br>" + b.legend(
                (t("Datentyp nach Namen.", "Data type by name."), t("Zur Wahl stehen die Datentypen aus CiA 301 und jeder <code>DEFTYPE</code> deiner Datei.", "You can choose the data types of CiA 301 and every <code>DEFTYPE</code> of your file.")),
                (t("So steht es in der Datei.", "This is in the file."), t("Als Standardwert steht der Index des Datentyps, hier 7 für <code>UNSIGNED32</code>. Das Mitglied selbst ist <code>UNSIGNED16</code>.", "The default value is the index of the data type, here 7 for <code>UNSIGNED32</code>. The member itself is <code>UNSIGNED16</code>.")), cls="one"), "78mm 1fr"),
        f'<h2>{t("Gut zu wissen", "Good to know")}</h2>',
        b.bullets(
            t("Ein <code>DEFSTRUCT</code> lässt sich nicht als Mitglied eines anderen wählen.", "A <code>DEFSTRUCT</code> cannot be chosen as the member of another one."),
            t("Bei älteren Dateien sind die Mitglieder manchmal <code>UNSIGNED8</code>. Dann stehen nur Datentypen zur Wahl, deren Index hineinpasst.", "In older files the members are sometimes <code>UNSIGNED8</code>. Then you can only choose data types whose index fits in."),
            t("Den Zähler in Subindex 0 führt das Programm mit.", "The application keeps the counter in sub-index 0 up to date.")),
        b.note(t("<strong>Beim Verschieben:</strong> Verschiebst du einen <code>DEFTYPE</code>, nennen die Mitglieder und alle Objekte mit diesem Datentyp danach seinen neuen Index. Passt er nicht in ein <code>UNSIGNED8</code> oder gehört er zu einem Datentyp aus CiA 301, bleiben sie stehen, und das Programm meldet es.",
                 "<strong>When moving:</strong> If you move a <code>DEFTYPE</code>, the members and every object with this data type name its new index afterwards. If it does not fit into an <code>UNSIGNED8</code> or belongs to a data type of CiA 301, they stay as they are and the application reports it.")))

    b.page(f'<h2 style="margin-top:0">{t("Objekte aus einer anderen Quelle einfügen", "Insert objects from another source")}</h2>',
        b.shot("insert", t("Objekte aus der Vorlage CiA 402 auswählen", "Choosing objects from the CiA 402 template"), box=(73, 94, 1167, 655), marks=[(1, "SourceBox", -.05, .5), (2, 238, 455), (3, "InsertButton", -.12, .5)]),
        b.steps(
            t(f"<strong>Wähle die Quelle.</strong> Klicke auf „Hinzufügen“ und dann auf {ui('Action_InsertObjects')}. Quelle ist eine Vorlage oder über {ui('Insert_ChooseFile')} jede andere Gerätebeschreibung.", f"<strong>Choose the source.</strong> Click “Add” and then {ui('Action_InsertObjects')}. The source is a template or, with {ui('Insert_ChooseFile')}, any other device description."),
            t("<strong>Hake die Objekte an.</strong> Was deine Datei schon enthält, ist grau. Es wird nie ersetzt.", "<strong>Tick the objects.</strong> What your file already has is greyed out. It is never replaced."),
            t("<strong>Füge sie ein.</strong> Alle zusammen sind ein Schritt und lassen sich gemeinsam zurücknehmen.", "<strong>Insert them.</strong> Together they are one step and can be taken back together.")),
        f'<h2>{t("Eigene Objektgruppen", "Your own object groups")}</h2><p>',
        t(f"Brauchst du dieselben Objekte in mehreren Geräten, wähle sie in der Tabelle aus und klicke auf {ui('Action_SaveObjectGroup')}. Die Gruppe ist eine gewöhnliche EDS-Datei. Du kannst sie im Team weitergeben und beim Einfügen als Quelle wählen.",
          f"If you need the same objects in several devices, select them in the table and click {ui('Action_SaveObjectGroup')}. The group is an ordinary EDS file. You can share it with your team and choose it as the source when inserting."), "</p>",
        b.note(t(f"<strong>Kompakt gespeicherte Objekte:</strong> Manche EDS-Dateien fassen gleichartige Subobjekte mit <code>CompactSubObj</code> in einem Abschnitt zusammen. Um sie einzeln zu ändern, wähle unter „Aktionen“ {ui('Action_ExpandObject')}. Die Datei bekommt dann für jedes Subobjekt einen eigenen Abschnitt.",
                 f"<strong>Compact objects:</strong> Some EDS files put sub-objects of the same kind into one section with <code>CompactSubObj</code>. To change them one by one, choose {ui('Action_ExpandObject')} in “Actions”. The file then gets a section for every sub-object.")))

    chapter("14",
        t("Die PDO-Ansicht zeichnet jedes Telegramm maßstäblich: 8 Byte breit, jedes gemappte Objekt so lang wie seine Bits. Du siehst sofort, was noch hineinpasst.",
          "The PDO view draws every frame to scale: 8 bytes wide, every mapped object as long as its bits. You see at once what still fits."),
        b.shot("pdo-drag", t("PDO-Ansicht, ein Objekt wird auf RPDO 1 gezogen", "PDO view, an object is being dragged onto RPDO 1"), marks=[(1, "PdosButton", .5, 1.25), (2, 350, 757), (3, 888, 446)]),
        b.cap(t("<code>0x6060</code> wird auf RPDO 1 gezogen. Das PDO leuchtet auf, weil dort noch 16 Bit frei sind.", "<code>0x6060</code> is being dragged onto RPDO 1. The PDO lights up because 16 bits are still free there.")),
        f'<h2>{t("Ein Objekt mappen", "Map an object")}</h2>',
        b.steps(
            t(f"<strong>Wechsle zur Ansicht {ui('View_Pdos')}</strong> unter den Reitern.", f"<strong>Go to the view {ui('View_Pdos')}</strong> below the tabs."),
            t("<strong>Wähle das Objekt im Baum oder in der Tabelle.</strong> Ziehen lassen sich nur PDO-mappbare Objekte, für die irgendwo Platz ist.", "<strong>Select the object in the tree or table.</strong> Only PDO-mappable objects that fit somewhere can be dragged."),
            t(f"<strong>Zieh es auf ein PDO.</strong> Ohne Ziehen geht es auch: Klicke am PDO auf {ui('Pdo_Map', '<code>0x6060:00</code>')}.", f"<strong>Drag it onto a PDO.</strong> It also works without dragging: click {ui('Pdo_Map', '<code>0x6060:00</code>')} at the PDO.")),
        b.two(b.shot("pdo-after", t("RPDO 1 mit drei gemappten Objekten", "RPDO 1 with three mapped objects"), box=(414, 440, 495, 300)),
            t("<strong>Fertig gemappt.</strong> Das Objekt belegt jetzt Bit 48 bis 55, und 8 Bit sind noch frei. Den fehlenden Eintrag im Mapping-Parameter <code>0x1600</code> hat das Programm gleich mit angelegt.",
              "<strong>Mapped.</strong> The object now takes bits 48 to 55, and 8 bits are still free. The application also created the missing entry in the mapping parameter <code>0x1600</code>.")
            + b.note(t(f"<strong>Wieder entfernen:</strong> Wähle den Eintrag im PDO und drücke {k('Del')}. Die folgenden Einträge rücken auf.", f"<strong>Remove it again:</strong> Select the entry in the PDO and press {k('Del')}. The entries behind it move up.")), "84mm 1fr", "margin-top:4mm"))

    b.page(f'<h2 style="margin-top:0">{t("Alle PDOs auf einen Blick", "All PDOs at a glance")}</h2>',
        b.two(b.shot("pdo-summary", t("Tabelle mit sieben PDOs", "Table of seven PDOs"), box=(412, 200, 560, 203)),
            "<p>" + t("Die Tabelle über den Karten zeigt die belegten und freien Bits. Ein Klick auf eine Zeile führt zur Karte. Rechts oben exportierst du die PDOs, auch als DBC-Datei.", "A table stands above the cards. It shows the used and the free bits of every PDO. A click on a row takes you to its card. At the top right you export the PDOs as a table or as a DBC file.") + "</p><p>"
            + t("Eine negative Zahl bei den freien Bits heißt: So viele sind zu viel. Ein Strich heißt, dass sich die Belegung nicht feststellen lässt.", "A negative number of free bits says how many there are too many. A dash means that the use cannot be determined.") + "</p>", "94mm 1fr"),
        f'<h2>{t("Eine PDO-Karte lesen", "Reading a PDO card")}</h2>',
        b.two(b.shot("pdo-long", t("TPDO 2 mit 80 gemappten Bits", "TPDO 2 with 80 mapped bits"), box=(410, 170, 510, 565), marks=[(1, 690, 201), (2, 905, 262), (3, 903, 420), (4, 903, 500), (5, 890, 711)]),
            b.legend(
                (t("Parameter.", "Parameters."), t("Kommunikations- und Mapping-Parameter. Ein Klick auf den Index wählt das Objekt aus.", "Communication and mapping parameter. A click on the index selects the object.")),
                (t("Übertragung.", "Transmission."), t("COB-ID, Übertragungsart, Sperrzeit und Ereignis-Timer, mit der Bedeutung in Worten.", "COB-ID, transmission type, inhibit time and event timer, with their meaning in words.")),
                (t("Telegramm.", "Frame."), t("Das Lineal zählt Bytes. Rot umrandet ist, was nicht mehr in die 64 Bit passt.", "The ruler counts bytes. A red outline marks what no longer fits into the 64 bits.")),
                (t("Einträge.", "Entries."), t("Dieselben Objekte als Liste mit ihren Bits. „Auch in TPDO 1“ ist nur ein Hinweis, bei Antrieben ist das üblich.", "The same objects as a list with their bits. “Also in TPDO 1” is only a hint; this is common in drives.")),
                (t("Ohne Mapping.", "Without mapping."), t("Fehlt der Mapping-Parameter, sagt die Karte das. Simulieren lässt sich das PDO dann nicht.", "If the mapping parameter is missing, the card says so. The PDO cannot be simulated then.")), cls="one"), "74mm 1fr"),
        f'<h2>{t("Empfangen oder senden", "Receive or send")}</h2><p>',
        t("Die Richtung gilt immer aus Sicht des Geräts. Ein <strong>RPDO</strong> empfängt das Gerät, zum Beispiel einen Sollwert. Ein <strong>TPDO</strong> sendet es, zum Beispiel einen Istwert. Deshalb passt ein Objekt mit Zugriff <code>ro</code> nur in ein TPDO.",
          "The direction is always seen from the device. The device receives an <strong>RPDO</strong>, for example a setpoint. It sends a <strong>TPDO</strong>, for example an actual value. That is why an object with access <code>ro</code> fits only into a TPDO."), "</p>",
        f'<h2>{t("Reihenfolge ändern", "Change the order")}</h2><p>',
        t("Wähle einen Eintrag aus. Mit den Pfeilen daneben rückt er nach vorn oder nach hinten. Ziehst du ein neues Objekt auf einen vorhandenen Eintrag, landet es davor.",
          "Select an entry. The arrows beside it move it towards the start or the end. If you drop a new object on an existing entry, it goes before that one."), "</p>",
        f'<h2>{t("EDS oder DCF?", "EDS or DCF?")}</h2><p>',
        t("In einer EDS änderst du das Standard-Mapping des Geräts, in einer DCF das Mapping dieses einen Knotens. Nimmst du in einer DCF einen Eintrag heraus, bleibt sein Subobjekt mit dem Wert 0 stehen.",
          "In an EDS you change the default mapping of the device, in a DCF the mapping of this one node. If you take out an entry in a DCF, its sub-object stays with the value 0, because the device still has it."), "</p>",
        b.note(t(f"<strong>Abgeschaltete PDOs</strong> tragen ein Schild. Bei ihnen ist Bit 31 der COB-ID gesetzt. {ui('Pdo_MapFixed')} erscheint, wenn der Mapping-Parameter nur lesbar ist.",
                 f"<strong>PDOs that are switched off</strong> carry a chip. Bit 31 of their COB-ID is set. {ui('Pdo_MapFixed')} appears when the mapping parameter is read-only.")))

    chapter("15",
        t("Der Simulator liest ein CAN-Telegramm mit dem Mapping eines PDOs und stellt aus Werten ein Telegramm zusammen. So prüfst du einen Trace oder dein Steuerungsprogramm, ohne ein Gerät anzuschließen.",
          "The simulator reads a CAN frame with the mapping of a PDO, and composes a frame from values. You check a trace or your control program without connecting a device."),
        b.two(b.shot("simulator", t("PDO-Simulator mit einer Zeile aus candump", "PDO simulator with a line from candump"), box=(412, 150, 498, 395), marks=[(1, "PdoBox", .9, 0), (2, "FrameBox", .95, 0), (3, "ValueRows", .93, .22)]),
            b.legend(
                ("PDO.", t("Ohne CAN-ID wählst du es selbst.", "Without a CAN-ID you choose it yourself.")),
                (t("CAN-Telegramm.", "CAN frame."), t("Bytes in Hex oder eine Zeile aus candump, PCAN (<code>.trc</code>) oder Vector (<code>.asc</code>). Die CAN-ID darin wählt das PDO.", "Bytes in hex, or a line from candump, PCAN (<code>.trc</code>) or Vector (<code>.asc</code>). The CAN-ID in it chooses the PDO.")),
                (t("Werte.", "Values."), t("Tippst du hier, ändert sich das Telegramm, und umgekehrt.", "Type here and the frame changes, and the other way round.")), cls="one"), "100mm 1fr"),
        f'<h2>{t("So gehst du vor", "What to do")}</h2>',
        b.steps(
            t(f"<strong>Wechsle zur Ansicht {ui('View_Pdos')}</strong> und klicke an einem PDO auf {ui('Sim_Open')}. Ist die Schaltfläche grau, steht der Grund auf der Karte.", f"<strong>Go to the view {ui('View_Pdos')}</strong> and click {ui('Sim_Open')} at one of them. If the button is grey, the card gives the reason."),
            t("<strong>Füge ein Telegramm ein.</strong> Das Feld ist schon markiert.", "<strong>Paste a frame.</strong> The box is already selected."),
            t("<strong>Lies oder ändere die Werte.</strong> Passt eine Zahl nicht in den Datentyp, steht das darunter, und das Telegramm bleibt.", "<strong>Read or change the values.</strong> If a number does not fit the data type, it says so below, and the frame stays.")),
        f'<h2>{t("Einheiten und Skalierung", "Units and scaling")}</h2>',
        b.two("<p>" + t("Kennt die Datei Skalierung und Einheit, steht hinter dem Rohwert der physikalische Wert. Auch ihn kannst du eingeben.", "If the file states scaling and unit, the engineering value stands behind the raw one. You can type that too.") + "</p>"
            + b.bullets(
                t("<strong>XDD und XDC</strong> nennen Offset, Faktor und Einheit beim Parameter.", "<strong>XDD and XDC</strong> state offset, factor and unit with the parameter."),
                t("<strong>EDS und DCF</strong> haben dafür kein Feld. Dort zählen die Einheiten-Objekte von CiA 401, 402, 404 und 408.", "<strong>EDS and DCF</strong> have no field for it. There the unit objects of CiA 401, 402, 404 and 408 count.")),
            b.shot("scaling", t("Druck und Temperatur mit Einheit", "Pressure and temperature with their units"), box=(440, 306, 455, 172)), "1fr 84mm"))

    b.page(f'<h2 style="margin-top:0">{t("Lesen zwei Versionen dasselbe?", "Do two versions read the same?")}</h2>',
        b.two(b.shot("simulator-compare", t("Gegenbeispiel: Beide Versionen lesen das Telegramm verschieden", "Counterexample: the two versions read the frame differently"), box=(412, 150, 500, 540), marks=[(1, "VersionBox", .8, 0), (2, "CounterexampleButton", 1.08, .5), (3, "ValueRows", 1, .55)]),
            b.legend(
                (t("Andere Version.", "Other version."), t("Eine offene Datei oder eine von der Festplatte.", "An open file or one from disk.")),
                (t("Gegenbeispiel.", "Counterexample."), t("Sucht ein Telegramm, das beide verschieden lesen. Gibt es keines, sagt das Programm das.", "Looks for a frame that both read differently. If there is none, the application says so.")),
                (t("Unterschied.", "Difference."), t("Hier wurde aus <code>INTEGER32</code> ein <code>UNSIGNED32</code>. Länge und CAN-ID sind gleich, negative Positionen aber nicht.", "Here <code>INTEGER32</code> became <code>UNSIGNED32</code>. Length and CAN-ID are the same, but negative positions are not.")), cls="one"), "100mm 1fr"),
        f'<h2>{t("Testfälle", "Test cases")}</h2>',
        b.two("<p>" + t(f"Ein Testfall hält ein Telegramm und die erwarteten Werte fest. Gib ihm einen Namen und klicke auf {ui('Sim_AddTest')}. Alle Testfälle laufen nach jeder Änderung von selbst. Schlägt einer fehl, nennt er das Objekt, den erwarteten und den gelesenen Wert.",
                        f"A test case keeps a frame and the values you expect from it. Give it a name and click {ui('Sim_AddTest')}. All test cases run by themselves after every change. One that fails names the object, the expected and the read value.") + "</p><p>"
            + t("Sie liegen als <code>drive-1.pdotests.json</code> neben <code>drive-1.eds</code>. Nimm die Datei mit in deine Versionsverwaltung.", "They are kept as <code>drive-1.pdotests.json</code> beside <code>drive-1.eds</code>. Put the file under version control with it.") + "</p>",
            b.shot("simulator-tests", t("Ein bestandener Testfall", "A test case that passed"), box=(412, 462, 498, 262)), "1fr 84mm"),
        f'<h2>{t("Die nächste Version testen", "Test the next version")}</h2><p>',
        t(f"Öffne die neue Gerätedatei, starte den Simulator und wähle mit {ui('Sim_OpenTests')} die Testfälle der alten. Du siehst sofort, welche Telegramme jetzt anders gelesen werden.",
          f"Open the new device file, start the simulator and choose the test cases of the old one with {ui('Sim_OpenTests')}. You see at once which frames are read differently now."), "</p>",
        b.note(t("<strong>Nicht simuliert werden</strong> Multiplex-PDOs, CAN FD und PDOs, deren Mapping abgeschaltet oder länger als ein Telegramm ist. Testfälle enthalten Rohwerte, keine Einheiten.",
                 "<strong>Not simulated</strong> are multiplexed PDOs, CAN FD, and PDOs whose mapping is off or longer than a frame. Test cases hold raw values, not units.")))

    chapter("16",
        t("Geräte mit CANopen Safety übertragen sicherheitsrelevante Daten zweimal: einmal normal und einmal mit umgekehrten Bits. Die SRDO-Ansicht zeigt beide Telegramme untereinander.",
          "Devices with CANopen Safety transmit safety-relevant data twice: once as they are and once with every bit inverted. The SRDO view shows both frames one below the other."),
        '<div style="margin:-2mm 0 5mm">', b.note(t("<strong>Das ist eine Prüfung der Datei, keine Bewertung der funktionalen Sicherheit.</strong> EdsDcf Studio vergleicht nur, was in der Datei steht. Ob eine Sicherheitsfunktion ihren Zweck erfüllt, muss auf anderem Weg nachgewiesen werden: durch Analyse, Validierung an der Maschine und die dafür vorgesehenen Verfahren.",
                 "<strong>This is a check of the file, not an assessment of functional safety.</strong> EdsDcf Studio only compares what the file says. Whether a safety function serves its purpose has to be shown in other ways: by analysis, by validation at the machine and by the procedures made for that.")), "</div>",
        b.shot("srdo", t("SRDO-Ansicht eines Drehgebers", "SRDO view of an encoder"), box=(73, 76, 847, 645), marks=[(1, "SrdosButton", .5, -.4), (2, "ExportSafetyButton", 1.04, .5), (3, 893, 470), (4, 893, 568), (5, t(830, 893), t(701, 684))]),
        b.legend(
            (t("Einblenden.", "Show."), t("Die Ansicht gibt es nur bei Geräten mit SRDOs.", "Only devices with SRDOs have this view.")),
            (t("Vergleichen und exportieren.", "Compare and export."), t("Zwei Safety-Konfigurationen gegenüberstellen oder die Parameter als Bericht schreiben.", "Set two safety configurations side by side, or write the parameters as a report.")),
            (t("Zwei Telegramme.", "Two frames."), t("Normale Daten oben, invertierte darunter, im selben Maßstab.", "Plain data above, inverted data below, on the same scale.")),
            (t("Paare.", "Pairs."), t("Je zwei Einträge gehören zusammen. Die Pfeile schieben das Paar nach vorn oder hinten, das Kreuz entfernt es ganz.", "Two entries each belong together. The arrows move the pair forwards or backwards; the cross removes all of it.")),
            (t("Prüfsumme.", "Signature."), t("Der Wert aus <code>0x13FF</code> im Vergleich mit dem berechneten.", "The value from <code>0x13FF</code> compared with the calculated one."))))

    b.page(f'<h2 style="margin-top:0">{t("Was die Ansicht prüft", "What the view checks")}</h2>',
        b.bullets(
            t("Richtung, die beiden COB-IDs und Zeiten, die 0 sind", "the direction, the two COB-IDs, and times that are 0"),
            t("Paare, denen eine Hälfte oder beide fehlen oder deren Hälften verschieden lang sind", "pairs that lack one half or both, or whose halves differ in length"),
            t("Objekte, die fehlen, nicht in ein SRDO dürfen oder deren Zugriff nicht zur Richtung passt", "objects that are missing, may not go into an SRDO, or whose access does not fit the direction"),
            t("ob <code>InvertedSRAD</code> dasselbe Objekt nennt wie das Mapping", "whether <code>InvertedSRAD</code> names the same object as the mapping")), "<p>",
        t("Was nicht passt, steht in ganzen Sätzen über den Telegrammen. Steht dort nichts, hat die Ansicht in der Datei keinen Widerspruch gefunden. Mehr sagt das nicht aus.",
          "What does not fit is said in full sentences above the frames. If there is nothing, the view found no contradiction in the file. It means no more than that."), "</p>",
        f'<h2>{t("Ein Paar mappen", "Map a pair")}</h2>',
        b.steps(
            t("<strong>Wähle das Objekt mit den normalen Daten.</strong> Es braucht den Haken „SRDO-Mapping“ und unter <code>InvertedSRAD</code> die Adresse des invertierten Objekts. Beides stellst du in den Details ein.", "<strong>Select the object with the plain data.</strong> It needs the tick “SRDO mapping” and, in <code>InvertedSRAD</code>, the address of the inverted object. You set both in the details."),
            t("<strong>Zieh es auf ein SRDO</strong> oder klicke dort auf die Schaltfläche, die beide Objekte nennt. Das Gegenstück kommt mit.", "<strong>Drag it onto an SRDO</strong> or click the button there that names both objects. The counterpart comes along."),
            t("<strong>Ordne die Paare,</strong> falls die Reihenfolge im Telegramm nicht stimmt. Die Pfeile neben einem Paar schieben beide Hälften zusammen.", "<strong>Order the pairs</strong> if their sequence in the frame is not right. The arrows beside a pair move both halves together."),
            t("<strong>Sieh dir die Prüfsumme an,</strong> bevor du speicherst.", "<strong>Look at the signature</strong> before you save.")),
        f'<h2>{t("Die Prüfsumme in <code>0x13FF</code>", "The signature in <code>0x13FF</code>")}</h2><p>',
        t("Ein Gerät mit CANopen Safety nimmt eine Konfiguration nur an, wenn die Prüfsumme zu den Parametern passt.", "A device with CANopen Safety accepts a configuration only if the signature matches the parameters."), "</p>",
        b.table((t("Vor deiner Änderung", "Before your change"), t("Was das Programm tut", "What the application does")),
            (t("Die Prüfsumme passte.", "The signature matched."), t("Es berechnet sie im selben Schritt neu und sagt das in der Statusleiste.", "It calculates it anew in the same step and says so in the status bar.")),
            (t("Die Prüfsumme passte nicht.", "The signature did not match."), t(f"Es lässt sie stehen. {ui('Srdo_StoreSignature')} schreibt die neue, wenn du die Parameter geprüft hast.", f"It leaves it alone. {ui('Srdo_StoreSignature')} writes the new one once you have checked the parameters.")),
            (t("Du änderst sie selbst.", "You change it yourself."), t("Dein Wert bleibt.", "Your value stays.")),
            widths=("36%", "64%")), "<p>",
        t("Den Eintrag <code>0x13FE</code>, mit dem ein Gerät die Konfiguration bestätigt bekommt, schreibt EdsDcf Studio nie. Das geschieht am Gerät.",
          "EdsDcf Studio never writes the entry <code>0x13FE</code>, which confirms the configuration to a device. That is done at the device."), "</p>",
        f'<h2>{t("Zwei Safety-Konfigurationen vergleichen", "Compare two safety configurations")}</h2><p>',
        t(f"{ui('Srdo_Compare')} wechselt in den Vergleich ({b.ref('20')}) und zeigt dort nur SRDO-Parameter, Prüfsummen und die Objekte, die in SRDOs gemappt sind.",
          f"{ui('Srdo_Compare')} goes to the comparison ({b.ref('20')}) and shows only SRDO parameters, signatures and the objects mapped into SRDOs."), "</p>",
        b.note(t("<strong>Eine passende Prüfsumme</strong> heißt nur, dass sie zu den gespeicherten Parametern gehört. Ob diese Parameter für deine Maschine richtig sind, sagt sie nicht. Zeigt die Ansicht bei einer Datei vom Hersteller eine Abweichung, frage beim Hersteller nach.",
                 "<strong>A signature that matches</strong> only means that it belongs to the stored parameters. It does not say whether these parameters are right for your machine. If the view shows a difference in a file from the manufacturer, ask the manufacturer.")))

    b.page(f'<h2 style="margin-top:0">{t("Eine EDS ohne feste Node-ID", "An EDS without a fixed node-ID")}</h2><p>',
        t("Die Prüfsumme hängt auch von den COB-IDs ab. In einer EDS stehen dafür oft Formeln wie <code>0xFF+2*$NODEID</code>, und eine Node-ID hat sie nicht. Das Programm vergleicht die gespeicherte Prüfsumme deshalb mit dem Ergebnis für jede Node-ID von 1 bis 127.",
          "The signature also depends on the COB-IDs. An EDS often has formulas for them, such as <code>0xFF+2*$NODEID</code>, and it has no node-ID. The application therefore compares the stored signature with the result for every node-ID from 1 to 127."), "</p><br>",
        b.two(b.shot("srdopreview", t("SRDO 1 mit der Vorschau für Node-ID 5", "SRDO 1 with the preview for node-ID 5"), box=(410, 215, 496, t(660, 642)), marks=[(1, "PreviewNodeIdBox", 1.3, .5), (2, 885, 395), (3, 885, 815)]),
            b.legend(
                (t("Vorschau.", "Preview."), t("Wähle die Node-ID, die das Gerät bekommen soll. Von selbst ist keine eingestellt, und die Datei ändert sich nicht.", "Choose the node-ID the device is going to have. None is set by itself, and the file does not change.")),
                (t("COB-IDs.", "COB-IDs."), t("Unter der Formel steht, was sie für diese Node-ID ergibt.", "Below the formula you see its result for this node-ID.")),
                (t("Prüfsumme.", "Signature."), t("Der gespeicherte Wert gehört hier zu Node-ID 1. Fett steht darunter, was die Parameter mit Node-ID 5 ergeben.", "Here the stored value belongs to node-ID 1. In bold below it is what the parameters give with node-ID 5.")), cls="one")
            + "<p>" + t("Die Auswahl erscheint nur, wenn eine Prüfsumme von der Node-ID abhängt.", "The choice only appears when a signature depends on the node-ID.") + "</p>", "92mm 1fr"),
        f'<h2>{t("Was die Ansicht zur Prüfsumme sagt", "What the view says about the signature")}</h2>',
        b.table((t("Ergebnis", "Result"), t("Bedeutung", "Meaning")),
            (t("Passt mit einer Node-ID", "Matches with a node-ID"), t("Die Datei wurde für diese Node-ID berechnet. Bei jeder anderen braucht das Gerät eine neue Prüfsumme.", "The file was calculated for this node-ID. With any other one the device needs a new signature.")),
            (t("Passt mit keiner", "Matches with none"), t("Prüfsumme und Parameter gehören nicht zusammen. Frage beim Hersteller nach.", "Signature and parameters do not belong together. Ask the manufacturer.")),
            (t("Keine gespeichert", "None is stored"), t("Das ist nur ein Hinweis: Die Prüfsumme steht erst mit der Node-ID fest.", "This is only information: the signature is not known before the node-ID is.")),
            (t("Keine Zahl oder nicht vergleichbar", "No number, or not comparable"), t("Der gespeicherte Wert lässt sich nicht prüfen. Sieh ihn dir im Quelltext an.", "The stored value cannot be checked. Look at it in the source.")),
            widths=("32%", "68%")),
        b.note(t(f"<strong>Für das Gerät am Bus:</strong> Leite aus der EDS eine DCF mit seiner Node-ID ab, siehe {b.ref('18')}. Eine Prüfsumme, die in der EDS passt, berechnet das Programm dabei für diesen Knoten neu. Die Statusleiste nennt die SRDOs, auch die, bei denen du nachsehen musst.",
                 f"<strong>For the device on the bus:</strong> Derive a DCF with its node-ID from the EDS, see {b.ref('18')}. The application then calculates a signature that matches in the EDS anew for this node. The status bar names the SRDOs, including those you have to look at.")))

    chapter("17",
        t("Ein Geräteprofil wie CiA 402 schreibt Objekte vor. Die Profilansicht zeigt, welche davon fehlen, und legt sie auf Wunsch an.",
          "A device profile such as CiA 402 prescribes objects. The profile view shows which of them are missing and creates them if you wish."),
        b.shot("profile", t("Profilansicht mit zwei fehlenden Objekten", "Profile view with two missing objects"), marks=[(1, "ProfileButton", .5, 1.3), (2, "ProfileSummary", .7, .5), (3, 785, 218), (4, 730, 390), (5, "ProfileChip", 1.25, .5)]),
        b.cap(t("In diesem Antrieb fehlen zwei Pflichtobjekte. Dieselben zwei meldet auch die Prüfung.", "This drive lacks two required objects. The validation reports the same two.")),
        b.legend(
            (t("Profil einblenden.", "Show the profile."), t(f"Die Ansicht {ui('View_Profile')} unter den Reitern.", f"The view {ui('View_Profile')} below the tabs.")),
            (t("Ergebnis.", "Result."), t("Wie viele der Pflichtobjekte fehlen.", "How many of the required objects are missing.")),
            (t("Hinzufügen.", "Add."), t("Das Plus legt ein Objekt an, die Schaltfläche darüber alle fehlenden auf einmal.", "The plus creates one object, the button above it all missing ones at once.")),
            (t("Pflicht und optional.", "Required and optional."), t("Ein Klick auf ein vorhandenes Objekt wählt es aus. Die optionalen klappst du unten auf.", "A click on an existing object selects it. Unfold the optional ones at the bottom.")),
            (t("Geprüftes Profil.", "Checked profile."), t("Das Schild nennt das Profil, gegen das die Datei geprüft wurde.", "The chip names the profile the file was checked against."))),
        f'<h2>{t("Woher das Programm das Profil kennt", "How the application knows the profile")}</h2><p>',
        t("Das Profil steht im Gerätetyp, Objekt <code>0x1000</code>. Nennt er kein bekanntes Profil, sagt die Ansicht das. Welche Objekte Pflicht sind, hängt auch vom Gerät ab: Ein Antrieb im Positionsmodus braucht andere als einer im Drehmomentmodus.",
          "The profile is in the device type, object <code>0x1000</code>. If it names no known profile, the view says so. Which objects are required also depends on the device: a drive in position mode needs others than one in torque mode."), "</p>",
        b.note(t("<strong>Alle vier Formate:</strong> Die Profilansicht gibt es für EDS, DCF, XDD und XDC. Geprüft werden kann ein Profil, für das es Regeln gibt. Sonst ist das Schild grau und nennt den Grund.",
                 "<strong>All four formats:</strong> The profile view works for EDS, DCF, XDD and XDC. A profile can be checked if there are rules for it. Otherwise the chip is grey and gives the reason.")))


def use(b, chapter):
    t, ui, k = b.t, b.ui, b.k
    chapter("18",
        t("Die EDS beschreibt den Gerätetyp, die DCF ein bestimmtes Gerät in deinem Netz. EdsDcf Studio leitet sie in einem Schritt ab.",
          "The EDS describes the device type, the DCF one particular device in your network. EdsDcf Studio derives it in one step."),
        b.shot("dcf", t("Formular DCF erstellen", "The Create DCF form"), box=(255, 110, 800, 480), marks=[(1, "NodeIdBox", .93, 0), (2, "BitRateBox", .8, 0), (3, "NodeNameBox", .96, 0), (4, "NetNumberBox", .93, 0)]),
        b.legend(
            ("Node-ID.", t("1 bis 127, jede nur einmal im Netz.", "1 to 127, each only once in the network.")),
            (t("Bitrate.", "Bit rate."), t("Zur Wahl stehen die Bitraten, die das Gerät unterstützt.", "The choice is limited to the bit rates the device supports.")),
            (t("Knotenname.", "Node name."), t("Zum Beispiel der Einbauort. Ohne Namen meldet die Prüfung eine Warnung.", "For example where the device is installed. Without a name the validation shows a warning.")),
            (t("Netzwerk.", "Network."), t("Name und Nummer, falls deine Anlage mehrere Netze hat.", "Name and number, if your plant has several networks."))),
        f'<h2>{t("So gehst du vor", "What to do")}</h2>',
        b.steps(
            t(f"<strong>Öffne die EDS</strong> und klicke in der Übersicht oder im Menü {ui('Menu_Reuse')} auf {ui('Action_CreateDcf')}.", f"<strong>Open the EDS</strong> and click {ui('Action_CreateDcf')} in the overview or in the menu {ui('Menu_Reuse')}."),
            t(f"<strong>Fülle das Formular aus</strong> und klicke auf {ui('Dcf_Create')}. Die DCF öffnet sich in einem neuen Reiter, die EDS bleibt unverändert.", f"<strong>Fill in the form</strong> and click {ui('Dcf_Create')}. The DCF opens in a new tab; the EDS stays as it is."),
            t(f"<strong>Trage die Werte für diesen Knoten ein.</strong> Jedes Objekt hat jetzt die Zeile {ui('Detail_Value')}. Der Standardwert bleibt daneben sichtbar.", f"<strong>Enter the values for this node.</strong> Every object now has the row {ui('Detail_Value')}. The default value stays visible beside it."),
            t(f"<strong>Speichere mit {k('Ctrl', 'S')}.</strong> Mit dieser Datei richten Konfigurationswerkzeuge oder ein CANopen-Manager den Knoten ein.", f"<strong>Save with {k('Ctrl', 'S')}.</strong> Configuration tools or a CANopen manager set up the node with this file.")))

    b.page(f'<h2 style="margin-top:0">{t("Die fertige DCF", "The finished DCF")}</h2>',
        b.shot("dcf-created", t("Neu erstellte DCF neben der EDS", "New DCF beside the EDS"), box=(0, 51, 1240, 500), marks=[(1, 545, 72), (2, 905, 320)]),
        b.legend(
            (t("Eigener Reiter.", "A tab of its own."), t("Der Name kommt von der EDS. Beim Speichern kannst du ihn ändern, etwa in <code>valve-5.dcf</code>.", "The name comes from the EDS. You can change it when saving, for example to <code>valve-5.dcf</code>.")),
            (t("Knoten.", "Node."), t("Node-ID, Bitrate und Knotenname änderst du später hier mit dem Stift.", "Change node-ID, bit rate and node name here later with the pencil."))),
        f'<h2>{t("Werte mit <code>$NODEID</code>", "Values with <code>$NODEID</code>")}</h2><p>',
        t("Viele COB-IDs hängen von der Node-ID ab. In der EDS steht dann ein Ausdruck, in der DCF zusätzlich das Ergebnis für diesen Knoten:",
          "Many COB-IDs depend on the node-ID. The EDS then holds an expression, the DCF also the result for this node:"), "</p>",
        b.table((t("Objekt", "Object"), t("Standardwert in der EDS", "Default value in the EDS"), t("Konfigurierter Wert für Node-ID 5", "Configured value for node-ID 5")),
            ("<code>0x1400:01</code>", "<code>$NODEID+0x200</code>", "<code>0x205</code>"),
            ("<code>0x1800:01</code>", "<code>$NODEID+0x180</code>", "<code>0x185</code>"), widths=("26%", "37%", "37%")), "<p>",
        t("Änderst du die Node-ID der DCF, rechnet das Programm diese Werte im selben Schritt neu aus. Die Statusleiste sagt, wie viele es waren. Fehlt einer fremden DCF die Node-ID oder die Bitrate, bleibt das Feld leer. Ohne Node-ID haben die Formeln kein Ergebnis, bis du sie einträgst.",
          "If you change the node-ID of the DCF, the application recalculates these values in the same step. The status bar says how many there were. If a DCF from elsewhere has no node-ID or no bit rate, the field is empty. Without a node-ID the formulas have no result until you enter one."), "</p>",
        f'<h2>{t("Mehrere gleiche Geräte", "Several identical devices")}</h2><p>',
        t(f"Erstelle für jeden Knoten eine eigene DCF aus derselben EDS. Mit dem Vergleich in {b.ref('20')} siehst du danach, worin sich zwei Knoten unterscheiden.",
          f"Create a DCF of its own for every node from the same EDS. The comparison in {b.ref('20')} then shows how two nodes differ."), "</p>",
        b.note(t(f"<strong>Nur geänderte Werte ansehen:</strong> Der Filter hat bei einer DCF die Auswahl {ui('Filter_Configured')}.", f"<strong>See only configured values:</strong> For a DCF the filter offers {ui('Filter_Configured')}.")))

    chapter("19",
        t("Manche Werkzeuge lesen nur EDS, andere nur XDD. EdsDcf Studio wandelt in beide Richtungen um und sagt genau, was dabei verloren geht.",
          "Some tools read only EDS, others only XDD. EdsDcf Studio converts in both directions and says exactly what is lost."),
        b.shot("convert", t("XDD aus einer EDS mit der Liste der Abweichungen", "XDD from an EDS with the list of differences"), box=(0, 51, 1240, 560), marks=[(1, 556, 72), (2, "ConversionToggle", -.1, .5), (3, "ConversionEntries", .93, .1)]),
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
            t(f"<strong>Klicke in der Übersicht oder im Menü {ui('Menu_Reuse')} auf {ui('Action_Convert', 'XDD')}.</strong> Der Name der Schaltfläche richtet sich nach dem Format der Datei.", f"<strong>Click {ui('Action_Convert', 'XDD')} in the overview or in the menu {ui('Menu_Reuse')}.</strong> The caption depends on the format of the file."),
            t("<strong>Sieh dir die Abweichungen an.</strong> Kommentare und herstellereigene Schlüssel einer EDS haben in XDD zum Beispiel keinen Platz.", "<strong>Look at the differences.</strong> Comments and vendor-specific keys of an EDS, for example, have no place in XDD."),
            t(f"<strong>Speichere das Ergebnis,</strong> wenn nichts Wichtiges fehlt. {ui('Palette_ExportConversionReport')} hält die Abweichungen fest, denn die Liste verschwindet mit dem Reiter.", f"<strong>Save the result</strong> if nothing important is missing. {ui('Palette_ExportConversionReport')} keeps the differences, because the list goes with the tab.")),
        b.note(t("<strong>Behalte die Originaldatei.</strong> Eine Hin- und Rückumwandlung stellt nicht wieder her, was das andere Format nicht aufnehmen konnte.", "<strong>Keep the original file.</strong> Converting there and back does not restore what the other format could not hold.")))

    b.page(f'<h2 style="margin-top:0">{t("Direkt im anderen Format speichern", "Save directly in the other format")}</h2><p>',
        t("Weißt du schon, dass du die Datei im anderen Format brauchst? Dann wandelt „Speichern unter“ sie in einem Schritt um.",
          "Do you know already that you need the file in the other format? Then “Save as” converts it in one step."), "</p><br>",
        b.two(b.shot("saveas", t("Rückfrage mit den Abweichungen vor dem Speichern", "Question with the differences before saving")),
            b.steps(
                t(f"<strong>Drücke {k('Ctrl', 'Shift', 'S')}.</strong> Der Dialog bietet neben dem Format der Datei auch das Gegenstück an.", f"<strong>Press {k('Ctrl', 'Shift', 'S')}.</strong> The dialog offers the counterpart beside the format of the file."),
                t("<strong>Gib einen Namen mit der passenden Endung ein,</strong> bei einer EDS also <code>.xdd</code>, bei einer DCF <code>.xdc</code>. Umgekehrt geht es genauso.", "<strong>Enter a name with the right extension,</strong> which is <code>.xdd</code> for an EDS and <code>.xdc</code> for a DCF. It works the other way round too."),
                t("<strong>Lies die Abweichungen.</strong> Sie stehen vollständig da, bevor etwas geschrieben wird. Mit „Abbrechen“ bleibt alles, wie es ist. Ohne Abweichungen entfällt die Frage.", "<strong>Read the differences.</strong> All of them are listed before anything is written. “Cancel” leaves everything as it is. Without differences there is no question.")), "88mm 1fr"),
        f'<h2>{t("Was danach offen ist", "What is open afterwards")}</h2>',
        b.bullets(
            t("Die neue Datei öffnet sich in einem eigenen Reiter. Dort steht auch die Liste der Abweichungen.", "The new file opens in a tab of its own. The list of differences is there too."),
            t("Das Original behält seinen Reiter, seine Datei und alles, was du noch nicht gespeichert hast.", "The original keeps its tab, its file and everything you have not saved yet."),
            t("Beide sind von da an unabhängig. Eine Änderung in der einen Datei kommt nicht in die andere.", "From then on the two are independent. A change in one file does not reach the other.")),
        f'<h2>{t("Welcher Weg passt?", "Which way fits?")}</h2>',
        b.table((t("Du willst", "You want"), t("Nimm", "Use")),
            (t("das Ergebnis erst ansehen oder weiterbearbeiten", "to look at the result first, or to edit it"), t(f"{ui('Action_Convert', 'XDD')} im Menü {ui('Menu_Reuse')}", f"{ui('Action_Convert', 'XDD')} in the menu {ui('Menu_Reuse')}")),
            (t("sofort eine Datei im anderen Format", "a file in the other format right away"), t("„Speichern unter“", "“Save as”")),
            widths=("55%", "45%")))

    chapter("20",
        t("Was hat sich zwischen zwei Fassungen geändert? Der Vergleich antwortet Objekt für Objekt statt Zeile für Zeile, auch über Formate hinweg.",
          "What changed between two versions? The comparison answers object by object instead of line by line, across formats too."),
        b.shot("compare", t("Vergleich zweier EDS-Dateien", "Comparison of two EDS files"), box=(0, 0, 1240, 500), marks=[(1, "LeftBox", .75, .5), (2, "SwapButton", .5, 1.35), (3, "DescriptionsToggle", .5, -.45), (4, 1120, 397), (5, "TakeSeveralRightButton", 1.7, .5)]),
        b.legend(
            (t("Zwei Seiten.", "Two sides."), t("Wähle ein offenes Dokument oder über das Ordnersymbol eine Datei.", "Choose an open document, or a file with the folder icon.")),
            (t("Tauschen.", "Swap."), t("Vertauscht links und rechts.", "Exchanges left and right.")),
            (t("Arten.", "Kinds."), t("Werte, Struktur und beschreibende Texte einzeln ein- und ausblenden.", "Show or hide values, structure and descriptive text separately.")),
            (t("Übernehmen.", "Take over."), t("Die Pfeile kopieren den Unterschied nach links oder rechts.", "The arrows copy the difference to the left or right.")),
            (t("Alle auf einmal.", "All at once."), t("Übernimmt alles, was die Liste gerade zeigt, oder die ausgewählten Zeilen.", "Takes over everything the list shows, or the selected rows."))),
        f'<h2>{t("Vergleichen und übernehmen", "Compare and take over")}</h2>',
        b.steps(
            t(f"<strong>Wechsle mit {k('Ctrl', '3')} zu {ui('Rail_Compare')}</strong> und wähle links die alte, rechts die neue Fassung.", f"<strong>Go to {ui('Rail_Compare')} with {k('Ctrl', '3')}</strong> and choose the old version on the left, the new one on the right."),
            t("<strong>Lies die Liste.</strong> Jede Zeile nennt das Objekt und darunter die Werte beider Seiten. Ein Doppelklick zeigt es im Dokument.", "<strong>Read the list.</strong> Every row names the object and below it the values of both sides. A double click shows it in its document."),
            t(f"<strong>Übernimm, was du brauchst.</strong> {k('Alt', '→')} kopiert die ausgewählten Zeilen nach rechts, {k('Alt', '←')} nach links. Das ist eine gewöhnliche Änderung: Du kannst sie zurücknehmen und musst sie speichern.", f"<strong>Take over what you need.</strong> {k('Alt', '→')} copies the selected rows to the right, {k('Alt', '←')} to the left. This is an ordinary change: you can undo it, and you have to save it.")),
        b.note(t("<strong>Was nicht als Unterschied zählt:</strong> Reihenfolge, Kommentare und Schreibweise. <code>0x10</code> und <code>16</code> sind gleich. Bei verschiedenen Formaten wird nur verglichen, was beide ausdrücken können.",
                 "<strong>What does not count as a difference:</strong> order, comments and notation. <code>0x10</code> and <code>16</code> are equal. For different formats, only what both can express is compared.")))

    b.page(f'<h2 style="margin-top:0">{t("Als Vergleichswerkzeug für git", "As a diff tool for git")}</h2><p>',
        t("Liegen deine Gerätebeschreibungen in git, zeigt EdsDcf Studio, was ein Commit am Gerät geändert hat. Richte es einmal ein:",
          "If your device descriptions are in git, EdsDcf Studio shows what a commit changed in the device. Set it up once:"), "</p>",
        b.code("git config --global difftool.edsdcf.cmd 'EdsDcfStudio --diff \"$LOCAL\" \"$REMOTE\"'"), "<p>",
        t("Ersetze <code>EdsDcfStudio</code> durch den vollen Pfad, wenn das Programm nicht im <code>PATH</code> liegt:", "Replace <code>EdsDcfStudio</code> with the full path if the application is not on the <code>PATH</code>:"), "</p>",
        b.table(None, ("Microsoft Store", "<code>edsdcf-studio</code>"), (t("Windows-Installer", "Windows installer"), "<code>\"$LOCALAPPDATA/Programs/EdsDcf Studio/EdsDcfStudio.exe\"</code>"), (t("… für alle Benutzer", "… for all users"), "<code>\"$PROGRAMFILES/EdsDcf Studio/EdsDcfStudio.exe\"</code>"), ("macOS", "<code>\"/Applications/EdsDcf Studio.app/Contents/MacOS/EdsDcfStudio\"</code>"), widths=("26%", "74%")),
        f'<h2>{t("Danach vergleichst du so", "Then compare like this")}</h2>',
        b.code(t("# Arbeitskopie mit dem letzten Stand im Index\n", "# working tree against the index\n") + "git difftool -y -t edsdcf -- '*.eds' '*.dcf'\n\n" + t("# zwei Commits\n", "# two commits\n") + "git difftool -y -t edsdcf HEAD~1 HEAD -- '*.xdd' '*.xdc'"),
        b.bullets(
            t("Für jede geänderte Datei öffnet sich ein Fenster. Schließe es, dann zeigt git die nächste.", "A window opens for every changed file. Close it and git shows the next one."),
            t("Links steht die ältere Fassung. Sie ist eine Kopie, die git danach löscht.", "The older version is on the left. It is a copy that git deletes afterwards."),
            t("Ist rechts die Datei aus deiner Arbeitskopie, kannst du Unterschiede dorthin übernehmen und speichern.", "If the file on the right is from your working tree, you can take differences over into it and save."),
            t("Bei neuen und gelöschten Dateien fehlt eine Seite. Die Statusleiste sagt das.", "New and deleted files have only one side. The status bar says so."),
            t("Mit der Fassung aus dem Mac App Store geht das nicht. Nimm dafür die <code>.dmg</code>.", "This does not work with the version from the Mac App Store. Use the <code>.dmg</code> for it.")),
        f'<h2>{t("Ohne git", "Without git")}</h2><p>', t("Derselbe Aufruf vergleicht zwei beliebige Dateien:", "The same call compares any two files:"), "</p>",
        b.code("EdsDcfStudio --diff device-1.0.eds device-1.1.eds"),
        f'<h2>{t("Den Vergleich weitergeben", "Share the comparison")}</h2><p>',
        t(f"{ui('Action_ExportReport')} über der Liste schreibt sie als HTML, Markdown oder PDF. Das passt zum Beispiel in die Versionshinweise eines Geräts oder in eine Freigabe.",
          f"{ui('Action_ExportReport')} above the list writes it as HTML, Markdown or PDF, for example for the release notes of a device or an approval."), "</p>",
        b.note(t(f"<strong>EDS gegen DCF:</strong> Auch das geht. Das Programm vergleicht dann die konfigurierten Werte der DCF mit den Standardwerten der EDS. So siehst du, was an diesem Knoten vom Auslieferungszustand abweicht.",
                 f"<strong>EDS against DCF:</strong> This works too. The application then compares the configured values of the DCF with the default values of the EDS, so you see where this node departs from the factory settings.")))

    chapter("21",
        t("Der Vergleich zeigt, was sich geändert hat. Die Bewertung sagt dir, was das für bestehende Programme und Maschinen heißt, wenn die neue Version die alte ersetzt.",
          "The comparison shows what changed. The rating tells you what that means for existing programs and machines when the new version replaces the old one."),
        b.shot("compatibility", t("Bewertung zweier Versionen eines Ventils", "Rating of two versions of a valve"), box=(0, 51, 1240, 560), marks=[(1, "CompatibilityToggle", .5, -.75), (2, 650, 215), (3, 200, 425), (4, 1130, 440)]),
        b.legend(
            (t("Einschalten.", "Switch on."), t("Links die bisherige, rechts die neue Version.", "The current version on the left, the new one on the right.")),
            (t("Urteil.", "Verdict."), t("Zählt alle Unterschiede, auch die ausgeblendeten.", "Counts every difference, including hidden ones.")),
            (t("Stufe.", "Rating."), t("Das Schwerste steht oben.", "The most severe come first.")),
            (t("Grund.", "Reason."), t("Was passiert und wen es betrifft.", "What happens and who is affected."))),
        f'<h2>{t("Die vier Stufen", "The four ratings")}</h2>',
        b.table((t("Stufe", "Rating"), t("Bedeutet", "Means"), t("Beispiel", "Example")),
            (f"<strong>{ui('Compat_Impact_Breaking')[1:-1]}</strong>", t("Etwas, das bisher ging, geht nicht mehr.", "Something that worked no longer works."), t("Objekt entfernt, anderer Datentyp", "object removed, other data type")),
            (f"<strong>{ui('Compat_Impact_Review')[1:-1]}</strong>", t("Es kommt darauf an, wie das Gerät benutzt wird.", "It depends on how the device is used."), t("anderer Standardwert, engere Grenzen", "other default value, narrower limits")),
            (f"<strong>{ui('Compat_Impact_Extension')[1:-1]}</strong>", t("Neues kommt dazu, Bisheriges bleibt.", "Something new, nothing lost."), t("neues Objekt, weitere Grenzen", "new object, wider limits")),
            (f"<strong>{ui('Compat_Impact_Editorial')[1:-1]}</strong>", t("Nur Texte für Menschen haben sich geändert.", "Only text for people changed."), t("Name, Beschreibung", "name, description")),
            widths=("20%", "46%", "34%")),
        b.note(t("<strong>Bewertet wird nur, was in den Dateien steht.</strong> Eine Firmware kann sich anders verhalten, ohne dass ihre Beschreibung es verrät. Das Urteil ersetzt keinen Test am Gerät.",
                 "<strong>Only what the files say is rated.</strong> A firmware can behave differently without its description showing it. The verdict does not replace a test with the device.")))

    b.page(f'<h2 style="margin-top:0">{t("Welche meiner Maschinen sind betroffen?", "Which of my machines are affected?")}</h2><p>',
        t(f"Die erste Bewertung gilt für jede denkbare Nutzung. Oft ist aber nur wichtig, was deine Maschinen wirklich verwenden. Füge mit {ui('Compat_AddConfigurations')} ihre DCF- oder XDC-Dateien hinzu.",
          f"The first rating is for any use one can think of. Often it only matters what your machines really use. Add their DCF or XDC files with {ui('Compat_AddConfigurations')}."), "</p><br>",
        b.shot("machines", t("Bewertung für zwei Maschinen", "Rating for two machines"), box=(0, 155, 1240, 455), marks=[(1, 455, 263), (2, 685, 263), (3, 1110, 580)]),
        b.legend(
            (t("Jede Maschine einzeln.", "Each machine."), t("Eine Karte je Datei, mit eigenem Urteil. Die gewählte bestimmt die Stufen in der Liste.", "One card for each file, with its own verdict. The chosen one sets the ratings in the list.")),
            (t("Andere Maschine, anderes Urteil.", "Another verdict."), t("<code>machine-4712.dcf</code> setzt keine eigenen Werte und ist weniger betroffen.", "<code>machine-4712.dcf</code> sets no values of its own and is affected less.")),
            (t("Der Grund für diese Maschine.", "The reason."), t("Ihr Wert 800 liegt über der neuen Obergrenze 500.", "Its value 800 is above the new high limit of 500."))),
        f'<h2>{t("Was die Maschine ändert", "What the machine changes")}</h2>',
        b.bullets(
            t("Es zählt, was sie einstellt, was ihre PDOs und SRDOs übertragen und ihre Bitrate.", "What counts is what it sets, what its PDOs and SRDOs carry, and its bit rate."),
            t(f"Fehlt ein Objekt, das sie nicht verwendet, steht dort {ui('Compat_Impact_Review')}. Ein Steuerungsprogramm könnte es per SDO lesen, und das steht in keiner Datei.", f"If an object is gone that it does not use, the rating is {ui('Compat_Impact_Review')}. A control program might read it by SDO, and no file says so."),
            t("Gehört eine Datei zu einem anderen Hersteller oder Produkt, sagt ihre Karte das.", "If a file belongs to another vendor or product, its card says so.")),
        f'<h2>{t("Danach", "What comes next")}</h2>',
        b.bullets(
            t(f"{ui('Action_ExportReport')} schreibt das Urteil jeder Maschine und die Gründe in einen Bericht.", f"{ui('Action_ExportReport')} writes the verdict of every machine and the reasons to a report."),
            t(f"Im nächsten Kapitel bringst du die Konfigurationen dieser Maschinen auf die neue Version.", f"The next chapter takes the configurations of these machines to the new version."),
            t("In einer CI-Pipeline beantwortet <code>edsdcf-check compatibility</code> dieselbe Frage nach denselben Regeln, mit <code>--configuration</code> auch für Maschinen.", "In a CI pipeline, <code>edsdcf-check compatibility</code> answers the same question by the same rules, with <code>--configuration</code> for machines too.")))

    chapter("22",
        t("Ein Gerät bekommt eine neue Firmware und eine neue EDS. Die Migration sagt für jeden Wert deiner DCF, ob er bleibt, sich ändert oder entfällt, und erstellt die neue Datei.",
          "A device gets a new firmware and a new EDS. The migration says for every value of your DCF whether it stays, changes or goes, and creates the new file."),
        b.shot("migration", t("Migration einer DCF auf Version 2.0 eines Ventils", "Migrating a DCF to version 2.0 of a valve"), box=(0, 51, 1240, 722), marks=[(1, 740, 96), (2, "FilterPanel", .35, .05), (3, 830, 640), (4, "RulePanel", .5, .02), (5, "CreateMigratedButton", .5, -.45)]),
        b.legend(
            (t("Drei Dateien.", "Three files."), t("Deine DCF, die alte EDS (wenn vorhanden) und die neue.", "Your DCF, the old EDS (if there is one) and the new one.")),
            (t("Arten.", "Kinds."), t("Blendet ein, was zu entscheiden, entfallen, neu, angepasst oder übernommen ist.", "Shows what is to be decided, lost, new, adapted or taken over.")),
            (t("Wert.", "Value."), t("Alter und neuer Wert. Ein Fragezeichen wartet auf dich.", "Old and new value. A question mark waits for you.")),
            (t("Entscheidung und Regel.", "Decision and rule."), t("Für die ausgewählten Zeilen, siehe nächste Seite.", "For the selected rows, see the next page.")),
            (t("Erstellen.", "Create."), t("Geht erst, wenn keine Entscheidung mehr offen ist.", "Available once no decision is open."))),
        f'<h2>{t("So gehst du vor", "What to do")}</h2>',
        b.steps(
            t(f"<strong>Wechsle mit {k('Ctrl', '4')} zur Migration</strong> und wähle die Dateien. Die alte EDS findet das Programm selbst, wenn sie neben der DCF liegt.", f"<strong>Go to the migration with {k('Ctrl', '4')}</strong> and choose the files. The application finds the old EDS by itself if it is beside the DCF."),
            t(f"<strong>Entscheide die offenen Zeilen:</strong> {ui('Migrate_Keep')}, {ui('Migrate_TakeDefault')} oder einen anderen Wert eingeben.", f"<strong>Decide the open rows:</strong> {ui('Migrate_Keep')}, {ui('Migrate_TakeDefault')}, or type another value."),
            t(f"<strong>Klicke auf {ui('Migrate_Create')}.</strong> Die neue DCF öffnet sich als nicht gespeicherter Reiter. Deine drei Dateien bleiben unverändert.", f"<strong>Click {ui('Migrate_Create')}.</strong> The new DCF opens as an unsaved tab. Your three files stay as they are.")))

    b.page(f'<h2 style="margin-top:0">{t("Wann du entscheiden musst", "When you have to decide")}</h2>',
        b.table((t("Zustand", "State"), t("Die Frage dahinter", "The question behind it")),
            (ui("Migrate_DefaultChanged")[1:-1], t("Dein Wert ist der alte Standardwert. War er Absicht, oder soll der neue gelten?", "Your value is the old default. Was it chosen, or should the new one apply?")),
            (ui("Migrate_OutOfRange")[1:-1], t("Die neue Version lässt den Wert nicht mehr zu.", "The new version no longer allows the value.")),
            (ui("Migrate_DataTypeChanged")[1:-1], t("Passt der alte Wert noch zum neuen Datentyp? Gefragt wirst du auch, wenn eine Kommazahl dabei ungenauer würde.", "Does the old value still fit the new data type? You are also asked if a real number would lose accuracy.")),
            (ui("Migrate_MappingBroken")[1:-1], t("Ein gemapptes Objekt gibt es nicht mehr. Die Einträge eines Mappings behältst oder ersetzt du gemeinsam. Hat die neue Version für sie keinen Platz, geht nur Ersetzen.", "A mapped object is gone. You keep or replace the entries of a mapping together. If the new version has no place for them, you can only replace them.")),
            widths=("32%", "68%")),
        f'<h2>{t("Regeln für das, was keine Datei verrät", "Rules for what no file can tell")}</h2><p>',
        t("Auf dem Bild gibt das Ventil seinen Druck jetzt in 0,1 bar an. Aus 280 muss also 2800 werden, aber das weiß nur der Hersteller. Trage dafür eine Regel ein:",
          "In the picture the valve now gives its pressure in 0.1 bar. So 280 has to become 2800, but only the manufacturer knows that. Enter a rule for it:"), "</p>",
        b.bullets(
            t(f"<strong>{ui('Migrate_RuleFactor')[1:-1]} und {ui('Migrate_RuleOffset')[1:-1]}</strong> rechnen den Wert um, hier mal 10.", f"<strong>{ui('Migrate_RuleFactor')[1:-1]} and {ui('Migrate_RuleOffset')[1:-1]}</strong> convert the value, here times 10."),
            t("<strong>Verschoben nach</strong> nennt die neue Adresse eines Objekts. PDO- und SRDO-Mappings folgen.", "<strong>Moved to</strong> gives the new address of an object. PDO and SRDO mappings follow."),
            t("<strong>Ersetzte Werte</strong> übersetzt einzelne Werte, zum Beispiel <code>3=5</code> für eine umnummerierte Betriebsart.", "<strong>Replaced values</strong> translates single values, for example <code>3=5</code> for a mode with a new number.")), "<p>",
        t("Die Regeln liegen in <code>valve-2.0.migration.json</code> neben der neuen EDS und gelten für jede Konfiguration dieses Geräts.", "The rules are kept in <code>valve-2.0.migration.json</code> beside the new EDS and apply to every configuration of this device."), "</p>",
        f'<h2>{t("Mehrere Konfigurationen auf einmal", "Several configurations at once")}</h2>',
        b.shot("migrations", t("Drei Konfigurationen, zwei davon bereit", "Three configurations, two of them ready"), box=(0, 190, 1240, 140)),
        b.cap(t(f"{ui('Migrate_AddConfigurations')} öffnet die Liste. Die ausgewählte Zeile zeigt unten ihre Werte.", f"{ui('Migrate_AddConfigurations')} opens the list. The selected row shows its values below.")),
        b.bullets(
            t(f"{ui('Migrate_ShareDecisions')} beantwortet dieselbe Frage auch bei den anderen, aber nur, wo der Parameter dieselben Werte hat.", f"{ui('Migrate_ShareDecisions')} answers the same question for the others too, but only where the parameter has the same values."),
            t(f"{ui('Migrate_CreateBatch')} schreibt jede fertige Datei mit <code>-migrated</code> im Namen neben die alte. Vorhandene Dateien ersetzt das Programm nicht.", f"{ui('Migrate_CreateBatch')} writes each finished file beside the old one, with <code>-migrated</code> in its name. The application does not replace existing files.")),
        "<p>" + t("<strong>Bei SRDOs</strong> berechnet das Programm die Prüfsummen in <code>0x13FF</code> für die neue Datei. Geht das nicht, nennt es sie. Die Bestätigung in <code>0x13FE</code> galt den alten Parametern und wird nie übernommen.",
                  "<strong>With SRDOs</strong> the application calculates the signatures in <code>0x13FF</code> for the new file. It names those it cannot calculate. The confirmation in <code>0x13FE</code> was given for the old parameters and is never taken over.") + "</p>",
        b.note(t("<strong>XDC mit XDD, DCF mit EDS:</strong> Die Formate lassen sich hier nicht mischen. Eine Konfiguration ohne Node-ID lässt sich nicht migrieren, trage sie vorher ein. Prüfe die neue Konfiguration am Gerät, bevor du sie einsetzt. Die Migration vergleicht Dateien und weiß nicht, ob die Maschine damit richtig läuft.",
                 "<strong>XDC with XDD, DCF with EDS:</strong> The formats cannot be mixed here. A configuration without a node-ID cannot be migrated, so enter it first. Test the new configuration with the device before you use it. The migration compares files and cannot tell whether the machine runs properly with it.")))

    chapter("23",
        t("Nicht jedes Werkzeug liest jede EDS oder DCF gleich. Die Zielkompatibilität sammelt, was über den Import bekannt ist, und zeigt Stellen deiner Datei, die Ärger machen können.",
          "Not every tool reads every EDS or DCF in the same way. Target compatibility collects what is known about the import, and shows places in your file that may cause trouble."),
        b.two(b.shot("targets", t("Ansicht Zielsysteme", "View Target systems"), box=(405, 134, 515, 555), marks=[(1, "ImportTargetPicker", .6, 0), (2, "TargetFindingHeader", 1.02, .2), (3, "TargetMatrixButton", 1.14, .5), (4, "TargetAdvice", .27, -.09)]),
            b.legend(
                (t("Zielsystem.", "Target."), t("Vierzehn Importwege: Bibliotheken wie python-canopen und Programme wie CODESYS, TwinCAT oder TIA Portal.", "Fourteen import paths: libraries such as python-canopen, and programs such as CODESYS, TwinCAT or TIA Portal.")),
                (t("Hinweis.", "Finding."), t("Was in deiner Datei auffällt, mit dem nächsten Schritt. Die Schaltfläche mit der Adresse springt zum Objekt.", "What stands out in your file, with the next step. The button with the address goes to the object.")),
                (t("Matrix.", "Matrix."), t("Alle Zielsysteme nebeneinander, siehe nächste Seite.", "All targets side by side, see the next page.")),
                (t("Referenzen.", "References."), t("Testdateien mit ähnlichen Merkmalen und die Quellen dazu.", "Test files with similar features, and the sources.")), cls="one")
            + b.note(t("<strong>Keine Freigabe:</strong> Deine Datei selbst wurde nicht getestet. Kein Hinweis heißt nur, dass keine Regel angeschlagen hat. Probiere den Import im Zielsystem aus.",
                       "<strong>No approval:</strong> Your own file was not tested. No finding only means that no rule applied. Try the import in the target system.")), "92mm 1fr"),
        f'<h2>{t("So gehst du vor", "What to do")}</h2>',
        b.steps(
            t(f"<strong>Wechsle zur Ansicht {ui('View_Targets')}</strong> und wähle dein Zielsystem. Die Ansicht gibt es bei EDS und DCF.", f"<strong>Go to the view {ui('View_Targets')}</strong> and choose your target. EDS and DCF files have this view."),
            t("<strong>Geh die Hinweise durch.</strong> Typische Fälle sind ein BOM am Dateianfang, <code>CompactSubObj</code>, Modulabschnitte und Safety-Angaben.", "<strong>Go through the findings.</strong> Typical cases are a BOM at the start of the file, <code>CompactSubObj</code>, module sections and safety entries."),
            t("<strong>Ändere eine Kopie,</strong> wenn ein Zielsystem etwas nicht verträgt.", "<strong>Change a copy</strong> if a target cannot take something.")),
        "<p>", t("Das Programm startet kein fremdes Werkzeug und überträgt nichts. Die Hinweise sind mit EdsDcf Studio ausgeliefert und haben den Stand dieser Version.",
                 "The application starts no other tool and transmits nothing. The hints ship with EdsDcf Studio and are as recent as this version."), "</p>")

    b.page(f'<h2 style="margin-top:0">{t("Alle Zielsysteme auf einen Blick", "All targets at a glance")}</h2><p>',
        t(f"Die Schaltfläche {ui('TargetMatrix_Title')} stellt alle Zielsysteme nebeneinander. Eine Zelle steht für ein Zielsystem und ein Merkmal deiner Datei.",
          f"The button {ui('TargetMatrix_Title')} shows all targets side by side. A cell stands for one target and one feature of your file."), "</p><br>",
        b.shot("matrix", t("Kompatibilitätsmatrix eines Drehgebers", "Compatibility matrix of an encoder")),
        f'<h2>{t("Die Zeichen", "The marks")}</h2>',
        b.table(None,
            ("<strong>✓</strong>", t("Die geprüften Felder stimmen überein. Das gilt nur, wenn deine Datei Byte für Byte einer der Testdateien gleicht.", "The checked fields agree. This applies only if your file is byte for byte one of the test files.")),
            ("<strong>!</strong>", t("Ein Risiko oder eine nur teilweise geprüfte Stelle. Die Zahl sagt, wie viele Hinweise es gibt.", "A risk, or a place that was only partly checked. The number says how many findings there are.")),
            ("<strong>×</strong>", t("Ein Problem: ein Widerspruch in der Datei oder ein Import, der im Test gescheitert ist.", "A problem: a contradiction in the file, or an import that failed in the test.")),
            ("<strong>?</strong>, <strong>–</strong>", t("Unbekannt. Ein Punkt daneben heißt, dass es Quellen zum Nachlesen gibt.", "Unknown. A dot beside it means that there are sources to read.")),
            widths=("12%", "88%")), "<p>",
        t("Wähle eine Zelle, um unten die Hinweise und Quellen zu sehen. Die Adresse eines Hinweises führt zurück in das Dokument. Der Bericht dazu lässt sich als HTML, Markdown, PDF und JSON schreiben.",
          "Select a cell to see its findings and sources below. The address of a finding leads back to the document. The report can be written as HTML, Markdown, PDF and JSON."), "</p>",
        b.note(t("<strong>Die Matrix ist eine Momentaufnahme.</strong> Sie zeigt den Stand beim Öffnen. Schließe sie und öffne sie neu, wenn du die Datei geändert hast.",
                 "<strong>The matrix is a snapshot.</strong> It shows the state at the time you opened it. Close it and open it again after you changed the file.")))

    chapter("24",
        t("Für Kollegen ohne EdsDcf Studio, für die Dokumentation oder für ein Prüfprotokoll schreibst du Berichte in gängigen Formaten.",
          "For colleagues without EdsDcf Studio, for documentation or for a test record, you write reports in common formats."),
        "<p>", t(f"Was eine einzelne Datei betrifft, steht im Menü {ui('Menu_Export')} rechts über dem Dokument. ", f"Everything about a single file is in the menu {ui('Menu_Export')} at the right above the document. "), "</p>",
        b.table((t("Bericht", "Report"), t("Wo", "Where"), t("Formate", "Formats")),
            (t("<strong>Prüfbericht</strong> einer Datei", "<strong>Validation report</strong> of a file"), t(f"{ui('Menu_Export')} oder Zeile „Validierung“", f"{ui('Menu_Export')} or “Validation” line"), t("HTML, Markdown, PDF, SARIF, JSON", "HTML, Markdown, PDF, SARIF, JSON")),
            (t("<strong>Objektverzeichnis</strong>", "<strong>Object dictionary</strong>"), ui("Menu_Export"), "HTML, Markdown, PDF, CSV"),
            (t("<strong>PDO-Tabelle, Sicherheitsparameter, Umwandlung</strong>", "<strong>PDO table, safety parameters, conversion</strong>"), t(f"{ui('Menu_Export')} oder in der Ansicht", f"{ui('Menu_Export')} or in the view"), "HTML, Markdown, PDF"),
            (t("<strong>DBC-Datei</strong> für Bus-Analyser", "<strong>DBC file</strong> for bus analysers"), t(f"{ui('Menu_Export')}, PDO-Ansicht, Ordner", f"{ui('Menu_Export')}, PDO view, folder"), "DBC"),
            (t("<strong>Gerätebericht, Lieferantenprüfbericht</strong>", "<strong>Device report, supplier acceptance report</strong>"), ui("Menu_Export"), "HTML, Markdown, PDF"),
            (t("<strong>CAN-ID-Tabelle</strong>", "<strong>CAN-ID table</strong>"), t(f"{ui('Menu_Export')}, Ordnerprüfung", f"{ui('Menu_Export')}, folder validation"), "CSV, JSON, PDF"),
            (t("<strong>Gerätearchiv</strong>", "<strong>Device archive</strong>"), ui("Menu_Export"), "JSON"),
            (t("<strong>Ordnerbericht</strong>", "<strong>Folder report</strong>"), t(f"Bereich {ui('Rail_FolderShort')}", f"Area {ui('Rail_FolderShort')}"), "HTML, Markdown, PDF, SARIF, JSON"),
            (t("<strong>Vergleich, Migration</strong>", "<strong>Comparison, migration</strong>"), t(f"Bereiche {ui('Rail_Compare')} und {ui('Rail_Migrate')}", f"Areas {ui('Rail_Compare')} and {ui('Rail_Migrate')}"), "HTML, Markdown, PDF"),
            (t("<strong>Kompatibilitätsmatrix</strong>", "<strong>Compatibility matrix</strong>"), t("im Fenster der Matrix", "in the window of the matrix"), "HTML, Markdown, PDF, JSON"),
            widths=("34%", "31%", "35%")),
        f'<h2>{t("Welches Format wofür", "Which format for what")}</h2>',
        b.table(None,
            ("<strong>HTML</strong>", t("zum Lesen, Drucken und Verschicken; eine einzelne Datei ohne Verweise nach außen", "to read, print and send; a single file without external references")),
            ("<strong>Markdown</strong>", t("für Wikis, Merge Requests und Dokumentation in git", "for wikis, pull requests and documentation in git")),
            ("<strong>PDF</strong>", t("zum Drucken und Ablegen; durchsuchbar, mit dem Inhalt des Markdown-Berichts", "to print, pass on and archive; searchable, with the content of the Markdown report")),
            ("<strong>CSV</strong>", t("für Tabellenprogramme und eigene Auswertungen; UTF-8, mit Komma getrennt", "for spreadsheets and your own evaluation; UTF-8, separated by commas")),
            ("<strong>SARIF</strong>", t("für Code-Scanning, zum Beispiel in GitHub: Befunde erscheinen an der Zeile", "for code scanning, for example in GitHub: findings appear at their line")),
            ("<strong>JSON</strong>", t("für eigene Skripte, mit gleichbleibenden Feldnamen", "for your own scripts, with stable property names")),
            widths=("18%", "82%")),
        b.bullets(
            t("Ein Bericht enthält immer alle Befunde, auch die gerade ausgeblendeten.", "A report always contains all findings, including those that are hidden at the moment."),
            t("Nicht gespeicherte Änderungen sind enthalten: Der Bericht zeigt das Dokument, wie du es siehst.", "Unsaved changes are included: the report shows the document as you see it.")),
        b.note(t("<strong>Berichte sind immer auf Englisch,</strong> unabhängig von der Sprache des Programms. So bleiben sie vergleichbar und lassen sich maschinell auswerten.",
                 "<strong>Reports are always in English,</strong> whatever the language of the application. This keeps them comparable and easy to process.")))

    b.page(f'<h2 style="margin-top:0">{t("Eine Datei beurteilen: der Lieferantenprüfbericht", "Judging a file: the supplier acceptance report")}</h2><p>',
        t("Du bekommst eine Gerätedatei und sollst entscheiden, ob du sie annimmst. Der Lieferantenprüfbericht fasst alle Prüfungen zusammen und beginnt mit einem Ergebnis.",
          "You receive a device file and have to decide whether to accept it. The supplier acceptance report sums up all checks and starts with a result."), "</p><br>",
        b.two(b.shot("report-supplier", t("Anfang eines Lieferantenprüfberichts", "Start of a supplier acceptance report"), box=(0, 0, 1000, 880)),
            f'<h2 style="margin-top:0">{t("Wann etwas zu tun ist", "When there is work to do")}</h2>'
            + b.bullets(
                t("<strong>Nacharbeit:</strong> bei Fehlern, fehlenden Pflichtobjekten, abweichender Identität, überfüllten PDOs oder doppelt gesendeten CAN-IDs.", "<strong>Rework:</strong> for errors, missing mandatory objects, a differing identity, overfull PDOs or CAN-IDs sent twice."),
                t("<strong>Von Hand ansehen:</strong> bei Warnungen, abgeschalteten Regeln oder Prüfungen, die nicht möglich waren. Auch bei einem benutzten SRDO, dessen gespeicherte Prüfsumme abweicht, keine Zahl ist oder sich nicht vergleichen lässt.", "<strong>Manual review:</strong> for warnings, disabled rules or checks that were not possible. Also for an SRDO in use whose stored signature differs, is no number or cannot be compared.")), "104mm 1fr"),
        b.note(t("<strong>Beurteilt wird nur die Datei.</strong> Der Bericht bescheinigt weder ein Gerät noch seinen Betrieb am Bus noch funktionale Sicherheit.", "<strong>Only the file is judged.</strong> The report certifies neither a device, nor its operation on the bus, nor functional safety.")),
        f'<h2>{t("Gerätebericht und Gerätearchiv", "Device report and device archive")}</h2>',
        b.bullets(
            t("<strong>Der Gerätebericht</strong> beschreibt das Gerät ohne Urteil: Identität, PDOs, CAN-IDs, Formeln und Befunde. Er eignet sich als Anlage zur Dokumentation.", "<strong>The device report</strong> describes the device without a verdict: identity, PDOs, CAN-IDs, formulas and findings. It is a good attachment for your documentation."),
            t("<strong>Das Gerätearchiv</strong> enthält dieselben Angaben und alle Objekte als JSON für eigene Auswertungen. Es ersetzt die Gerätedatei nicht.", "<strong>The device archive</strong> holds the same data and all objects as JSON for your own evaluation. It does not replace the device file."),
            t("Beide Berichte und das Archiv nennen Hersteller, Produkt und Dateinamen. Sieh sie durch, bevor du sie weitergibst.", "Both reports and the archive name vendor, product and file. Read them before you pass them on.")))

    b.page(f'<h2 style="margin-top:0">{t("Der Prüfbericht", "The validation report")}</h2>',
        b.shot("report-validation", t("HTML-Prüfbericht", "HTML validation report")),
        b.cap(t("Neben den Befunden nennt der Bericht, welche Prüfungen gelaufen sind, die Programmversion und den Zeitpunkt.", "Besides the findings, the report names the checks that ran, the application version and the time.")),
        f'<h2>{t("Die PDO-Tabelle", "The PDO table")}</h2>',
        b.shot("report-pdos", t("HTML-Bericht der PDOs", "HTML report of the PDOs"), box=(0, 148, 1100, 290)),
        b.cap(t("Auf die Übersicht folgt je PDO eine Tabelle mit den gemappten Objekten.", "The overview is followed by a table of the mapped objects for every PDO.")),
        f'<h2>{t("Das Objektverzeichnis als Tabelle", "The object dictionary as a table")}</h2>',
        b.shot("report-dictionary", t("HTML-Bericht des Objektverzeichnisses", "HTML report of the object dictionary"), box=(0, 0, 1100, 400)),
        b.cap(t("Alle HTML-Berichte folgen dem hellen oder dunklen Design des Browsers und lassen sich drucken.", "All HTML reports follow the light or dark theme of the browser and can be printed.")))

    b.page(f'<h2 style="margin-top:0">{t("PDOs für einen Bus-Analyser: die DBC-Datei", "PDOs for a bus analyser: the DBC file")}</h2><p>',
        t("Ein Bus-Analyser zeigt in einer Aufzeichnung nur CAN-IDs und Bytes. Mit einer DBC-Datei nennt er stattdessen Namen und Werte. EdsDcf Studio schreibt sie aus der Gerätedatei.",
          "In a trace, a bus analyser only shows CAN-IDs and bytes. With a DBC file it shows names and values instead. EdsDcf Studio writes one from the device file."), "</p>",
        f'<h2>{t("Ein Gerät exportieren", "Export a device")}</h2>',
        b.two(b.steps(
                t(f"<strong>Wähle im Menü {ui('Menu_Export')} den Eintrag {ui('Export_Dbc')}.</strong> In der PDO-Ansicht heißt die Schaltfläche {ui('Palette_ExportDbc')}.", f"<strong>In the menu {ui('Menu_Export')}, choose {ui('Export_Dbc')}.</strong> In the PDO view the button is called {ui('Palette_ExportDbc')}."),
                t("<strong>Gib die Node-ID ein,</strong> wenn das Programm danach fragt. Eine EDS oder XDD hat keine, eine DCF oder XDC bringt ihre mit.", "<strong>Enter the node-ID</strong> if the application asks for it. An EDS or XDD has none; a DCF or XDC brings its own."),
                t("<strong>Wähle den Speicherort.</strong> Die Statusleiste sagt, wie viele PDOs in der Datei sind und wie viele fehlen.", "<strong>Choose where to save it.</strong> The status bar says how many PDOs are in the file and how many are left out.")),
            b.shot("dbc", t("Frage nach der Node-ID", "Question for the node-ID")), "1fr 72mm"),
        f'<h2>{t("Was in der Datei steht", "What the file contains")}</h2>',
        b.code('BO_ 389 Sample_Drive_5_TPDO1: 8 Sample_Drive_5\n SG_ Statusword_6041_00 : 0|16@1+ (1,0) [0|0] "" Vector__XXX\n SG_ Position_actual_value_6064_00 : 16|32@1- (1,0) [0|0] "" Vector__XXX'),
        b.bullets(
            t("<strong>Jedes benutzte PDO</strong> ist eine Nachricht. Ihr Name enthält Gerät, Node-ID und PDO.", "<strong>Every PDO in use</strong> is a message. Its name has the device, the node-ID and the PDO."),
            t("<strong>Jedes gemappte Objekt</strong> ist ein Signal mit Datentyp. Index und Subindex stehen am Ende des Namens. Faktor, Offset und Einheit kommen dazu, wenn die Datei sie nennt.", "<strong>Every mapped object</strong> is a signal with its data type. Index and sub-index end the name. Factor, offset and unit are added if the file states them."),
            t("<strong>Der Wertebereich</strong> in eckigen Klammern kommt aus <code>LowLimit</code> und <code>HighLimit</code>. <code>[0|0]</code> heißt: nicht angegeben. Nennt die Datei bei einer Ganzzahl nur eine Grenze, ist die andere das Ende des Datentyps.", "<strong>The value range</strong> in square brackets comes from <code>LowLimit</code> and <code>HighLimit</code>. <code>[0|0]</code> means: not stated. If the file states only one limit of an integer, the other one is the end of the data type."),
            t("<strong>Weggelassen</strong> sind abgeschaltete PDOs und solche ohne CAN-ID oder vollständiges Mapping. Der Kommentar in der Datei nennt sie mit dem Grund.", "<strong>Left out</strong> are PDOs that are switched off, or that have no CAN-ID or no complete mapping. The comment in the file names them with the reason."),
            t("<strong>Nicht enthalten</strong> sind SDO, EMCY, SRDO und Multiplex-PDOs.", "<strong>Not included</strong> are SDO, EMCY, SRDO and multiplexed PDOs.")),
        f'<h2>{t("Ein ganzes Netz exportieren", "Export a whole network")}</h2><p>',
        t(f"Prüfe den Ordner mit den DCF- und XDC-Dateien, siehe {b.ref('9')}, und klicke in der Karte {ui('Network_Title')} auf {ui('Palette_ExportNetworkDbc')}. Ein Telegramm steht nur einmal in der Datei, beim Sender. Die Empfänger sind bei den Signalen eingetragen. Bei mehreren Netzen entsteht je eine Datei.",
          f"Validate the folder with the DCF and XDC files, see {b.ref('9')}, and click {ui('Palette_ExportNetworkDbc')} in the card {ui('Network_Title')}. A frame is in the file only once, at its sender. The receivers are entered at the signals. With several networks there is one file for each."), "</p><p>",
        t("Haben zwei Geräte dieselbe Node-ID oder senden mit derselben CAN-ID, zählt das erste. Löse solche Konflikte deshalb vorher. Keine Datei entsteht, wenn sich eine DCF und eine XDC desselben Geräts widersprechen oder sich eine Datei seit der Prüfung in Node-ID, CAN-IDs oder Mapping geändert hat.",
          "If two devices have the same node-ID or send with the same CAN-ID, the first one counts. So solve such conflicts first. No file is written if a DCF and an XDC of one device contradict each other, or if a file has changed its node-ID, CAN-IDs or mapping since the validation."), "</p>",
        b.note(t("<strong>Nimm am besten die DCF der Maschine.</strong> In einer EDS sind oft PDOs abgeschaltet, die an der Maschine benutzt werden.",
                 "<strong>The DCF of the machine is the best source.</strong> An EDS often has PDOs switched off that the machine uses.")))

    b.page(f'<h2 style="margin-top:0">{t("Passt meine DBC-Datei noch?", "Does my DBC file still fit?")}</h2><p>',
        t("Viele Maschinen haben schon eine DBC-Datei. Ändert sich das Mapping eines Geräts, zeigt der Bus-Analyser damit falsche Werte, ohne dass es auffällt. Der Vergleich findet solche Stellen.",
          "Many machines already have a DBC file. If the mapping of a device changes, the bus analyser shows wrong values with it, and nobody notices. The comparison finds such places."), "</p><br>",
        b.shot("dbccompare", t("Vergleich der PDOs mit einer DBC-Datei", "Comparison of the PDOs with a DBC file"), box=(0, 0, 980, 345)),
        f'<h2>{t("So gehst du vor", "What to do")}</h2>',
        b.steps(
            t(f"<strong>Öffne die Datei des Geräts</strong> und wähle im Menü {ui('Menu_Reuse')} den Eintrag {ui('Palette_CompareDbc')}.", f"<strong>Open the file of the device</strong> and choose {ui('Palette_CompareDbc')} in the menu {ui('Menu_Reuse')}."),
            t("<strong>Wähle die DBC-Datei.</strong> Es kann auch die des ganzen Netzes sein. Bei einer EDS oder XDD fragt das Programm danach nach der Node-ID.", "<strong>Choose the DBC file.</strong> It can also be that of the whole network. For an EDS or XDD the application then asks for the node-ID."),
            t("<strong>Geh die Zeilen durch.</strong> Ein Klick auf eine Zeile schließt das Fenster und führt zum Objekt oder zum PDO.", "<strong>Go through the rows.</strong> A click on a row closes the window and takes you to the object or the PDO.")),
        f'<h2>{t("Unterschied oder Hinweis", "Difference or note")}</h2>',
        b.table((t("Art", "Kind"), t("Bedeutung", "Meaning"), t("Beispiele", "Examples")),
            (ui("DbcCompare_Difference")[1:-1], t("Die beiden Dateien lesen ein Telegramm verschieden.", "The two files read a frame in different ways."), t("Nachricht oder Signal fehlt; andere Länge, Bits, Byte-Reihenfolge, Einheit; anderer Datentyp oder Faktor", "message or signal missing; other length, bits, byte order, data type, factor or unit")),
            (ui("DbcCompare_Note")[1:-1], t("An den Werten ändert sich nichts.", "The values stay the same."), t("nur eine Seite nennt eine Skalierung, ein Objekt ist in mehrere Signale geteilt, anderer Wertebereich oder andere Zykluszeit", "only one side states a scaling, an object is divided into several signals, another value range or cycle time")),
            widths=("16%", "34%", "50%")),
        b.bullets(
            t("<strong>Namen zählen nicht.</strong> Nachrichten gehören über die CAN-ID zusammen, Signale über ihre Bits.", "<strong>Names do not count.</strong> Messages belong together by their CAN-ID, signals by their bits."),
            t("<strong>Nachrichten anderer Geräte</strong> werden nur gezählt. Signale, die sich nicht lesen lassen, meldet das Fenster.", "<strong>Messages of other devices</strong> are only counted. The window reports signals it cannot read."),
            t("<strong>Nicht verglichen</strong> werden Wertetabellen, Empfänger und erweitertes Multiplexing.", "<strong>Not compared</strong> are value tables, receivers and extended multiplexing.")),
        b.note(t("<strong>Die DBC-Datei wird nur gelesen.</strong> Willst du sie ersetzen, exportiere eine neue, wie auf der vorigen Seite beschrieben.",
                 "<strong>The DBC file is only read.</strong> To replace it, export a new one, as described on the previous page.")))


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
            (t("Wert bearbeiten, mehrere umbenennen", "Edit value, rename several"), k("F2"), m("F2")),
            (t("Eingabe übernehmen, verwerfen", "Apply input, cancel input"), f"{k('Enter')}, {k('Esc')}", f"{m('↩')}, {m('esc')}"),
            (t("Objekt oder PDO-Eintrag entfernen", "Remove object or PDO entry"), k("Del"), m("⌘ ⌫")+t(", im PDO ", ", in a PDO ")+m("⌫")),
            (t("Objekte und Funktionen suchen", "Search objects and functions"), k("Ctrl", "K"), m("⌘ K")),
            (t("Objektliste filtern", "Filter the object list"), k("Ctrl", "F"), m("⌘ F")),
            (t("Suchen und Ersetzen", "Find and replace"), k("Ctrl", "H"), m("⌥ ⌘ F")),
            (t("Nächster, vorheriger Befund", "Next, previous finding"), f"{k('F8')}, {k('Shift', 'F8')}", f"{m('F8')}, {m('⇧ F8')}"),
            (t("Dokumente, Ordner, Vergleich, Migration", "Documents, folder, compare, migration"), f"{k('Ctrl', '1')}, {k('2')}, {k('3')}, {k('4')}", f"{m('⌘ 1')}, {m('2')}, {m('3')}, {m('4')}"),
            (t("Unterschied nach links, rechts übernehmen", "Take a difference over to the left, right"), f"{k('Alt', '←')}, {k('Alt', '→')}", f"{m('⌥ ←')}, {m('⌥ →')}"),
            (t("Vergrößern, verkleinern, Originalgröße", "Zoom in, zoom out, actual size"), f"{k('Ctrl', '+')}, {k('Ctrl', '−')}, {k('Ctrl', '0')}", f"{m('⌘ +')}, {m('⌘ −')}, {m('⌘ 0')}"),
            (t("Alle Zeilen auswählen", "Select all rows"), k("Ctrl", "A"), m("⌘ A")),
            (t("Mehrere Zeilen auswählen", "Select several rows"), f"{k('Shift')} {t('oder', 'or')} {k('Ctrl')} + {t('Klick', 'click')}", f"{m('⇧')} {t('oder', 'or')} {m('⌘')} + {t('Klick', 'click')}"),
            (t("Objekte kopieren, einfügen", "Copy objects, paste objects"), f"{k('Ctrl', 'C')}, {k('Ctrl', 'V')}", f"{m('⌘ C')}, {m('⌘ V')}"),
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
        b.two(b.shot("about", t("Info-Fenster", "About panel"), box=(817, 41, 412, 532)),
            "<p>" + t("Das <strong>i</strong> ganz rechts in der Befehlsleiste öffnet die Info. Dort findest du:", "The <strong>i</strong> at the far right of the command bar opens the About panel. There you find:") + "</p>"
            + b.bullets(
                t(f"<strong>Version und System.</strong> {ui('About_Copy')} legt alles in die Zwischenablage.", f"<strong>Version and system.</strong> {ui('About_Copy')} puts it all on the clipboard."),
                t(f"<strong>Handbuch.</strong> Öffnet dieses PDF, wie {k('F1')}. Es liegt dem Programm bei und braucht kein Netz.", f"<strong>Manual.</strong> Opens this PDF, like {k('F1')}. It comes with the application and needs no network."),
                t(f"<strong>Neue Versionen.</strong> {ui('Action_OpenReleases')} steht im Menü {ui('Menu_Help')} und in der Suche, nicht in den Fassungen aus einem Store.", f"<strong>New versions.</strong> {ui('Action_OpenReleases')} is in the menu {ui('Menu_Help')} and in the search, but not in the versions from a store."),
                t(f"<strong>{ui('About_ReportIssue')[1:-1]}.</strong> Führt zur Fehlerliste des Projekts auf GitHub.", f"<strong>{ui('About_ReportIssue')[1:-1]}.</strong> Leads to the project’s issue tracker on GitHub."))
            + f'<h2>{t("Nach einem Absturz", "After a crash")}</h2><p>'
            + t(f"Stürzt das Programm ab, schreibt es <code>crash-report.txt</code> in den Ordner der Einstellungen. Beim nächsten Start weist die Statusleiste darauf hin, und in der Info erscheint eine Karte mit {ui('About_CrashCopy')} und {ui('About_CrashDelete')}.", f"If the application crashes, it writes <code>crash-report.txt</code> to the settings folder. At the next start the status bar mentions it, and the About panel shows a card with {ui('About_CrashCopy')} and {ui('About_CrashDelete')}.") + "</p><p>"
            + t("Der Bericht bleibt auf deinem Rechner. Du entscheidest, ob du ihn einer Meldung beilegst.", "The report stays on your computer. You decide whether to attach it to an issue.") + "</p>", "82mm 1fr"),
        f'<h2>{t("Häufige Fragen", "Frequent questions")}</h2>',
        b.table(None,
            (t("Ein Wert hat keinen Stift.", "A value has no pencil."), t(f"Das Format kann die Änderung nicht verlustfrei aufnehmen, siehe {b.ref('12')}.", f"The format cannot take the change without loss, see {b.ref('12')}.")),
            (t("Ein Objekt lässt sich nicht ziehen.", "An object cannot be dragged."), t("Entweder ist „PDO-Mapping“ nicht angehakt, oder in keinem PDO dieser Richtung ist genug Platz.", "Either “PDO mapping” is not ticked, or no PDO of that direction has enough room.")),
            (t("Nach dem Öffnen fehlen Objekte.", "Objects are missing after opening."), t("Prüfe, ob über der Liste noch ein Text oder ein Filter gesetzt ist.", "Check whether a text or a filter is still set above the list.")),
            (t("Eine Funktion ist nicht zu finden.", "A function is nowhere to be found."), t(f"Suche sie mit {k('Ctrl', 'K')}. Ist sie grau, steht der Grund daneben.", f"Search for it with {k('Ctrl', 'K')}. If it is grey, the reason is beside it.")),
            (t("Auf dem Mac fehlt die EDS zu einer DCF.", "On a Mac, the EDS of a DCF is missing."), t(f"Die Fassung aus dem Mac App Store braucht dafür Zugriff auf den Ordner, siehe {b.ref('2')}.", f"The version from the Mac App Store needs access to the folder for this, see {b.ref('2')}.")),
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
        ("COB-ID", t("Kennung einer Nachricht; bei PDOs mit zusätzlichen Bits, etwa zum Abschalten.", "Identifier of a message in the network; for PDOs with additional bits, for example to switch them off.")),
        ("DBC", t("CAN-Datenbank, mit der Bus-Analyser Telegramme lesbar anzeigen.", "CAN database, with which bus analysers show frames in readable form.")),
        ("DCF", t("Device Configuration File: ein Gerät mit den Werten für einen bestimmten Knoten.", "Device Configuration File: a device with the values for one particular node.")),
        ("Domain", t("Objekt für einen größeren Datenblock, zum Beispiel eine Firmware-Datei.", "Object for a larger block of data, for example a firmware file.")),
        ("EDS", t("Electronic Data Sheet: Beschreibung eines Gerätetyps.", "Electronic Data Sheet: the description of a device type.")),
        (t("Ereignis-Timer", "Event timer"), t("Spätestens nach dieser Zeit wird ein TPDO erneut gesendet.", "After this time at the latest, a TPDO is sent again.")),
        (t("Geräteprofil", "Device profile"), t("Festlegung für eine Geräteart, zum Beispiel CiA 402 für Antriebe.", "Specification for a kind of device, for example CiA 402 for drives.")),
        ("Heartbeat", t("Regelmäßiges Lebenszeichen eines Geräts, Abstand in <code>0x1017</code>.", "Sign of life a device sends regularly. Object <code>0x1017</code> sets the interval.")),
        (t("Index, Subindex", "Index, sub-index"), t("Adresse eines Objekts und seiner Teile, geschrieben wie <code>0x1018:01</code>.", "Address of an object and its parts, written like <code>0x1018:01</code>.")),
        ("LSS", t("Layer Setting Services: Node-ID und Bitrate über das Netz einstellen.", "Layer Setting Services: set node-ID and bit rate over the network.")),
        (t("Mapping-Parameter", "Mapping parameter"), t("Objekt, das festlegt, was ein PDO überträgt, zum Beispiel <code>0x1600</code> für RPDO 1.", "Object that defines what a PDO carries, for example <code>0x1600</code> for RPDO 1.")),
        ("Node-ID", t("Nummer eines Geräts im Netz, 1 bis 127.", "Number of a device in the network, 1 to 127.")),
        (t("Objektverzeichnis", "Object dictionary"), t("Alle Daten, die ein CANopen-Gerät nach außen anbietet.", "All data that a CANopen device offers.")),
        ("PDO", t("Process Data Object: überträgt Prozessdaten schnell und ohne Rückfrage. RPDO empfängt, TPDO sendet das Gerät.", "Process Data Object: carries process data quickly and without confirmation. The device receives an RPDO and sends a TPDO.")),
        ("Record", t("Objekt mit Subobjekten verschiedener Datentypen.", "Object with sub-objects of different data types.")),
        ("SDO", t("Service Data Object: liest und schreibt einzelne Objekte, meist zur Konfiguration.", "Service Data Object: reads and writes single objects, mostly for configuration.")),
        (t("Prüfsumme (SRDO)", "Signature (SRDO)"), t("Zahl in <code>0x13FF</code>, an der ein Gerät erkennt, ob die Parameter eines SRDOs unverändert sind.", "Number in <code>0x13FF</code> by which a device sees whether the parameters of an SRDO are unchanged.")),
        ("SRDO", t("Safety-Related Data Object: überträgt Daten doppelt, normal und invertiert (CANopen Safety, EN 50325-5).", "Safety-Related Data Object: carries data twice, plain and inverted (CANopen Safety, EN 50325-5).")),
        (t("Sperrzeit", "Inhibit time"), t("Mindestabstand zwischen zwei Sendungen desselben PDOs.", "Shortest time between two transmissions of the same PDO.")),
        ("SYNC", t("Taktnachricht, nach der sich synchrone PDOs richten.", "Clock message that synchronous PDOs follow.")),
        (t("Übertragungsart", "Transmission type"), t("Legt fest, wann ein PDO gesendet wird: mit SYNC, bei einem Ereignis oder auf Anforderung.", "Defines when a PDO is sent: with SYNC, on an event or on request.")),
        ("Vendor-ID", t("Herstellernummer, vergeben von CAN in Automation. Sie steht in <code>0x1018:01</code>.", "Vendor number, assigned by CAN in Automation. It is in <code>0x1018:01</code>.")),
        ("XDD, XDC", t("Die XML-Gegenstücke zu EDS und DCF nach CiA 311.", "The XML counterparts of EDS and DCF according to CiA 311.")),
    ]
    terms.sort(key=lambda r: r[0].lower().replace("ü", "u").replace("ä", "a"))
    chapter("D", t("Die wichtigsten Begriffe, kurz erklärt.", "The most important terms in brief."),
        b.table(None, *((f"<strong>{a}</strong>", d) for a, d in terms), widths=("26%", "74%"), cls="gloss"))
