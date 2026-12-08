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

`reference/` is git-ignored except `SOURCES.md` (to be generated). `ssot/references.json` is the SSOT for pinned repos. Rebuild with `dotnet tasks.cs -- reference fetch`, check with `reference status`, index with `reference index`. When adding a repo, add it to `ssot/references.json` and the tables in `reference/SOURCES.md`.

## Repo tasks

Single entry point: `dotnet tasks.cs -- <command>` (Linux/macOS: `./tasks.cs <command>`). Logic lives in `tools/RepoTools`; `tasks.cs` compiles it via `#:include` (one line per file, no wildcards). No shell scripts (.sh/.ps1): every task is C# so it runs the same on every OS. .NET 11 SDK pinned in `global.json`; C# 15 in `Directory.Build.props`.

## Decisions so far

- Mission and vision: `README.md` owns the text; rationale in `ssot/adr/0005`. Judge every feature against the three promises there.
- Package/repository name: **Proofmark** (2026-12-08). "proof" = the deterministic test, "mark" = the traceable evidence left only after passing. NuGet ID free; npm/PyPI `proofmark` exist in the adjacent LLM-output-quality space (accepted; differentiate in README).
- Package license: **MIT** (2026-12-08, changed from Apache-2.0), `Copyright (c) 2026 The Proofmark Authors` (contributors are recorded in git history). No NOTICE file.
- Own engine + separate collaboration layer: `ssot/adr/0001`. The package never calls an LLM: `ssot/adr/0002`.
- Engine shrinking: choice-sequence IR, independent implementation (not legal clean-room: the LLM may have seen the code; similarity-checked instead): `src/engine/ssot/adr/0003`.
- Collaboration layer channel: `dotnet tool` CLI first (exit 0 pass / 1 fail / 2 work left, JSON report) + short agent docs (AGENTS.md, llms.txt, one-page skill). MCP server later, wrapping the same contract.
- Roadmap, quantitative criteria and records: `ssot/adr/0006`. Folder principle and experiments: `ssot/adr/0007`.
- Requirement format: `*.req.md`, one EARS sentence each, IDs `req~<name>~<rev>`, content-hash lock, `[Covers]` + analyzer: `ssot/adr/0004`.
- Test framework integration: the engine is framework-agnostic (a failing property throws, so it runs under xUnit, NUnit, MSTest or TUnit with no adapter). JSON report and exit codes belong to the collaboration CLI. No framework adapters in the MVP; a Microsoft.Testing.Platform extension is the first candidate afterwards.
- Target: net11.0 only, C# 15 (`LangVersion=15`), AOT/trim compatible (source generators, no reflection).

## Repository layout

Principle: locality. Place a file by what it changes together with; only what spans two or more components, or what a tool requires at the root, goes to the root (`ssot/adr/0007`).
- Kinds are enforced by path rules in `ssot/layout.json`, not by folders: source, generated, experiment, record, regenerable, machine-local. Register any new root entry there, then run `dotnet tasks.cs -- layout render` and `dotnet tasks.cs -- doctor`. `docs/repo-layout.md` is generated: do not edit it.
- `ssot/` holds repo-wide sources of truth; `ssot/README.md` maps every one, including component-level ones.
- Components live in `src/<component>/`: projects, tests, `benchmarks/` (instruments that measure this component), `experiments/` (see below), `ssot/adr/`, `docs/research/`. Library-specific notes: `src/<component>/docs/research/libraries/<dir>.md`, where `<dir>` matches `ssot/references.json`; start each with the source's license category. Never put our notes inside `reference/`.
- Experiments (throwaway hypothesis tests, `ssot/adr/0007`): `exp-NNNN` in folder `NNNN-slug/` under `src/<component>/experiments/` (one component) or root `experiments/` (several). Numbers are one sequence across the repo. `experiment.json` is the source (hypothesis, falsification condition, status, deadline, criteria, verdict, result); `README.md` holds the design note. Conclude with a verdict and, if a decision changed, an ADR; archive by tagging `exp/NNNN` and keeping only the two files. Product projects must never reference an experiment. `dotnet tasks.cs -- experiments check` enforces this.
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
