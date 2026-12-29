# ADR 0045 — The configurations of a folder are compared as devices of one network

| | |
| --- | --- |
| Status | Accepted |
| Date | 2026-12-25 |
| Quality goals | Q2 Correctness, Q1 Usability |
| See also | [ADR 0010](0010-shared-validation-path-and-folder-summary.md), [ADR 0034](0034-node-id-formulas-for-every-node.md) |

## Context

Two devices on one bus must not have the same node-ID, and no two of them may send with the same CAN-ID.
Each file can be right by itself and the network still not work, for instance with `$NODEID+0x1C0` of node 65
and `$NODEID+0x200` of node 1. A nodelist project (CiA 306-3) would say which devices belong together, but
many machines have just a folder with their DCF files.

## Decision

1. The folder validation does the comparison. It reads all files of a folder already.
2. A network is the DCF and XDC files with a node-ID in **the validated folder and its subfolders at any depth,
   with the same `NetNumber`**. No number counts as a number of its own. A DCF and an XDC with the same file name,
   node-ID, node name and network number are one device, wherever they lie: one was converted to the other.
3. There are two conflicts:
   - **the same node-ID**;
   - **the same CAN-ID, sent by devices with different node-IDs**. Those with the same node-ID share most of
     their CAN-IDs, and the first conflict says what is wrong. Any number of devices may receive a frame.
4. The CAN-IDs are those of SYNC, TIME, EMCY, SDO and PDO, read as in ADR 0034, and of the SRDOs a device sends.
   The configured value counts before the default, `$NODEID` is the node-ID of the file, and what is switched
   off takes no part. A CAN-ID that needs more bits than its frame has is left to the check of the file.
5. A conflict is **no finding of a file**. It stands above the table and in a part of its own in the four reports,
   and it changes neither the totals nor the state of a file. So a row still says what a tab says (ADR 0010).

## Alternatives considered

| Alternative | Why not |
| --- | --- |
| Each subfolder is a network of its own | Many projects have a subfolder for each device; nothing would be compared there. |
| Ask the user which files belong together | A question before every run; the folder answers it in most cases. |
| Wait for nodelist projects | They need an editor and a file many machines do not have. They can use the same comparison later. |

## Consequences

- The user chooses the network by choosing the folder. A folder above several machines or variants of one
  reports conflicts between them, unless their network numbers differ.
- Two files where only one states a network number are not compared.
- A conflict can have very many files. The view names the first 20 and counts the rest; the reports name all.

## Studio 1.4.0

A third conflict covers different explicit bit rates in kbit/s. A missing, invalid or zero
rate contributes no evidence. The report lists each known rate against the relevant file.

Both Studio and the checker use EdsDcfNet 1.24.0 `ConfiguredNetworkNode.From` for
node IDs, network numbers, bit rates and active producers. An assumed node ID
does not identify a device. Empty communication values do not reserve CAN-ID zero.

With the matching checker, run
`edsdcf-check network --json docs/examples/network` from the repository root.
Expect one bitRate conflict and one canId conflict at 0x185, exit 1. Open that folder
in Validate folder and compare the network card. Change node 7 to 250 kbit/s and its
EMCY to 0x87 to clear both conflicts. Set its node-ID to 5 to reproduce a duplicate.
Export either DCF as XDC with the same stem to exercise conversion deduplication.
Shared receive IDs do not count as competing producers (see FolderNetworkTests).
The CLI takes explicit inputs. Omit files excluded by Studio project rules when comparing.

## Addendum, 2026-12-29: a DCF and an XDC that contradict each other

The files taken for one device (decision 2) were compared by name, node-ID and node name only, so a DCF with
250 kbit/s hid an XDC with 500 kbit/s. Now a file counts as converted only when it states the same bit rate,
where both state one, sends and receives with the same CAN-IDs in the same parameters, and its PDOs carry the same objects at
the same cycle, read as the same kind of number (unsigned, signed, REAL) with the same unit and prefix of the device
profile. What the parameter of an XDC says about scaling is not compared, since a DCF cannot say it; a DBC file has
it only when the XDC is the file that counts. When only one of them states a bit rate, that one is
compared with the other devices. Otherwise a fourth conflict names both files and what each of them says and
the other does not. They still count as one device: the second file does not prove a duplicate node-ID,
and nobody can tell which of the two the machine has. `edsdcf-check network` does not report this.
