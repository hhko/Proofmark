@AGENTS.md

# Claude Code only

## Code index (codebase-memory-mcp)

Machine-local and not versioned (`.mcp.json` is git-ignored). Setup on Windows: install the v0.12.1 release binary, set user env `CBM_CACHE_DIR=C:/cbm/cache` and `CBM_RUNTIME_DIR=C:/cbm/rt` (owner-only ACL dirs directly under `C:\`), register with `claude mcp add --scope project`, then index each `reference/<category>/<repo>`.
