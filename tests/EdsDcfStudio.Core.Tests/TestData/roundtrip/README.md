# Round-trip corpus

Small, valid device descriptions that differ in **one property each**: line endings, byte-order
mark, encoding, comments, unknown content, formatting. The editor (milestone M3) must save an
unchanged file without changing a byte; these files are what that is checked against.

## They are binary

`.gitattributes` marks everything here except this README as `-text -diff`, so Git stores the
bytes as they are. **Never "fix" a file in an editor**: do not let it normalise line endings,
add or remove a byte-order mark, re-save as UTF-8 or trim trailing whitespace. A changed byte
is a test failure (`RoundTripCorpusTests`, integrity), which is the point.

## Files

| File | Property |
| --- | --- |
| `lf.eds`, `crlf.eds` | Unix and Windows line endings |
| `mixed-endings.eds` | CRLF in every other section, LF in the rest |
| `cr-only.eds` | classic Mac line endings (bare CR) |
| `utf8-no-bom.eds`, `utf8-bom.eds` | UTF-8 with non-ASCII text ("Größe"), without and with a byte-order mark |
| `latin1.eds` | the same text as ISO-8859-1 bytes (not valid UTF-8); the studio reads them as Windows-1252, which gives the same characters |
| `utf16le-bom.eds` | UTF-16 little endian with byte-order mark |
| `comments.eds` | `;` comments before sections, between keys, indented, at the end |
| `unknown-section.eds` | vendor sections and unknown keys in known sections |
| `formatting.eds` | spaces around `=`, blank lines, lower-case hex, mixed-case names, odd section order, trailing whitespace, no final newline |
| `lf.dcf`, `crlf.dcf`, `comments.dcf` | the same for a configuration (`ParameterValue`, `[DeviceComissioning]`) |
| `lf.xdd`, `crlf.xdd` | XML line endings |
| `utf8-bom.xdd`, `latin1.xdd` | XML with a byte-order mark; XML declared as `iso-8859-1` |
| `comments.xdd` | XML comments, tab indentation, single-quoted attribute, attribute order as written |
| `crlf.xdc` | a configuration in XML |

## Adding a file

1. Create it with a script kept outside the repository, so that the bytes are exact.
2. Add it to `RoundTripCorpus.All` in `tests/EdsDcfStudio.Core.Tests/Documents/` with its
   properties; the integrity test fails until the declaration matches the bytes.
3. Add its row to the table of differences in `RoundTripCorpusTests` (what writing it back with
   the library changes today).
4. Check with `git add` and `git ls-files --eol <file>` that the index holds the bytes you made
   (`i/crlf`, `i/mixed`, `-text`), then add it to the table above.
