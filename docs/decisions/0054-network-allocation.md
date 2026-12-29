# ADR 0054 — Keep the full network allocation with the folder scan

After **Validate folder**, open **CAN-ID allocation**. The table shows
each configured node and the actual object behind each assignment.
Select a network or frame format, or search for a file, identifier or
service. Choose a row to open the corresponding dictionary entry.

Keep communication rows from the same read as validation. The table
uses the folder's DCF/XDC conversion pairing. When the two files of a pair
assign identifiers differently, nobody can tell which one the machine has:
the assignments in question are listed for each file as unresolved, or as a
conflict when another device sends on the identifier, and the table names the
files and counts as incomplete. The two versions never conflict with each other. Active transmitters only
compete on the same network and frame format. A disabled device entry
or listener remains visible. Counters show distinct occupied identifiers
in each displayed range. Duplicate node IDs remain a separate folder check.

CSV, JSON and PDF include all rows, even while filtering. JSON stores the
network number as a decimal string to preserve unsigned 64-bit values.
Exports use paths relative to the selected folder. Rerun the scan after edits.
