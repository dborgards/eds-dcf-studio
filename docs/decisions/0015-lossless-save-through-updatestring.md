# ADR 0015 — Opened EDS and DCF files are saved through the library's `UpdateString`

| | |
| --- | --- |
| Status | Accepted |
| Date | 2026-12-21 |
| Quality goals | Q2 Correctness |
| See also | [ADR 0003](0003-edsdcfnet-as-domain-model.md), [round-trip corpus](../../tests/EdsDcfStudio.Core.Tests/TestData/roundtrip/README.md) |

## Context

The writers of EdsDcfNet render a model from scratch: comments, key order, hex spelling, vendor
sections, line endings and the byte-order mark are lost. That is fine for a new device and wrong
for a file somebody else wrote. Until now the studio therefore saved only documents it had created.
EdsDcfNet 1.20.0 adds `CanOpenFile.Eds.UpdateString` and `Dcf.UpdateString` (and `Cpj`): they take
the original text and the model, compute what the model changes semantically, and apply only that
to the original lines. An unchanged model returns the original string; if the result would not
carry the model, they throw. They work on text only. XDD and XDC had no such function
(dborgards/eds-dcf-net#763) when this was decided; EdsDcfNet 1.21 adds one, used since the addendum
of 2026-12-22 below.

## Decision

1. **Opened EDS and DCF are saved with `UpdateString`**, on the text the document was read from.
   The rewriting writer is never used as a fallback: when `UpdateString` throws, the save fails with
   `DeviceDocumentError.Unwritable`, because a silent rewrite would destroy the formatting.
2. **The studio owns encoding and byte-order mark.** `SourceTextDecoder` returns the text with a
   `SourceEncoding` (the encoding that decoded the file, and whether a mark was present), stored on
   `DeviceDocument`. A save encodes with that, so UTF-8, Latin-1 and UTF-16 files come back in their
   own encoding. A character the encoding cannot represent fails with
   `DeviceDocumentError.UnencodableText` and writes nothing; converting a file to UTF-8 is a later,
   explicit UI decision.
3. **Safe replace.** The bytes go to a temporary file in the target's folder, then `File.Replace`
   makes it the target and keeps the previous content as `<name>.bak` (an older `.bak` is
   overwritten); the temporary file is removed on failure. If the target already holds the same
   bytes, nothing is touched and no backup is made. New documents use the same replace, so saving
   over an existing file leaves a backup too.
4. **`SaveAsync` stays one method.** An opened document is saved to its own path; another path is
   an `InvalidOperationException` (Save As is not offered yet; see the addendum of 2026-12-21).
5. **Opened XDD and XDC are read-only** until they are saved through an update in place as well
   (#763). *Replaced by the addendum on XDD and XDC below.*
6. **New EDS files** are written with CRLF and UTF-8 without a byte-order mark on every platform;
   a new XDD stays as the library writes it.
7. Saving does not stamp the modification date or revision; an unchanged save must be byte-identical.
   Maintaining them is a later step of the editor.

## Alternatives considered

| Option | Why not |
| --- | --- |
| Rewrite with `WriteToString` and repair line endings and encoding | Cannot restore comments, order or spelling. |
| Fall back to the rewriting writer when `UpdateString` throws | Silent loss of formatting is the failure the editor must not have. |
| Write in place without a temporary file | A crash leaves a half-written file. |

## Consequences

- The round-trip corpus now tests behaviour: every EDS and DCF in it saves unchanged byte for byte,
  and a one-value change alters one line.
- The application needs the original text for every opened document, as it already keeps it.
- Some encodings, such as ISO-2022-JP, have several byte sequences for one text. When the text did not change, the bytes of
  the file are written again and not the text encoded anew. After a change the whole text is encoded.
- Replacing a file creates a new file: Unix permission bits are copied over; ownership and ACLs
  are not preserved. A symbolic link is followed: the file it points to is replaced, the link stays.
- Files changed on disk by another program since they were opened are overwritten (the `.bak`
  keeps what was there); detecting that is future work. *Replaced by the last addendum.*

## Addendum 2026-12-21 — Save As

Point 4 no longer refuses another path. An opened EDS or DCF may be saved to another file **of the
same format**, by the same mechanics as saving in place (`UpdateString` on the text that was read,
the remembered encoding, safe replace); the original is not touched. Another format is
`DeviceDocumentError.UnsupportedFormat`; converting is a later step. The model is not changed, so
`[FileInfo]` keeps its `FileName` for now. Opened XDD and XDC stay read-only.

## Addendum 2026-12-21 — What a save maintains in `[FileInfo]`

This replaces point 7 and the last sentence of the Save As addendum. A save of an opened EDS or DCF
first makes the text from the model as it is. When that is the text that was read and the target is
the document's own file, nothing is stamped and nothing changes: an unchanged file stays
byte-identical, and a save must not be the only reason a file differs. Otherwise the model gets
`ModificationDate` and `ModificationTime` of now, a Save As to another path also the target's
`FileName`, and the text is made again. A save that fails or is cancelled puts the three values
back. `ModifiedBy`, `FileVersion` and `FileRevision` are never set by a save: which person changed
a file and whether that makes a new version is for whoever maintains it to say, and they are
editable. (A new device still starts with the tool's name in `ModifiedBy`.)

`UpdateString` adds what the file lacks: missing keys go to the end of `[FileInfo]`, and a file
without that section gets a whole one appended at its end, with the other keys of the section as
the model holds them.

## Addendum, 2026-12-21: Windows-1252, and new XDD files

An EDS or DCF names no encoding. One that has no byte-order mark and is not valid UTF-8 is now
read as Windows-1252 instead of ISO-8859-1. The two differ only in 0x80 to 0x9F, where ISO-8859-1
has control characters that no description contains and Windows-1252 has the euro sign,
typographic quotes and dashes; the tools that write such files are Windows tools. Every byte still
decodes and encodes back to itself (also the five Windows-1252 leaves undefined), so the round
trip of decision 2 holds, and a character outside the code page is refused as before.
`SourceEncoding.IsAssumed` records that the encoding was a guess, and the file card shows the
encoding with that remark. XML files are read with the encoding they declare, as before.

Decision 6 is extended: a new XDD is written like a new EDS, with CRLF and UTF-8 without a
byte-order mark on every platform (`CanOpenWriteOptions.NewLine` and `Encoding` apply to XDD too).

## Addendum, 2026-12-21: "Save As" over a file that is open

A "Save As", or a first save, onto a file that another tab shows is refused while that tab has
unsaved changes or typed text that is not applied; nothing is asked and nothing is written. A tab
without them cannot be edited while the file is written and closes when it is, or is released when
the save fails. A request to open the target meanwhile waits for the save, so a file never has two
tabs. Whether two paths are one file is decided by the file they lead to (symbolic links, relative
segments, case where the file system ignores it), not by their spelling.

## Addendum, 2026-12-22: XDD and XDC are saved in place

This replaces point 5. With EdsDcfNet 1.21 an opened XDD or XDC is edited and saved like an EDS or
DCF: `CanOpenFile.Xdd.UpdateString` and `Xdc.UpdateString` on the text that was read, the
remembered encoding, temporary file and `.bak`, Save As within the format. A save that writes a
change sets `fileModificationDate` and `fileModificationTime` (as `xs:date` and `xs:time`), a Save As
also `fileName`.

**Encoding.** An XML file names its encoding: a byte-order mark, else UTF-16 when the bytes begin
like it, else the XML declaration, else UTF-8. The text is written back in that encoding, so it
keeps matching the declaration. Bytes that are not valid in the encoding are refused at opening.

**What is checked.** `UpdateString` compares what the library's writer writes. A value the writer
ignores, or takes from another part of the file, is left out without an error. So after every
update the studio reads the new text and compares it with the model, property by property
(`XmlSaveCheck`); a difference fails the save with `DeviceDocumentError.Unwritable`, as a refusal of
the library does. A new document in XML can keep a model that says more than XML can hold; what
differs right after that first save is remembered and not taken for a lost change. A new EDS whose
first save is an XDD is converted instead when it would lose something
([ADR 0022](0022-conversion-reports-its-losses.md)).

**What is offered.** `EditRules` says by format what a save writes. Compared with EDS and DCF, an
XDD or XDC does not offer:

| Not offered | Why |
| --- | --- |
| `OrderCode`, `RevisionNumber` (offered since the addendum of 2026-12-31) | `UpdateString` leaves the change of a file that was read as XML out without an error |
| `FileRevision`, `Description`, `LastEDS` | CiA 311 has no place for them |
| `LSS_SerialNumber` | not written |
| access types `rwr` and `rww`; the access type of an entry that has one | the writer writes `rw`, so a change to `rw` would be lost |
| `UploadFile`, `DownloadFile` | not written |
| `Denotation` in an XDD | written in an XDC only |
| taking over sections in a comparison | sections are INI text |

`ObjFlags`, and the access type, default, limits and PDO mapping of every object type, are written
in XML, so the restrictions of ADR 0016 for DOMAIN, ARRAY and RECORD do not apply. A change that
cannot be foreseen (removing a default value that comes from the `ApplicationProcess`, for
example) is caught by the check above. The source pane shows XML text without line findings, as
before.

## Addendum, 2026-12-22: a file that somebody else changed is not overwritten

In 1.1.0 a save replaced whatever the file held. A change made by another program since the file was
opened went to the `.bak`, and the older `.bak` was lost. A save to the document's own file now fails
with `DeviceDocumentError.ChangedOnDisk` when the file is no longer the one that was read or last saved.

- **By content.** `DeviceDocument` keeps the SHA-256 of the file's bytes. A time stamp can stay the same
  over a change (coarse file systems, tools that restore it) and change without one (synchronisation).
- **Right before the replacement**, after the new content is in the temporary file. Between that check
  and the replacement a moment remains that no portable file API closes; a write that falls into it
  still survives as the `.bak`.
- **Also for an unchanged document**, which "Save As" onto its own file reaches: it would take the other
  change back. "Own file" is decided by the file a path leads to, not by its spelling.
- **Nothing is touched**: the file, the backup, the model and its undo history stay as they are. The
  window says so in a dialog, because a status line is easily missed, and offers "Save As…" with another
  name. It offers no "overwrite": both versions exist afterwards, and the comparison (ADR 0023) shows
  what differs.
- **No conflict**: a file that already holds the bytes to write, and a file that was deleted, which is
  written again. Overwriting *another* file with "Save As" stays what the user confirmed in the file
  dialog, with a backup.

## Addendum, 2026-12-31: order code and revision number in XDD and XDC

`UpdateString` of EdsDcfNet writes both by now, so `EditRules` offers them, in the device card and, for
the revision number, in the reconciliation of the identity
([ADR 0053](0053-identity-sync.md)).

- **Where they are.** `OrderCode` is the first `orderNumber` of the file, `RevisionNumber` its one
  `version` of the type `FW`. Further order numbers and the versions of type `SW` and `HW` stay. An
  element that is missing is added.
- **Not offered:** a revision number where the firmware version is a text (`V1.04`) or is there more than
  once. The library reads no number then, and a number would replace what the manufacturer wrote.
- **Both places of the model.** The library keeps the elements in lists beside the two properties, and
  its writer takes the lists: a conversion, or the XDC made from an XDD, would still say the old value.
  `EditRules.ChangeOrderCode` and `ChangeRevisionNumber` change both; nothing else sets the properties of
  an XML document.
