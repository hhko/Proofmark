# Reference sources (pinned)

Snapshot date: 2026-12-08. Layout: `permissive/<dir>`, `copyleft/<dir>`, `no-license/<dir>` by license category (see ../AGENTS.md). Shallow clones (`--depth 1`). To reproduce exactly:
`git clone <url> <dir> && git -C <dir> checkout <commit>`

| Dir | Repository | Commit | Commit date |
|---|---|---|---|
| CsCheck | https://github.com/AnthonyLloyd/CsCheck | e52092858dffbaf705dcd75cb5fd843d72fa0477 | 2026-12-08T00:41:18+00:00 |
| ephyra | https://github.com/datadog-labs/ephyra | d39a4cfd46596fa921cd5526084b44ca78187368 | 2026-12-08T09:31:19+11:00 |
| fscheck | https://github.com/fscheck/fscheck | 1ef52cfc65d5c318f5ee4da467df9087ad03e34c | 2026-10-21T22:33:59+01:00 |
| hypothesis | https://github.com/hypothesisworks/hypothesis | 46ae1a2f1120ee3da33953e6a55c119bf274a366 | 2026-12-07T22:23:05+00:00 |
| pbt-frameworks | https://github.com/jmid/pbt-frameworks | c8760c2c656f121dfe7146329d2b2730f923d0ac | 2026-09-08T00:09:15+02:00 |
| shrinking-challenge | https://github.com/jlink/shrinking-challenge | 54c577b0ab68e3f83da4175af412745b5964bb10 | 2026-09-03T13:07:38Z |
| quickcheck | https://github.com/nick8325/quickcheck | 3d8fe8686024760006ca1ca656cbdd82cd71f11e | 2026-09-16T13:10:55+02:00 |
| rapid | https://github.com/flyingmutant/rapid | 6706a6fd83736ba24aaf55ef2621fdf00c2c27e8 | 2026-09-04T11:44:59+03:00 |
| fsharp-hedgehog | https://github.com/hedgehogqa/fsharp-hedgehog | 21f554f68465c67de8d1cacf3eb66ade3f847b7c | 2026-10-18T11:45:55+02:00 |
| haskell-hedgehog | https://github.com/hedgehogqa/haskell-hedgehog | 7845181d887d2f082ea537b6992d37f243314c46 | 2026-10-15T11:14:10+02:00 |
| fast-check | https://github.com/dubzzz/fast-check | 469f5bfd7d12302eb43864ee918d3e201b07c1e5 | 2026-12-07T23:43:51+01:00 |
| proptest | https://github.com/proptest-rs/proptest | 70cf37d46b7d83393b6ed94c611f8c52209f585d | 2026-10-10T11:12:58-07:00 |
| proper | https://github.com/proper-testing/proper | 9b0da8778206b0f264c942fabca45d0f9bda2e7b | 2026-10-27T22:57:49+01:00 |
| scalacheck | https://github.com/typelevel/scalacheck | 32d482ce5359bafe02dc535df9a153c54e2e4767 | 2026-12-07T11:33:05-05:00 |
| test.check | https://github.com/clojure/test.check | 5ba3a25b60cf66ff531db8f44d89145abfacfa5c | 2025-12-30T13:39:56-06:00 |
| rapidcheck | https://github.com/emil-e/rapidcheck | 2c3c4365aca21ef4e612768fdc95b1ce8b39a651 | 2026-10-05T15:44:11+02:00 |
| qcheck | https://github.com/c-cube/qcheck | 77ef95f60e4c15c867e4c4fd2305fc3edfc67462 | 2026-08-30T22:29:22+02:00 |
| chaos_theory | https://github.com/flyingmutant/chaos_theory | 08a96e102b0efdb1768077de18d447acba81711a | 2026-09-07T12:42:24+03:00 |
| smallcheck | https://github.com/Bodigrim/smallcheck | 433ada587bf4ff898031aaa5530c0b7aaab10e3a | 2026-08-01T13:32:39+01:00 |

## Licenses (checked at the pinned commits)

| Dir | License | Evidence | Porting/derivation obligations (C# package) |
|---|---|---|---|
| CsCheck | Apache-2.0 | `LICENSE`, csproj `PackageLicenseExpression` | Permissive. Keep copyright + LICENSE, copy upstream NOTICE text (if any) into THIRD-PARTY-NOTICES, mark modified files. Patent grant included. |
| ephyra | MIT (Copyright 2026 Datadog) | `LICENSE`, workspace `Cargo.toml` | Permissive. Keep copyright notice. `case-studies/` vendors 3rd-party code (Apache/MIT etc.) — see `LICENSE-3rdparty.csv`; do not copy from there. |
| fscheck | BSD-3-Clause (Kurt Schelfthout) | `License.txt`, fsproj | Permissive. Keep copyright notice; no endorsement using author names. |
| hypothesis | MPL-2.0 (file-level copyleft) | `LICENSE.txt`; `vendor/pretty.py` has its own license | Copying/translating code makes that file MPL-2.0 (source must stay available). Ideas/algorithms are free to reimplement. |
| rapid | MPL-2.0 | `LICENSE` | Same as Hypothesis. |
| quickcheck | BSD-3-Clause | `LICENSE` | Permissive. |
| fsharp-hedgehog | Apache-2.0 | `LICENSE` | Permissive (as CsCheck). .NET integrated shrinking — directly portable. |
| haskell-hedgehog | BSD-3-Clause | `hedgehog/LICENSE`, cabal | Permissive. |
| fast-check | MIT | `LICENSE` | Permissive. |
| proptest | MIT OR Apache-2.0 | `LICENSE-MIT`, `LICENSE-APACHE` | Permissive (choose either). |
| proper | **GPL-3.0** (strong copyleft) | `COPYING` | Copying code would force whole package to GPL. **Ideas only; do not copy code.** |
| scalacheck | BSD-3-Clause | `LICENSE` | Permissive. |
| test.check | EPL-1.0 (weak copyleft) | `LICENSE` | Copied/modified code must stay EPL source-available. Reimplement ideas only. |
| rapidcheck | BSD-2-Clause | `LICENSE.md` | Permissive. |
| qcheck | BSD-2-Clause | `LICENSE` | Permissive. |
| chaos_theory | MPL-2.0 | `LICENSE` | As Hypothesis/rapid. |
| smallcheck | BSD-3-Clause | `LICENSE` | Permissive. |
| pbt-frameworks | **None** (no LICENSE file) | — | All rights reserved by default. Cite as a reference only; do not copy content. |
| shrinking-challenge | **None** (no LICENSE file) | — | All rights reserved by default. Cite only; `exp:choice-sequence-shrink` restates the tasks in its own words. |

Notes:
- jqwik (jqwik-team/jqwik, EPL-2.0): **removed 2026-12-08.** Since 1.10 it carries an "Anti-AI Usage Clause" stating the project is not meant to be used by AI coding agents. Out of respect for the authors' wishes it is not kept, indexed, or analyzed here.
- test.check: file `src/target/cljs/self-host/clojure/test/check/test/aux.cljs` cannot be checked out on Windows (`aux` is a reserved name). Only that one test file is missing.
- Selection from pbt-frameworks: representative/influential libraries per ecosystem (.NET, Haskell, JS/TS, Rust, JVM, Erlang, Clojure, C++, OCaml) plus coverage-guided (chaos_theory) and enumerative (smallcheck).

## Tools

| Tool | Version | Source | License | Install |
|---|---|---|---|---|
| codebase-memory-mcp | v0.12.1 (2026-10-16) | https://github.com/DeusData/codebase-memory-mcp/releases/tag/v0.12.1 | MIT | Release zip `codebase-memory-mcp-windows-amd64.zip`, SHA-256 `4e4e0f16b45233af5c757a1fcbe3c3b16e9056375b1fbe2ce020b6de75dedcc0` (matches `checksums.txt`). Binary only, at `%LOCALAPPDATA%\Programs\codebase-memory-mcp\`; registered in project `.mcp.json`; no hooks/skills installed. Windows workaround (issues #2023/#3106): CBM_CACHE_DIR=C:/cbm/cache, CBM_RUNTIME_DIR=C:/cbm/rt (owner-only ACL; set in user env and .mcp.json env). Machine-local, not versioned; rebuild by re-indexing. |

Web sources (not versioned):
- https://claude.dev/blog/how-the-claude-code-team-thinks-about-verification/ (Addy Osmani, 2026-11-16)
- https://en.wikipedia.org/wiki/QuickCheck
