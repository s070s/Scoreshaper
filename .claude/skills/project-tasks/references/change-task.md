# Change a task, adopt a project

`T` is the command of SKILL.md.

- Change a task: `T edit <id> [--title …] [--objective …] [--order N] [--depends-on a,b | --no-depends-on] [--files path=purpose] [--criteria text] [--verify <method>] [--requirements "FR-001=text"] [--nfr "NFR-001|category|target|method=text"] [--guidance text] [--out-of-scope text] [--command "command # purpose"]`; never the status. A list option replaces the whole list: repeat it for every entry that stays, `--requirements` for the FR or BR list it names (the command prints the old and new number, `criteria 3 -> 1`). New criteria clear the stored results; without `--verify` they keep the method all the old ones share, else `source_inspection`.
- A project still in a handoffs folder: `T adopt <handoffs project folder>` copies it in (source untouched; it names what it did not copy), then `T check`.
