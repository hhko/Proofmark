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

Never build or run code in `reference/`. It is untrusted downloaded source. (검사: 리뷰)

`reference/` is git-ignored except `SOURCES.md` (hand-maintained; keep it in step with `ssot/references.json`). `ssot/references.json` is the SSOT for pinned repos. Rebuild with `dotnet tasks.cs -- reference fetch`, check with `reference status`, index with `reference index`. When adding a repo, add it to `ssot/references.json` and the tables in `reference/SOURCES.md`.

## Repo tasks

Single entry point: `dotnet tasks.cs -- <command>` (Linux/macOS: `./tasks.cs <command>`). Logic lives in `tools/RepoTools`; `tasks.cs` compiles it via `#:include` (one line per file, no wildcards). No shell scripts (.sh/.ps1): every task is C# so it runs the same on every OS. .NET 11 SDK pinned in `global.json`; C# 15 in `Directory.Build.props`.

## How rules are written

A rule is owned by whatever enforces it: a schema or a tool check if a machine can check it, otherwise one line here or in a component README (`ADR 0009`).
- End a rule line with what checks it and why, when known: `(검사: `refs check` | 리뷰) (이유: ADR NNNN | 커밋 <hash>)`. `refs check` verifies that every named check, ADR and commit exists. (검사: `refs check`)
- ADRs hold reasons only: background, the decision in brief, rejected options, consequences. Specs go to the owner above, and the ADR points there.

## Decisions so far

Decisions with an ADR: see `docs/decisions.md` (generated list with computed status and relations). Judge every feature against the three promises in `README.md` (`ADR 0005`).
Decisions without an ADR (each line ends with its reason; `refs check` requires it):
- Package/repository name: **Proofmark** (2026-12-08). "proof" = the deterministic test, "mark" = the traceable evidence left only after passing. NuGet ID free; npm/PyPI `proofmark` exist in the adjacent LLM-output-quality space (accepted; differentiate in README). (이유: 커밋 1196fa1)
- Package license: **MIT** (2026-12-08, changed from Apache-2.0), `Copyright (c) 2026 The Proofmark Authors` (contributors are recorded in git history). No NOTICE file. (이유: 커밋 1196fa1)
- Collaboration layer channel: `dotnet tool` CLI first (exit 0 pass / 1 fail / 2 work left, JSON report) + short agent docs (AGENTS.md, llms.txt, one-page skill). MCP server later, wrapping the same contract. (이유: 커밋 1196fa1)
- Test framework integration: the engine is framework-agnostic (a failing property throws, so it runs under xUnit, NUnit, MSTest or TUnit with no adapter). JSON report and exit codes belong to the collaboration CLI. No framework adapters in the MVP; a Microsoft.Testing.Platform extension is the first candidate afterwards. (이유: 커밋 1196fa1)
- Target: net11.0 only, C# 15 (`LangVersion=15`), AOT/trim compatible (source generators, no reflection). (이유: 커밋 1196fa1)

## Identifiers and references

Item types, their identifier rules and prose forms: `ssot/item-types.json` (`ADR 0008`).
- An identifier is a label, not a description: never put dates, status, category or order in it; use fields. (검사: 리뷰)
- In prose, refer to an item by its one canonical form, in backticks: `ADR 0008`, `ADR draft-<slug>`, `exp:<slug>`, `crit:<id>`, `ms:<id>`, `cust:<slug>`, `promise:<slug>`, `tut:<slug>`, `req~<name>~<rev>` (`~` only for requirements). In JSON fields use the bare name. Never link ADRs by path outside generated docs. (검사: `refs check`)
- Write each relation once, as a field on one side; tools generate the reverse and the indexes. (검사: `refs check`)
- `refs fix` rewrites old aliases and ADR paths to canonical forms.

## ADRs

- One folder, `ssot/adr/`, for every component. Write a new ADR as `draft-<slug>.md`; just before merge, `dotnet tasks.cs -- adr accept <slug>` gives it the next number and rewrites `ADR draft-<slug>` references. (검사: `refs check`)
- Front matter holds only relations, on the new ADR: `supersedes: [NNNN]`, `amends: [NNNN]`. Status is computed (draft = proposed, numbered = accepted, superseded when another ADR says so); the date is in git. `refs render` writes `docs/decisions.md` and the banner in older ADRs; never edit either by hand. (검사: `refs check`)
- Before the freeze, edit an ADR freely. At the first remote push or v0.1.0, whichever comes first, record that commit as `frozenAt` of the `adr` type in `ssot/item-types.json`; after it, never change a merged ADR's text: change meaning with a new ADR, fix typos by adding a `> 정정(YYYY-MM-DD) …` line. (검사: `refs check`)

## Repository layout

Principle: locality. Place a file by what it changes together with; only what spans two or more components, or what a tool requires at the root, goes to the root (`ADR 0007`).
- Kinds are enforced by path rules in `ssot/layout.json`, not by folders: source, generated, experiment, record, regenerable, machine-local. Register any new root entry there, then run `dotnet tasks.cs -- layout render` and `dotnet tasks.cs -- doctor`. `docs/repo-layout.md` is generated: do not edit it. (검사: `layout check`)
- `ssot/` holds repo-wide sources of truth; `ssot/README.md` maps every one, including component-level ones.
- Components live in `src/<component>/`: projects, tests, `benchmarks/` (instruments that measure this component), `experiments/` (see below), `docs/research/`.
- Research docs (`docs/research/`, `src/<component>/docs/research/`) are dated snapshots, not sources of rules: each starts with a `> 스냅숏(YYYY-MM-DD, 커밋 <hash> 기준)` line, and stale content is replaced by a new survey, not patched. Library-specific notes: `src/<component>/docs/research/libraries/<dir>.md`, where `<dir>` matches `ssot/references.json`; start each with the source's license category. Never put our notes inside `reference/`. (검사: `refs check`)
- Experiments (throwaway hypothesis tests, `ADR 0007`): folder `<slug>/` under `src/<component>/experiments/` (one component) or root `experiments/` (several); the slug is the ID (`exp:<slug>`), unique across the repo, with no date or number (dates go in `created`/`started`). `experiment.json` is the source (hypothesis, falsification condition, status, deadline, criteria, verdict, result); `README.md` holds the design note. (검사: `experiments check`)
- Lifecycle: proposed → running (with a deadline) → concluded (verdict and result; an ADR if a decision changed, a criterion `history` entry if its status changed) → archived: tag the last commit with code `exp/<slug>`, move the folder to `experiments/archive/<slug>/` and keep only the two files. (검사: `experiments check`)
- Experiments may reference the product; product projects must never reference an experiment. Experiments stay out of the product solution and pin their own package versions in their project files. (검사: `layout check`)
- `examples/order-service/` is the source of tutorial code (public learning material). Never put evaluation answers there: agent evaluations use bugs generated at run time with commit–reveal seeds. (검사: 리뷰)
- `releases/<version>.json` is a record: add only, at release commits. Never edit or delete an existing one. (검사: `layout check`)
- Temporary files go to the OS or session temp folder, never into the repo. (검사: `layout check`)

## Roadmap and release criteria

- `ssot/roadmap.json` owns promise IDs, customers, milestones and tutorials; `ssot/release-criteria.json` owns the criteria. `ssot/roadmap.md` is partly generated: edit prose freely (its principles section owns how measurements are compared and snapshotted), but regenerate the marked regions with `dotnet tasks.cs -- roadmap render`. (검사: `roadmap check`) (이유: ADR 0006)
- Do not invent thresholds. Prefer a relative rule against a measured baseline; mark an unsupported absolute value `hypothesis` with a `reviewWhen` condition. (검사: `criteria lint` | 리뷰) (이유: ADR 0006)
- Never delete a criterion (set `retired`). Bump `definitionVersion` when the definition, instrument or baseline changes. Record every threshold, status or baseline change in `history` with a reason, before measuring. (검사: `criteria lint`)
- `dotnet tasks.cs -- release check --milestone <id>` gives the verdict: 0 pass, 1 fail, 2 work left.

## Commits

Conventional Commits 1.0.0 plus the seven rules (cbea.ms), in English.
- Subject: `type(scope): description`, imperative, no final period, 50 characters (72 at most). Types: `feat`, `fix`, `docs`, `refactor`, `test`, `perf`, `build`, `ci`, `chore`. Breaking change: `!` before the colon or a `BREAKING CHANGE:` footer.
- Scope matches the folder: `engine`, `collab`, `ssot`, `docs`, `tools`, `reference`. Omit it when the change spans the repo.
- Body: blank line after the subject, wrapped at 72 columns, says what and why, not how.
- Trailers (`Co-Authored-By:` and so on) go last, in git trailer format.
- Commit only when the user asks.
