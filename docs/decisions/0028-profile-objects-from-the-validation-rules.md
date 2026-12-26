# ADR 0028 — What a profile requires comes from the validation rules, names from the templates

| | |
| --- | --- |
| Status | Accepted |
| Date | 2026-12-22 |
| Quality goals | Q1 Usability, Q2 Correctness |
| See also | [ADR 0003](0003-edsdcfnet-as-domain-model.md), [ADR 0015](0015-lossless-save-through-updatestring.md), [ADR 0027](0027-object-groups-are-eds-files.md) |

## Context

While editing, the user wants to see which objects the device profile requires, which it allows and
which are missing. The findings name missing objects one by one, but not what is optional or already
there. A list of our own would sooner or later contradict the validation.

## Decision

1. The list comes from EdsDcfNet's `CanOpenDeviceProfiles`, which runs the rules of the profile
   validation. An object the list calls missing is one the validation reports.
2. It is read from the text a save would write, as the validation is, so changes count at once.
3. The library gives indexes, not names. A present object has the name it has in the file. A missing
   one has the name from a template of the application: of the same profile, or for communication
   objects of any. Without a template it has no name.
4. An object a template has is inserted from it, as an object group is (ADR 0027); several are one
   step of the history. For any other object the add form opens with the index filled in.
5. The view takes the place of the overview, like the source text and the PDOs. Only one of the three
   shows. Optional objects are collapsed, because a profile can allow several hundred.

## Consequences

- XDD and XDC files were not evaluated at first; see the addendum.
- The library knows CiA 401, 402, 404, 406 and 408. For other profiles the view names these.
- The view buttons above the tree are icons at the default width; three captions have no room there.

## Addendum (2026-12-25): XDD and XDC

The profile rules of EdsDcfNet read EDS and DCF text only. For the profile findings and for this view an
XDD is written as an EDS and an XDC as a DCF, in memory, and the rules read that (`ProfileCheck`). There
is no second set of rules, so the formats cannot contradict each other; a test compares the findings
and objects of a broken device of every profile template in both forms.

- A profile finding of an XDD or XDC names its object and the line of that object in the file
  (`SourceMap.LineOf`). The rules read an EDS or DCF written in memory; the merge then looks the
  path up in the XML text. The base rules and the reader diagnostics still run on EDS and DCF only.
- The severities of the project configuration apply, by the path of the XDD or XDC.
- What an EDS cannot hold, a name with a line break for instance, keeps the rules from reading the
  file. The chip, the view and the report then say that the profile was not checked.
