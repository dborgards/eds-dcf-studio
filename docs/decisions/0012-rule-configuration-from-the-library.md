# ADR 0012 — The rule configuration comes from the library; the application adds no reader

| | |
| --- | --- |
| Status | Accepted |
| Date | 2026-12-21 |
| Quality goals | Q2 Correctness, Q5 Maintainability |

## Context

`edsdcf-check`, the command-line validator of EdsDcfNet, reads a per-project `edsdcf-check.json`:
severities per rule (`none` turns a rule off), `exclude` globs and `overrides` for globs. The
application should judge a file the way a CI run does. Until EdsDcfNet 1.20 the reader, the glob
matching and the lookup of the file lived in the tool, so the application would have needed a
second implementation, which would drift from the tool's. The library now exposes
`CanOpenValidationConfiguration` (`FindFile`, `LoadFile`, `IsExcluded`, `GetSeverityOverrides`,
`Apply`).

## Decision

1. **No JSON, no globs in the application.** Core only calls `CanOpenValidationConfiguration`.
   `IProjectRulesLoader` (find and load) is the one seam to the file system, so tests can count
   reads and inject failures; `LibraryProjectRulesLoader` is the real one.
2. **One resolver, one value.** `ProjectRulesResolver` finds the nearest configuration for a file
   and returns `ProjectRules`: *none*, *applied* (path, the rule changes and the exclusion for this
   file) or *invalid* (path and the library's message, verbatim). It never throws for a missing,
   unreadable or invalid file.
3. **Same path for tab and folder.** `DocumentChecker.Check` takes the resolved `ProjectRules` and
   hands it to the raw-text validation as `SourceValidationOptions.Rules`; `DeviceDocumentService`
   applies it with `Apply(path, options)`. The source pane validates with the options the check ran
   with, so panel and gutter agree.
4. **Read again each time.** A tab reads the configuration at every validation. A folder run uses
   one caching resolver: each configuration file is read once and the lookup is made once per
   folder, however many files there are; the next run reads again.
5. **Failure is visible, never silent.** An invalid configuration means the file is checked
   without it, and the panel, the folder page and every report name the file and the message.
6. **Exclusion.** A folder run does not open an excluded file; it is a state of its own
   (*Excluded*), counted separately, neither error nor unreadable. A document the user opens is
   always checked; the panel says that the configuration excludes it.
7. **Honest scope.** Severity overrides reach only the findings with a rule code of the raw-text
   pass (EDS and DCF). Model findings and XDD/XDC are not affected, and neither the texts nor the
   documentation say otherwise.

## Alternatives considered

| Option | Why not |
| --- | --- |
| Parse the JSON in the application | A second reader and glob matcher that can disagree with the tool's. |
| Read the file once at start, watch it for changes | State that can be stale; "Validate" is an explicit act the user understands. |
| Pass the configuration to `IDeviceDocumentService.ValidateSource` as a parameter | Every implementation and test double changes; the options record already carries what the text validation needs. |
| Skip excluded files silently | The folder summary would disagree with the number of files on disk; the user must see that the file was left out. |

## Consequences

**Good**

- The application and CI agree by construction; a change in the format arrives with the library.
- The file system access is testable and Core stays free of UI concerns.

**Bad**

- The application depends on EdsDcfNet 1.20 or later.
- A rule the library's overrides cannot reach (model findings) cannot be configured here either;
  that is the library's boundary.
