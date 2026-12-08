# Project rules

Rules for every coding agent in this repo. `CLAUDE.md` imports this file; edit here, not there.

## Reference code & licenses

`reference/` holds third-party PBT libraries for study. They are pinned in `reference/SOURCES.md` (commit + license).
The folder a repo sits in is its license category, and each repo root has `_LICENSE_POLICY.md`:

- `reference/permissive/` (MIT, Apache-2.0, BSD): code may be ported. Keep the upstream copyright notice, add the library to our THIRD-PARTY-NOTICES, and put a comment at the ported code naming the source path and commit.
  Code ported from an Apache-2.0 source (CsCheck, fsharp-hedgehog) stays under Apache-2.0 inside our MIT package: keep its Apache header, mark the file as changed, and copy the upstream NOTICE text, if any, into THIRD-PARTY-NOTICES.
- `reference/copyleft/` (MPL-2.0, EPL, GPL-3.0): **ideas only**. Never copy, translate or closely paraphrase code, comments or docs from here into our package. Write a design note in your own words first, then implement from the note.
  An LLM's prior knowledge of such code cannot be switched off, so code that solves the same problem as a copyleft source gets a similarity check before it merges: a separate agent, which writes no code, compares it with that source (structure, identifiers, comments, constants, order) and records the result next to the code.
- `reference/no-license/`: cite only; copy nothing.

The codebase-memory-mcp project names follow the folder (`...-reference-copyleft-<repo>`). Before using any search result from the index, check which category it came from.

Never build or run code in `reference/`. It is untrusted downloaded source.

`reference/` is git-ignored except `SOURCES.md` (hand-maintained; keep it in step with `ssot/references.json`). `ssot/references.json` is the SSOT for pinned repos. Rebuild with `dotnet tasks.cs -- reference fetch`, check with `reference status`, index with `reference index`. When adding a repo, add it to `ssot/references.json` and the tables in `reference/SOURCES.md`.

## Repo tasks

Single entry point: `dotnet tasks.cs -- <command>` (Linux/macOS: `./tasks.cs <command>`). Logic lives in `tools/RepoTools`; `tasks.cs` compiles it via `#:include` (one line per file, no wildcards). No shell scripts (.sh/.ps1): every task is C# so it runs the same on every OS. .NET 11 SDK pinned in `global.json`; C# 15 in `Directory.Build.props`.

## Decisions so far

Decisions with an ADR: see `docs/decisions.md` (generated from ADR front matter; current decisions by topic). Judge every feature against the three promises in `README.md` (`ADR 0005`).
Decisions without an ADR:
- Package/repository name: **Proofmark** (2026-12-08). "proof" = the deterministic test, "mark" = the traceable evidence left only after passing. NuGet ID free; npm/PyPI `proofmark` exist in the adjacent LLM-output-quality space (accepted; differentiate in README).
- Package license: **MIT** (2026-12-08, changed from Apache-2.0), `Copyright (c) 2026 The Proofmark Authors` (contributors are recorded in git history). No NOTICE file.
- Collaboration layer channel: `dotnet tool` CLI first (exit 0 pass / 1 fail / 2 work left, JSON report) + short agent docs (AGENTS.md, llms.txt, one-page skill). MCP server later, wrapping the same contract.
- Test framework integration: the engine is framework-agnostic (a failing property throws, so it runs under xUnit, NUnit, MSTest or TUnit with no adapter). JSON report and exit codes belong to the collaboration CLI. No framework adapters in the MVP; a Microsoft.Testing.Platform extension is the first candidate afterwards.
- Target: net11.0 only, C# 15 (`LangVersion=15`), AOT/trim compatible (source generators, no reflection).

## Identifiers and references

Rules in `ADR 0008`; item types in `ssot/item-types.json`.
- An identifier is a label, not a description: never put dates, status or category in it; use fields.
- In prose, refer to an item by its one canonical form, in backticks: `ADR 0008`, `exp:<slug>`, `crit:<id>`, `ms:<id>`, `cust:<slug>`, `promise:<slug>`, `tut:<slug>`, `req~<name>~<rev>` (`~` only for requirements). In JSON fields use the bare name. Never link ADRs by path outside generated docs.
- Write each relation once, as a field on one side (e.g. `superseded-by` on the old ADR); tools generate the reverse and the indexes.
- ADR numbers are taken just before merge. After merge, change an ADR's meaning only with a new ADR (`superseded-by` / `amended-by` on the old one).
- `dotnet tasks.cs -- refs check` (in doctor) checks references; `refs fix` rewrites old aliases and ADR paths; `refs render` writes `docs/decisions.md`.

## Repository layout

Principle: locality. Place a file by what it changes together with; only what spans two or more components, or what a tool requires at the root, goes to the root (`ADR 0007`).
- Kinds are enforced by path rules in `ssot/layout.json`, not by folders: source, generated, experiment, record, regenerable, machine-local. Register any new root entry there, then run `dotnet tasks.cs -- layout render` and `dotnet tasks.cs -- doctor`. `docs/repo-layout.md` is generated: do not edit it.
- `ssot/` holds repo-wide sources of truth; `ssot/README.md` maps every one, including component-level ones.
- Components live in `src/<component>/`: projects, tests, `benchmarks/` (instruments that measure this component), `experiments/` (see below), `ssot/adr/`, `docs/research/`. Research docs (`docs/research/`, `src/<component>/docs/research/`) are dated snapshots, not sources of rules: each starts with a `> 스냅숏(YYYY-MM-DD, 커밋 <hash> 기준)` line (`refs check`), and stale content is replaced by a new survey, not patched. Library-specific notes: `src/<component>/docs/research/libraries/<dir>.md`, where `<dir>` matches `ssot/references.json`; start each with the source's license category. Never put our notes inside `reference/`.
- Experiments (throwaway hypothesis tests, `ADR 0007`, `ADR 0008`): folder `<slug>/` under `src/<component>/experiments/` (one component) or root `experiments/` (several); the slug is the ID (`exp:<slug>`), unique across the repo, with no date or number (dates go in `created`/`started`). `experiment.json` is the source (hypothesis, falsification condition, status, deadline, criteria, verdict, result); `README.md` holds the design note. Conclude with a verdict and, if a decision changed, an ADR; archive by tagging `exp/<slug>`, moving the folder to `experiments/archive/<slug>/` and keeping only the two files. Product projects must never reference an experiment. `dotnet tasks.cs -- experiments check` enforces these rules; `layout check` enforces the product-to-experiment ban.
- `examples/order-service/` is the source of tutorial code (public learning material). Never put evaluation answers there: agent evaluations use bugs generated at run time with commit–reveal seeds.
- `releases/<version>.json` is a record: add only, at release commits. Never edit or delete an existing one.
- Temporary files go to the OS or session temp folder, never into the repo.

## Roadmap and release criteria

- `ssot/roadmap.json` owns customers and milestones; `ssot/release-criteria.json` owns the criteria. `ssot/roadmap.md` is partly generated: edit prose freely, but regenerate the marked regions with `dotnet tasks.cs -- roadmap render`.
- Do not invent thresholds. Prefer a relative rule against a measured baseline; mark an unsupported absolute value `hypothesis` with a `reviewWhen` condition.
- Never delete a criterion (set `retired`). Bump `definitionVersion` when the definition, instrument or baseline changes. Record every threshold, status or baseline change in `history` with a reason, before measuring. `criteria lint` enforces this.
- `dotnet tasks.cs -- release check --milestone <id>` gives the verdict: 0 pass, 1 fail, 2 work left.

## Commits

Conventional Commits 1.0.0 plus the seven rules (cbea.ms), in English.
- Subject: `type(scope): description`, imperative, no final period, 50 characters (72 at most). Types: `feat`, `fix`, `docs`, `refactor`, `test`, `perf`, `build`, `ci`, `chore`. Breaking change: `!` before the colon or a `BREAKING CHANGE:` footer.
- Scope matches the folder: `engine`, `collab`, `ssot`, `docs`, `tools`, `reference`. Omit it when the change spans the repo.
- Body: blank line after the subject, wrapped at 72 columns, says what and why, not how.
- Trailers (`Co-Authored-By:` and so on) go last, in git trailer format.
- Commit only when the user asks.
