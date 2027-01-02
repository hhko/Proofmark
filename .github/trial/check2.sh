#!/usr/bin/env bash
# check2.sh <번호>: 고치기 전 코드에 예마다 다른 답을 넣고, 그 답이 나오는지와 옛 테스트가 알아채는지 봅니다.
#   가: 그대로인 코드(전 = parentCommit, 후 = fixCommit)에서 예의 입력이 맞는 답을 내는가
#   나: 다른 답을 넣은 코드에서 예의 입력이 적힌 틀린 답을 내는가
#   다: 그 코드에서 옛 테스트가 통과하는가. 기준은 고르지 않았을 때(TRIAL_N 없음)입니다.
#   라: 그 코드에서 테스트 프로젝트 전체가 알아채는가(기준에서도 떨어지던 것은 뺌). 시간이 모자라면 뺍니다.
# 저마다 한 줄: RESULT2<탭>번호<탭>예<탭>가|나|다|라<탭>판정<탭>자세히
# 남의 코드를 돌리므로 환경 변수를 비우고 필요한 것만 남깁니다. 파일은 받은 저장소의 폴더 안에만 씁니다.
set -u
N="${1:-}"
[[ "$N" =~ ^[0-9]+$ ]] || { echo "usage: check2.sh <number>" >&2; exit 2; }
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
    bash "$HERE/check2.sh" "$N"
fi

W="$TRIAL_REPO_DIR"; T="$W/.trial"; LOG="$T/log.txt"; P="$(printf '%02d' "$((10#$N))")"
LIMIT=960   # 초. 작업의 한도 20분에서 SDK 받기와 마무리를 뺀 값입니다.
STOP="도중에 멈춤"; K=0
declare -A DONE=()
result() { DONE["$1$2"]=1; printf 'RESULT2\t%s\t%s\t%s\t%s\t%s\n' "$N" "$1" "$2" "$3" "$4"; }
# 예마다 네 줄은 늘 찍습니다. 도중에 멈추면 남은 것을 "실행 안 됨"으로 적습니다.
finish() {
  local i p
  for ((i = 1; i <= K; i++)); do for p in 가 나 다 라; do [ -n "${DONE["$i$p"]:-}" ] || result "$i" "$p" "실행 안 됨" "$STOP"; done; done
}
trap finish EXIT
trap 'STOP="중단 신호를 받음"; exit 1' TERM INT
# 남의 출력이 RESULT2 줄이나 workflow 명령으로 읽히지 않게 앞에 표시를 붙입니다.
show() { tail -n "${1:-40}" "$LOG" | tr -d '\r\000' | sed -e 's/\x1b\[[0-9;?]*[A-Za-z]//g' -e 's/##\[/# [/g' -e 's/^/| /'; }
stop() { STOP="$1"; echo "STOP $1"; show 40; exit 1; }

K="$(python3 -I - "$HERE/cases.json" "$N" "$T" <<'PY'
import json, shlex, sys
bug = next(b for b in json.load(open(sys.argv[1], encoding="utf-8")) if b["n"] == int(sys.argv[2]))
with open(sys.argv[3] + "/vars", "w", encoding="utf-8", newline="\n") as f:
    for key in ("id", "repo", "fixCommit", "parentCommit", "cwd", "project", "framework", "runner", "history"):
        f.write("%s=%s\n" % (key, shlex.quote(bug[key])))
with open(sys.argv[3] + "/old", "w", encoding="utf-8", newline="\n") as f:
    f.write("".join(t + "\n" for t in bug["oldTests"]))
print(bug["examples"])
PY
)" || { K=0; echo "STOP cases.json을 읽지 못함"; exit 1; }
# shellcheck disable=SC1091
. "$T/vars"
echo "CASE $N $id 예 $K개"

# 결과 파일을 읽는 도구. 이름과 첫 오류의 형식 이름만 꺼내고, 오류의 글은 꺼내지 않습니다.
cat > "$T/read.py" <<'PY'
import os, re, sys
import xml.etree.ElementTree as ET
sys.stdout.reconfigure(encoding="utf-8")


def clean(s):
    return re.sub(r"::+", ":", re.sub(r"[^\w.+,()<>\[\]:=\"' -]", "?", s))[:140]


def kind(message):
    m = re.match(r"\s*([A-Za-z_][\w.+`]*(?:Exception|Error|Failure))\b", message or "")
    return m.group(1).rsplit(".", 1)[-1] if m else "assertion"


def trx(path):
    """{이름: (결과, 오류의 형식)}"""
    out, root, classes = {}, ET.parse(path).getroot(), {}
    for e in root.iter():
        if e.tag.rsplit("}", 1)[-1] == "UnitTest":
            for x in e:
                if x.tag.rsplit("}", 1)[-1] == "TestMethod":
                    classes[e.get("id")] = (x.get("className") or "").split(",", 1)[0]
    for e in root.iter():
        if e.tag.rsplit("}", 1)[-1] != "UnitTestResult":
            continue
        name, message = e.get("testName") or "", ""
        # 이름에 클래스가 없는 실행기에서는 같은 이름의 테스트가 섞이지 않게 클래스를 앞에 붙입니다.
        owner = classes.get(e.get("testId"), "")
        if owner and not name.startswith(owner):
            name = owner + "." + name
        for x in e.iter():
            if x.tag.rsplit("}", 1)[-1] == "Message":
                message = x.text or ""
                break
        if "TrialProbe" in name:
            continue
        key, i = name, 2
        while key in out:
            key, i = "%s #%d" % (name, i), i + 1
        out[key] = (e.get("outcome"), kind(message))
    return out


mode = sys.argv[1]
if mode == "one":  # <trx> <메서드>: 찾음, 통과, 실패, 떨어진 것
    path, method = sys.argv[2:]
    if not os.path.exists(path):
        print("0\t0\t0\t결과 파일이 없음")
        sys.exit()
    r = {k: v for k, v in trx(path).items() if k.split("(", 1)[0].split(" #", 1)[0].rsplit(".", 1)[-1] == method}
    bad = [(k, v[1]) for k, v in r.items() if v[0] == "Failed"]
    print("%d\t%d\t%d\t%s" % (len(r), sum(v[0] == "Passed" for v in r.values()), len(bad), "; ".join("%s: %s" % (clean(k), t) for k, t in bad[:3])))
elif mode == "all":  # <trx> <기준 trx>: 수, 기준의 수, 기준에서 떨어진 수, 새로 떨어진 수, 처음 셋
    now, base = trx(sys.argv[2]), trx(sys.argv[3])
    known = {k for k, v in base.items() if v[0] == "Failed"}
    bad = [(k, v[1]) for k, v in now.items() if v[0] == "Failed" and k not in known]
    print("%d\t%d\t%d\t%d\t%s" % (len(now), len(base), len(known), len(bad), "; ".join("%s: %s" % (clean(k), t) for k, t in bad[:3])))
elif mode == "probe":  # <파일> <예>: 판정, 답
    rows = {r[0]: r for r in (l.split("\t", 2) for l in open(sys.argv[2], encoding="utf-8").read().splitlines())}
    r = rows.get(sys.argv[3])
    print("%s\t%s" % (r[1], re.sub(r"[#:]{2,}", "?", r[2])) if r else "none\t")
elif mode == "side":  # <기준> <지금> <예>: 답이 바뀐 다른 예
    a, b = ({r[0]: r[2] for r in (l.split("\t", 2) for l in open(p, encoding="utf-8").read().splitlines())} for p in sys.argv[2:4])
    print(",".join(k for k in a if k != sys.argv[4] and a[k] != b.get(k)))
PY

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

PROJECT="$W/$project"; TESTDIR="$(dirname "$PROJECT")"
PROPS=(-p:Configuration=Debug -p:TreatWarningsAsErrors=false -p:NuGetAudit=false -p:RunAnalyzers=false -p:EnforceCodeStyleInBuild=false -p:UseSharedCompilation=false)

put() { cd "$W" && git checkout -q -f --detach "$1" > "$LOG" 2>&1 && git clean -fdxq -e .trial >> "$LOG" 2>&1; }

# 예를 부르는 시험 하나를 테스트 프로젝트에 더합니다. 이름에 TrialProbe가 있어 옛 테스트를 셀 때 들어가지 않습니다.
probe_files() {
  local class="" test="[Xunit.Fact]"
  [ "$runner" = nunit ] && { class="[NUnit.Framework.TestFixture]"; test="[NUnit.Framework.Test]"; }
  sed -e "s|//@CLASSATTR|$class|" -e "s|//@TESTATTR|$test|" "$HERE/probes/harness.cs" > "$TESTDIR/TrialProbe.cs" \
    && cp "$HERE/probes/p$P.cs" "$TESTDIR/TrialExamples.cs"
}

build() {
  local code
  cd "$W/$cwd" || { WHY="폴더 없음: $cwd"; return 1; }
  timeout -k 10 240 dotnet restore "$PROJECT" "${PROPS[@]}" > "$LOG" 2>&1; code=$?
  if [ $code -ne 0 ]; then WHY="복원 안 됨(종료 코드 $code)"; show 30; return 1; fi
  timeout -k 10 420 dotnet build "$PROJECT" --no-restore -f "$framework" "${PROPS[@]}" -v:m > "$LOG" 2>&1; code=$?
  if [ $code -ne 0 ]; then
    WHY="빌드 안 됨(종료 코드 $code): $(grep -oE 'error [A-Z]+[0-9]+' "$LOG" | sort -u | head -5 | cut -d' ' -f2 | paste -sd, -)"
    grep -E 'error ' "$LOG" | sort -u | head -25 > "$T/errors"; cp "$T/errors" "$LOG"; show 25
    return 1
  fi
  DLL="$(dotnet msbuild "$PROJECT" -getProperty:TargetPath -p:TargetFramework="$framework" "${PROPS[@]}" 2> "$LOG" | tr -d '\r' | tail -n 1)"
  [ -f "$DLL" ] || { WHY="테스트 어셈블리를 찾지 못함"; show 10; return 1; }
}

# start <TRIAL_N> <초> <전체 이름|*> [TRIAL_OUT]: 테스트를 돌리고 종료 코드를 CODE에 둡니다. 결과는 $T/trx/out.trx입니다.
start() {
  local filter=()
  rm -f "$T/trx/out.trx"; mkdir -p "$T/trx"
  if [ "$runner" = nunit ]; then
    [ "$3" = "*" ] || filter=(-- "NUnit.Where=test == '$3'")
    env ${1:+TRIAL_N="$1"} ${4:+TRIAL_OUT="$4"} timeout -k 10 "$2" dotnet test "$DLL" --logger "trx;LogFileName=out.trx" --results-directory "$T/trx" ${filter[@]+"${filter[@]}"} > "$LOG" 2>&1 < /dev/null; CODE=$?
  else
    [ "$3" = "*" ] || filter=(--filter-method "$3")
    env ${1:+TRIAL_N="$1"} ${4:+TRIAL_OUT="$4"} timeout -k 10 "$2" dotnet "$DLL" ${filter[@]+"${filter[@]}"} --report-xunit-trx --report-xunit-trx-filename out.trx --results-directory "$T/trx" > "$LOG" 2>&1 < /dev/null; CODE=$?
  fi
}

# ask <TRIAL_N> <파일>: 예를 모두 불러 답을 파일에 둡니다.
ask() {
  rm -f "$2"
  start "$1" 150 TrialSpace.TrialProbe.Run "$2"
  [ -s "$2" ] || { echo "PROBE 답이 없음(종료 코드 $CODE)"; show 25; return 1; }
}

# old <TRIAL_N>: 옛 테스트를 하나씩 돌려 O_FOUND, O_PASS, O_FAIL, O_BAD, O_NOTE를 정합니다.
old() {
  local full f p x bad
  O_FOUND=0; O_PASS=0; O_FAIL=0; O_BAD=""; O_NOTE=""
  while IFS= read -r full; do
    start "$1" 150 "$full"
    if [ $CODE -eq 124 ] || [ $CODE -eq 137 ]; then O_NOTE="$O_NOTE ${full##*.}(시간 초과)"; continue; fi
    IFS=$'\t' read -r f p x bad < <(python3 -I "$T/read.py" one "$T/trx/out.trx" "${full##*.}")
    O_FOUND=$((O_FOUND + ${f:-0})); O_PASS=$((O_PASS + ${p:-0})); O_FAIL=$((O_FAIL + ${x:-0}))
    [ "${x:-0}" -gt 0 ] && O_BAD="$O_BAD${O_BAD:+; }$bad"
    if [ "${f:-0}" -eq 0 ]; then O_NOTE="$O_NOTE ${full##*.}(찾지 못함, 종료 코드 $CODE)"; show 15
    elif [ $CODE -ne 0 ] && [ "${x:-0}" -eq 0 ]; then O_NOTE="$O_NOTE ${full##*.}(종료 코드 $CODE)"; fi
  done < "$T/old"
}

read_probe() { IFS=$'\t' read -r V A < <(python3 -I "$T/read.py" probe "$1" "$2"); }
word() { case "$1" in right) echo 맞음 ;; wrong) echo "적힌 틀린 답" ;; other) echo "다른 답" ;; *) echo "답 없음" ;; esac; }

# 가: 그대로인 코드 둘
for when in before after; do
  commit="$parentCommit"; [ $when = after ] && commit="$fixCommit"
  put "$commit" || stop "커밋을 꺼내지 못함: $commit"
  [ $when = before ] && echo "SDK $(cd "$W/$cwd" && dotnet --version 2>&1 | tail -n 1 | sed 's/^/ /')  LANG=${LANG:-} TZ=${TZ:-} $(date +%Z)"
  probe_files || stop "시험을 더하지 못함"
  if build; then ask "" "$T/$when" || : > "$T/$when"; else echo "가 $when: $WHY"; : > "$T/$when"; fi
done
for ((i = 1; i <= K; i++)); do
  read_probe "$T/before" "$i"; v1="$V"; a1="$A"
  read_probe "$T/after" "$i"
  result "$i" 가 "전 $(word "$v1"), 후 $(word "$V")" "전=$a1 후=$A"
done

# 다른 답을 넣은 코드. 한 번만 빌드하고 TRIAL_N으로 고릅니다.
put "$parentCommit" || stop "커밋을 꺼내지 못함: $parentCommit"
python3 -I "$HERE/apply.py" "$W" "$HERE/patches/p$P.cs" > "$LOG" 2>&1 || stop "넣지 못함: $(tail -n 1 "$LOG")"
probe_files || stop "시험을 더하지 못함"
build || stop "$WHY"
ask "" "$T/base" || stop "기준의 답이 없음"
if cmp -s "$T/base" "$T/before"; then echo "BASE 고르지 않으면 예의 답이 그대로인 코드와 같음"; else echo "BASE 고르지 않아도 예의 답이 그대로인 코드와 다름"; diff "$T/before" "$T/base" | sed 's/^/| /'; fi
old ""
base_ok=1; { [ "$O_FAIL" -eq 0 ] && [ "$O_FOUND" -gt 0 ] && [ -z "$O_NOTE" ]; } || base_ok=0
echo "BASE 옛 테스트: 찾음 $O_FOUND 통과 $O_PASS 실패 $O_FAIL${O_BAD:+ ($O_BAD)}${O_NOTE:+ 살필 것:$O_NOTE}"
base_found=$O_FOUND

for ((i = 1; i <= K; i++)); do
  if ask "$i" "$T/mutant"; then
    read_probe "$T/mutant" "$i"
    side="$(python3 -I "$T/read.py" side "$T/base" "$T/mutant" "$i")"
    result "$i" 나 "$(word "$V")" "$A${side:+ / 답이 함께 바뀐 다른 예: $side}"
  else
    result "$i" 나 "답 없음" "종료 코드 $CODE"
  fi
  old "$i"
  if [ $base_ok -eq 0 ]; then verdict="기준이 틀려 모름"
  elif [ "$O_FAIL" -gt 0 ]; then verdict="떨어짐"
  elif [ -n "$O_NOTE" ] || [ "$O_FOUND" -ne "$base_found" ]; then verdict="살필 것"
  else verdict="통과"; fi
  result "$i" 다 "$verdict" "찾음 $O_FOUND 통과 $O_PASS 실패 $O_FAIL${O_BAD:+ / $O_BAD}${O_NOTE:+ / 살필 것:$O_NOTE}"
done

# 라: 테스트 프로젝트 전체. 기준을 한 번 재고, 남은 시간에 다 들어갈 때만 돌립니다.
skip() { local j; for ((j = $1; j <= K; j++)); do result "$j" 라 "뺌" "$2"; done; echo "ALL 뺌: $2"; exit 0; }
left=$((LIMIT - SECONDS)); [ $left -gt 30 ] || skip 1 "남은 시간이 없음"
t0=$SECONDS; start "" $((left < 300 ? left : 300)) "*"; cost=$((SECONDS - t0))
if [ ! -s "$T/trx/out.trx" ] || [ $CODE -eq 124 ] || [ $CODE -eq 137 ]; then show 20; skip 1 "기준을 끝내지 못함(${cost}초, 종료 코드 $CODE)"; fi
cp "$T/trx/out.trx" "$T/all.trx"
echo "ALL 기준 ${cost}초: $(python3 -I "$T/read.py" all "$T/all.trx" "$T/all.trx" | cut -f1)개, 이미 떨어지던 것 $(python3 -I "$T/read.py" all "$T/all.trx" "$T/all.trx" | cut -f3)개는 셈에서 뺌"
need=$((SECONDS + (cost + 3) * K)); [ $need -le $LIMIT ] || skip 1 "한 번에 ${cost}초라 $K번이면 한도를 넘김"
for ((i = 1; i <= K; i++)); do
  left=$((LIMIT - SECONDS)); [ $left -gt $((cost + 5)) ] || skip "$i" "남은 시간이 없음"
  start "$i" $((cost * 3 + 30 < left ? cost * 3 + 30 : left)) "*"
  if [ $CODE -eq 124 ] || [ $CODE -eq 137 ] || [ ! -s "$T/trx/out.trx" ]; then result "$i" 라 "살필 것" "끝나지 않음(종료 코드 $CODE)"; continue; fi
  IFS=$'\t' read -r now all known x bad < <(python3 -I "$T/read.py" all "$T/trx/out.trx" "$T/all.trx")
  if [ "${x:-0}" -gt 0 ]; then result "$i" 라 "떨어짐" "$x개 / 처음: $bad"
  elif [ "${now:-0}" -ne "${all:-1}" ]; then result "$i" 라 "살필 것" "테스트 수가 다름: $now/$all"
  else result "$i" 라 "통과" "$now개"; fi
done
exit 0
