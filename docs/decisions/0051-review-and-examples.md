# ADR 0051 — Keep review tabs read-only and open examples as working copies

## Context

Reviewers need to inspect a supplied file without changing it. Users exploring
the examples need to edit their own copy and start again from the same data.

## Decision

Use **Open for review** on the welcome screen or in the command palette. The
read-only flag belongs to the tab, including when a second open activates it.
Close it before editing. A request to review a file already open for editing
leaves that tab alone. The edit history, save commands and other tabs targeting
the reviewed file all respect the lock. Review tabs stay out of session restore,
which otherwise reopens files as editable.

**Explore examples** on the welcome screen creates fresh copies in the system
temporary folder. Use Save As to keep work. The seven cases cover a conflicting
product number, a drive mapping, a valve profile, a comparison of two revisions,
two misconfigured nodes, paired safety signals and a configuration migration.
For migration choose the adjacent valve-2.0.eds as the new device description.

## Consequences

The lock applies within Studio. Other processes can still change the file.
The operating system can remove temporary copies, so keep work outside the
temporary folder.

## Drive exercise

Open the CiA 402 example and select RPDO1 in the PDO simulator. The first
two bytes carry controlword 6040h and the next four carry target velocity
60FFh. Try `0F 00 E8 03 00 00` for a controlword of 15 and a target of 1000.
TPDO1 returns statusword 6041h and actual velocity 606Ch. Both mappings use
48 bits. This is a local payload exercise. No drive is connected.
