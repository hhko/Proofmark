#!/usr/bin/env bash
# check.sh <번호>: bugs.json의 버그 하나를 받아 옛 테스트와 새 테스트를 세 가지로 돌립니다.
#   가: parentCommit에서 oldTests                     -> 모두 통과해야 "약한 테스트"라는 이름표가 맞습니다.
#   나: parentCommit의 제품 + fixCommit의 테스트 폴더에서 newTests -> 하나는 떨어져야 버그가 정말 있습니다.
#   다: fixCommit에서 oldTests와 newTests              -> 모두 통과해야 합니다.
# 저마다 한 줄: RESULT<탭>번호<탭>가|나|다<탭>찾음<탭>통과<탭>실패<탭>까닭
# 남의 코드를 돌리므로 환경 변수를 비우고 필요한 것만 남깁니다. 파일은 받은 저장소의 폴더 안에만 씁니다.
set -u
N="${1:-}"
[[ "$N" =~ ^[0-9]+$ ]] || { echo "usage: check.sh <number>" >&2; exit 2; }
HERE="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"

if [ -z "${TRIAL_REPO_DIR:-}" ]; then
  # 저장소는 이 체크아웃의 밖에 받습니다. 안에 받으면 위 폴더의 Directory.Build.props와 global.json이 섞입니다.
  W="${RUNNER_TEMP:?RUNNER_TEMP is not set}/w"
  [ ! -e "$W" ] || { echo "$W already exists" >&2; exit 2; }
  mkdir -p "$W/.trial/home" "$W/.trial/tmp" || exit 2
  keep=()
  for v in LANG LC_ALL TZ DOTNET_ROOT TRIAL_REMOTE; do [ -n "${!v:-}" ] && keep+=("$v=${!v}"); done
  exec env -i PATH="$PATH" ${keep[@]+"${keep[@]}"} TRIAL_REPO_DIR="$W" \
    HOME="$W/.trial/home" TMPDIR="$W/.trial/tmp" NUGET_PACKAGES="$W/.trial/nuget" DOTNET_CLI_HOME="$W/.trial/home" \
    DOTNET_NOLOGO=1 DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_SKIP_FIRST_TIME_EXPERIENCE=1 DOTNET_CLI_UI_LANGUAGE=en \
    DOTNET_GENERATE_ASPNET_CERTIFICATE=false DOTNET_ADD_GLOBAL_TOOLS_TO_PATH=false TESTINGPLATFORM_TELEMETRY_OPTOUT=1 \
    MSBUILDDISABLENODEREUSE=1 GIT_TERMINAL_PROMPT=0 NO_COLOR=1 PYTHONIOENCODING=utf-8 \
    bash "$HERE/check.sh" "$N"
fi

W="$TRIAL_REPO_DIR"; T="$W/.trial"; LOG="$T/log.txt"
declare -A DONE=()
result() { DONE[$1]=1; printf 'RESULT\t%s\t%s\t%s\t%s\t%s\t%s\n' "$N" "$1" "$2" "$3" "$4" "$5"; }
# 세 줄은 늘 찍습니다. 도중에 멈추면 남은 것을 "실행 안 됨"으로 적습니다.
finish() { local p; for p in 가 나 다; do [ -n "${DONE[$p]:-}" ] || result "$p" 0 0 0 "실행 안 됨: ${STOP:-도중에 멈춤}"; done; }
trap finish EXIT
trap 'STOP="중단 신호를 받음"; exit 1' TERM INT
# 남의 출력이 RESULT 줄이나 workflow 명령으로 읽히지 않게 앞에 표시를 붙입니다.
show() { tail -n "${1:-40}" "$LOG" | tr -d '\r\000' | sed -e 's/\x1b\[[0-9;?]*[A-Za-z]//g' -e 's/##\[/# [/g' -e 's/^/| /'; }
stop() { STOP="$1"; echo "STOP $1"; show 40; exit 1; }

python3 -I - "$HERE/bugs.json" "$N" "$T" <<'PY' || { STOP="bugs.json을 읽지 못함"; exit 1; }
import json, shlex, sys
bug = next(b for b in json.load(open(sys.argv[1], encoding="utf-8")) if b["n"] == int(sys.argv[2]))
with open(sys.argv[3] + "/vars", "w", encoding="utf-8", newline="\n") as f:
    for key in ("id", "repo", "fixCommit", "parentCommit", "cwd", "project", "framework", "runner", "history"):
        f.write("%s=%s\n" % (key, shlex.quote(bug[key])))
for name, tests in (("old", bug["oldTests"]), ("new", bug["newTests"]), ("both", list(dict.fromkeys(bug["oldTests"] + bug["newTests"])))):
    with open(sys.argv[3] + "/" + name, "w", encoding="utf-8", newline="\n") as f:
        f.write("".join(t + "\n" for t in tests))
PY
# shellcheck disable=SC1091
. "$T/vars"
echo "BUG $N $id"

# 받기. 판 번호를 이력에서 셈하는 저장소(history=full)만 이력을 모두 받습니다.
cd "$W" || exit 1
remote="${TRIAL_REMOTE:-https://github.com/$repo.git}"
git init -q . && git remote add origin "$remote" && echo '/.trial/' >> .git/info/exclude || stop "git 준비 실패"
if [ "$history" = full ]; then
  timeout 300 git fetch -q origin '+refs/heads/*:refs/remotes/origin/*' > "$LOG" 2>&1 || stop "저장소를 받지 못함"
  for c in "$parentCommit" "$fixCommit"; do
    git cat-file -e "$c^{commit}" 2>/dev/null || timeout 300 git fetch -q origin "$c" > "$LOG" 2>&1 || stop "커밋을 받지 못함: $c"
  done
else
  timeout 300 git fetch -q --depth 1 origin "$parentCommit" "$fixCommit" > "$LOG" 2>&1 || stop "커밋을 받지 못함"
fi

PROJECT="$W/$project"; TESTDIR="$(dirname "$project")"
# 낡은 커밋을 지금 빌드할 때 생기는 경고(NuGet 감사, 새 분석기)가 빌드를 막지 않게 합니다. 제품 코드의 뜻은 바꾸지 않습니다.
# -c로 넘기면 여러 프로젝트에 같은 값이 갑니다. 세 가지가 모두 같은 옵션을 씁니다.
PROPS=(-p:Configuration=Debug -p:TreatWarningsAsErrors=false -p:NuGetAudit=false -p:RunAnalyzers=false -p:EnforceCodeStyleInBuild=false -p:UseSharedCompilation=false)

# 작업 폴더를 커밋 하나의 상태로 되돌립니다. 받은 패키지(.trial)는 남깁니다.
put() { git checkout -q -f --detach "$1" > "$LOG" 2>&1 && git clean -fdxq -e .trial >> "$LOG" 2>&1; }

# 빌드. 성공하면 0이고 DLL을 정합니다. 실패하면 WHY에 까닭을 적습니다.
build() {
  local code
  cd "$W/$cwd" || { WHY="폴더 없음: $cwd"; return 1; }
  timeout -k 10 240 dotnet restore "$PROJECT" "${PROPS[@]}" > "$LOG" 2>&1; code=$?
  if [ $code -ne 0 ]; then WHY="복원 안 됨(종료 코드 $code)"; show 30; return 1; fi
  timeout -k 10 420 dotnet build "$PROJECT" --no-restore -f "$framework" "${PROPS[@]}" -v:m > "$LOG" 2>&1; code=$?
  if [ $code -ne 0 ]; then
    if [ $code -eq 124 ] || [ $code -eq 137 ]; then WHY="빌드 시간 초과"
    elif grep -qE 'error CS[0-9]+' "$LOG"; then WHY="컴파일 안 됨: $(grep -oE 'error CS[0-9]+' "$LOG" | sort -u | head -5 | cut -d' ' -f2 | paste -sd, -)"
    else WHY="빌드 안 됨(컴파일 오류 아님, 종료 코드 $code)"; fi
    grep -E 'error ' "$LOG" | sort -u | head -15 > "$T/errors"; cp "$T/errors" "$LOG"; show 15
    return 1
  fi
  DLL="$(dotnet msbuild "$PROJECT" -getProperty:TargetPath -p:TargetFramework="$framework" "${PROPS[@]}" 2> "$LOG" | tr -d '\r' | tail -n 1)"
  [ -f "$DLL" ] || { WHY="테스트 어셈블리를 찾지 못함"; show 10; return 1; }
}

# 테스트 이름 하나를 돌리고 C_FOUND, C_PASS, C_FAIL, C_NOTE를 정합니다. 이름마다 따로 돌려 찾지 못한 이름을 압니다.
one() {
  local full="$1" method cls code counts
  method="${full##*.}"; cls="${full%.*}"; C_FOUND=0; C_PASS=0; C_FAIL=0; C_NOTE=""
  rm -f "$T/trx/out.trx"; mkdir -p "$T/trx"
  case "$runner" in
    nunit)  timeout -k 10 150 dotnet test "$DLL" --logger "trx;LogFileName=out.trx" --results-directory "$T/trx" -- "NUnit.Where=test == '$full'" > "$LOG" 2>&1 < /dev/null; code=$? ;;
    xunit2) timeout -k 10 150 dotnet test "$DLL" --filter "FullyQualifiedName=$full" --logger "trx;LogFileName=out.trx" --results-directory "$T/trx" > "$LOG" 2>&1 < /dev/null; code=$? ;;
    xunit3) timeout -k 10 150 dotnet "$DLL" --filter-method "$full" --results-directory "$T/trx" > "$LOG" 2>&1 < /dev/null; code=$? ;;
    tunit)  timeout -k 10 150 dotnet "$DLL" --treenode-filter "/*/*/${cls##*.}/$method" --results-directory "$T/trx" > "$LOG" 2>&1 < /dev/null; code=$? ;;
    *) C_NOTE="모르는 실행기: $runner"; return ;;
  esac
  if [ $code -eq 124 ] || [ $code -eq 137 ]; then C_NOTE="시간 초과"; show 20; return; fi
  counts="$(python3 -I - "$runner" "$LOG" "$T/trx/out.trx" "$method" <<'PY'
import os, re, sys
import xml.etree.ElementTree as ET
sys.stdout.reconfigure(encoding="utf-8")
runner, log, trx, method = sys.argv[1:]
text = re.sub(r"\x1b\[[0-9;?]*[A-Za-z]", "", open(log, encoding="utf-8", errors="replace").read())
found = passed = failed = 0
note = ""
if runner in ("nunit", "xunit2"):
    if os.path.exists(trx):
        other = 0
        for e in ET.parse(trx).getroot().iter():
            if e.tag.rsplit("}", 1)[-1] != "UnitTestResult":
                continue
            name = (e.get("testName") or "").split("(", 1)[0]
            if name.rsplit(".", 1)[-1] != method:
                other += 1
                continue
            found += 1
            passed += e.get("outcome") == "Passed"
            failed += e.get("outcome") == "Failed"
        if other:
            note = "거르개가 다른 테스트 %d개도 골랐음(세지 않음)" % other
    elif not re.search(r"No test (matches|is available)", text):
        note = "결과 파일이 없음"
else:
    def last(key):
        m = re.findall(r"(?m)^\s*%s:\s*(\d+)\s*$" % key, text)
        return int(m[-1]) if m else None
    found, passed, failed = last("total"), last("succeeded"), last("failed")
    if None in (found, passed, failed):
        found = passed = failed = 0
        note = "요약을 읽지 못함"
print("%d\t%d\t%d\t%s" % (found, passed, failed, note))
PY
)" || counts=$'0\t0\t0\t결과를 읽지 못함'
  IFS=$'\t' read -r C_FOUND C_PASS C_FAIL C_NOTE <<< "$counts"
  # 종료 코드가 0이 아닌데 떨어진 테스트가 없으면 실행기가 무너졌을 수 있습니다(MTP의 8은 찾은 테스트가 0개).
  if [ "$code" -ne 0 ] && [ "$C_FAIL" -eq 0 ] && [ "$C_FOUND" -gt 0 ]; then C_NOTE="${C_NOTE:+$C_NOTE, }종료 코드 $code"; fi
  if [ "$C_FAIL" -gt 0 ]; then show 60; elif [ "$C_FOUND" -eq 0 ] || [ -n "$C_NOTE" ]; then show 25; fi
}

# run <가|나|다> <이름 파일> <all|some>: all은 모두 통과해야, some은 하나는 떨어져야 맞습니다.
run() {
  local phase="$1" want="$3" found=0 pass=0 fail=0 missing="" notes="" why full
  while IFS= read -r full; do
    one "$full"
    printf 'DETAIL\t%s\t%s\t%s\t%s\t%s\t%s\t%s\n' "$N" "$phase" "$full" "$C_FOUND" "$C_PASS" "$C_FAIL" "$C_NOTE"
    found=$((found + C_FOUND)); pass=$((pass + C_PASS)); fail=$((fail + C_FAIL))
    if [ "$C_FOUND" -eq 0 ]; then missing="$missing ${full##*.}${C_NOTE:+($C_NOTE)}"; elif [ -n "$C_NOTE" ]; then notes="$notes ${full##*.}($C_NOTE)"; fi
  done < "$T/$2"
  if [ "$found" -eq 0 ]; then why="찾지 못함"
  elif [ "$want" = some ]; then if [ "$fail" -gt 0 ]; then why="떨어진 것이 있음(버그가 보임)"; else why="떨어진 것이 없음(버그가 안 보임)"; fi
  elif [ "$fail" -gt 0 ]; then why="떨어진 것이 있음"
  elif [ "$pass" -lt "$found" ]; then why="통과도 실패도 아닌 것이 있음"
  elif [ -n "$missing" ]; then why="찾은 것은 모두 통과"
  else why="모두 통과"; fi
  result "$phase" "$found" "$pass" "$fail" "$why${missing:+; 찾지 못한 이름:$missing}${notes:+; 살필 것:$notes}"
}

put "$parentCommit" || stop "커밋을 꺼내지 못함: $parentCommit"
echo "SDK $(cd "$W/$cwd" && dotnet --version 2>&1 | tail -n 1 | sed 's/^/ /')  LANG=${LANG:-} TZ=${TZ:-} $(date +%Z)"
if build; then run 가 old all; else result 가 0 0 0 "$WHY"; fi

# 나: 테스트 프로젝트의 폴더에서 고칠 때 바뀐 파일만 얹습니다(지워진 것은 지움). 제품 코드는 그대로입니다.
cd "$W" || exit 1
put "$parentCommit" || stop "커밋을 꺼내지 못함: $parentCommit"
if git diff --name-only -z --no-renames --diff-filter=AMT "$parentCommit" "$fixCommit" -- "$TESTDIR" > "$T/add" \
  && git diff --name-only -z --no-renames --diff-filter=D "$parentCommit" "$fixCommit" -- "$TESTDIR" > "$T/del" \
  && [ -s "$T/add" ] \
  && git checkout -q "$fixCommit" --pathspec-from-file="$T/add" --pathspec-file-nul > "$LOG" 2>&1 \
  && { [ ! -s "$T/del" ] || git rm -q -f --pathspec-from-file="$T/del" --pathspec-file-nul > "$LOG" 2>&1; }; then
  echo "OVERLAY $(tr '\0' ' ' < "$T/add")"
  if build; then run 나 new some; else result 나 0 0 0 "$WHY"; fi
else
  result 나 0 0 0 "테스트 파일을 얹지 못함"; show 10
fi

cd "$W" || exit 1
put "$fixCommit" || stop "커밋을 꺼내지 못함: $fixCommit"
if build; then run 다 both all; else result 다 0 0 0 "$WHY"; fi
exit 0
