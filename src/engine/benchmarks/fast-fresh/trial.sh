# trial.sh <build|run> <묶음>   GitHub의 러너에서 앱을 빌드하고 돌린다.
cd "$(dirname "$0")"; python="$(command -v python3 || command -v python)"
# go <이름=값>… "<run.py의 인자>". 인자가 @로 시작하면 그 이름의 스크립트를 run으로 부른다.
go() {
  echo "=== $*"; local what="${!#}"
  case "$what" in @*) what="${what#@}"; what="${what%% *}.py run ${what#* }";; *) what="run.py $what";; esac
  env "${@:1:$(($# - 1))}" bash -c "$python -X utf8 $what" || lost "$*"
}
# lay-로 시작하는 묶음은 고친 메서드만 다시 만드는 길을 덮어 쓴 나무에서(pack.py lay) 같은 이름의 묶음을 돈다.
group="${2#lay-}"
# 하나가 실패해도 나머지는 잰다. 다만 읽지 못했거나 틀린 것이 하나라도 있으면 작업은 실패로 끝난다: 빈 답이 0으로 읽히지 않게.
bad=()
lost() { echo "@@ FAILED (exit $?): $1"; bad+=("$1"); }
case "$group" in
  times) apps="N10 BIG B2000 mstest micro";;
  settings) apps="N10 BIG";;
  joined) apps="N10 BIG p10 p200";;
  hashes) apps="orders";;
  libraries) apps="libraries";;
  chance|again) apps="chance costly N10 BIG";;
  rules) apps="orders libraries";;
  plain) apps=""; plain="plain-mstest plain-xunit plain-nunit plain-tunit";;
  kinds) apps="orders libraries mstest xunit nunit tunit N10 BIG example clocks p10 p200 pweak time effects shapes state leaks seeds weak10 unseen";;
  pick) apps="N10 p200 BIG mstest xunit nunit tunit shapes state leaks";;
  often-*) apps="seeds";;
  verdicts-shapes) apps="shapes shapesr";;
  verdicts-leaks) apps="leaks state seeds weak10";;
  verdicts-apps) apps="mstest xunit nunit tunit time clocks effects N10 BIG";;
  cold) apps="N10 mstest xunit nunit tunit shapes state leaks seeds weak10 time clocks effects pweak unseen odd oddest chance"; tool="tool-weak";;
  # 재는 도구의 앱을 글자 그대로 쓴다.
  first|starts|starts-big|calls) apps="p10"; tool="tool-p10 tool-p200 tool-mixed tool-p2000";;
  shares) apps="odd oddest throws nulls"; tool="tool-p10 tool-p200 tool-mixed tool-p2000";;
  cases) apps="p10 dear01 dear1 odd oddest nulls N10 mstest xunit nunit tunit shapes state leaks seeds weak10 time clocks effects pweak unseen"; tool="tool-p10 tool-p200 tool-p2000 tool-weak tool-mixed";;
  thrown) apps="nulls throws odd oddest mstest xunit nunit tunit shapes state leaks seeds weak10 time clocks effects pweak unseen N10 BIG"; tool="";;
  answers) apps="odd oddest nulls N10 mstest xunit nunit tunit shapes state leaks seeds weak10 time clocks effects pweak unseen"; tool="tool-weak";;
  alone) apps="p10 endings N10 odd oddest nulls throws chance mstest xunit nunit tunit shapes state leaks seeds weak10 time clocks effects pweak unseen example";;
  installed|installed-big|kept|whole|big|big-lean|five|five-big|inputs|together|together-*|once-*|ahead-*) apps="p10";;
  same) apps="N10 p10 mstest xunit nunit tunit shapes state leaks seeds weak10 time clocks effects pweak unseen odd chance"; tool="tool-weak tool-p200 tool-mixed";;
  small-same|small-whole) apps="N10 p10 mstest xunit nunit tunit shapes state leaks seeds weak10 time clocks effects pweak unseen odd chance"; tool="tool-weak tool-p200 tool-mixed";;
  small-libraries) apps="libraries";;
  mid-answers|mid-rule) apps="N10 p10 mstest xunit nunit tunit shapes state leaks seeds weak10 time clocks effects pweak unseen odd chance restarts"; tool="tool-weak tool-p200 tool-mixed";;
  mid-cost|mid-times) apps="p10";;
  small-*) apps="p10";;
  parts) apps="p10"; tool="tool-p2000 tool-p200";;
  chain|holes|overlap-*) apps="";;
  costs) apps="N10 heavy heavyo";;
esac
# 시작 프로그램을 미리 기계어로 만들어 도구 패키지로 설치한다. 사용자가 부르는 것과 같다.
case "$RUNNER_OS" in Windows) rid=win-x64; x=.exe;; macOS) rid=osx-arm64; x=;; *) rid=linux-x64; x=;; esac
client() {
  export MSYS_NO_PATHCONV=1 MSYS2_ARG_CONV_EXCL='*' # Git Bash가 인자 속의 /를 경로로 바꾸지 않게 한다.
  cd client && for p in Command Nothing Shim; do cp $p/project.xml $p/$p.csproj; done && dotnet publish Command -c Release -r $rid -o out/aot -v q && dotnet publish Nothing -c Release -r $rid -o out/nothing -v q || return 1
  own="$PWD/out/aot/Command$x"; feed="$PWD/feed"; [ -n "$x" ] && { own=$(cygpath -m "$own"); feed=$(cygpath -m "$feed"); }
  dotnet pack Shim -c Release -o feed -v q -p:Rid=$rid -p:OwnShim="$own" -p:ShimExtension=$x || return 1
  printf '<configuration><packageSources><clear /><add key="feed" value="%s" /></packageSources></configuration>\n' "$feed" > nuget.config
  dotnet tool install Try.Shim --version 1.0.0 --tool-path tools --configfile nuget.config && ls -l tools out/aot out/nothing && cd ..
}
# 견줄 바탕인 main의 명령(b122887)을, 그것을 재려고 만든 도구로 같은 작업 안에서 잰다. 커밋을 꺼내므로 온 기록이 필요하다.
speed="$RUNNER_TEMP/speed"; main="$RUNNER_TEMP/main"
base() {
  git fetch -q --unshallow --tags origin '+refs/heads/*:refs/remotes/origin/*' && git worktree add -q --detach "$speed" 56c2d38 && git worktree add -q --detach "$main" c63243a && places || return 1
  # 한 번 부른 것이 답을 내지 않으면 오래 기다리지 않고 그때의 상태를 찍는다. 처음 실행을 재는 묶음에는 property마다 새 프로세스를 띄우는 느린 길이 있어 그대로 둔다.
  case "$group" in first|cases) ;; *) sed -i 's/Limit = TimeSpan.FromMinutes(20)/Limit = TimeSpan.FromMinutes(3)/' "$speed/src/collab/benchmarks/speed/Runs.cs";; esac
  grep -n "Limit = " "$speed/src/collab/benchmarks/speed/Runs.cs"
}
# 답이 오지 않거나 재지 못했을 때의 상태: 켜 둔 프로그램의 기록, 부름마다의 표준 오류, 켜져 있는 프로세스.
state() {
  echo "--- the log of the program that stays on"; tail -60 "$RUNNER_TEMP/kept-log.txt" 2>/dev/null
  echo "--- the standard error of the last calls"; find "$RUNNER_TEMP/work" "$RUNNER_TEMP/bare" -name '*.err' -size +0 2>/dev/null | xargs -r ls -tr | tail -12 | while read -r one; do echo "$one"; tail -c 900 "$one"; done
  memory
}
memory() {
  echo "--- the programs that are on"
  if [ -n "$x" ]; then powershell -NoProfile -Command "Get-CimInstance Win32_Process | Where-Object Name -match 'dotnet|proofmark' | ForEach-Object { '{0,6} of {1,6} {2,6} MB private {3,6} MB in memory  {4}' -f \$_.ProcessId, \$_.ParentProcessId, [int](\$_.PrivatePageCount / 1MB), [int](\$_.WorkingSetSize / 1MB), \$_.CommandLine }" | cut -c1-330
  else ps -eo pid,ppid,rss,time,args | grep "[d]otnet\|[p]roofmark" | awk '{ $3 = int($3 / 1024) " MB in memory"; print }' | cut -c1-330; fi
}
# 재는 모양 그대로 한 번 끝까지: 뒤의 작업들이 재는 이름을 모두 property 100개에서 한 회씩.
whole() { five p100 first,again,edit,edit-test 1 once500 oncer500 oncej500; [ ${#bad[@]} = 0 ]; }
# 재는 앱은 모두 커밋이 있는 git 저장소 안에 놓인다. 실제 프로젝트가 그렇고, 거기서는 SDK의 git 작업이 모든 소스의 이름을 읽는다. work에는 .gitignore가 있고 bare에는 없다.
places() {
  local one at
  for one in work bare; do
    at="$RUNNER_TEMP/$one"; mkdir -p "$at" && git -C "$at" init -q && echo "a folder of apps" > "$at/README.md" || return 1
    [ $one = bare ] || printf 'bin/\nobj/\n*.binlog\n' > "$at/.gitignore"
    git -C "$at" remote add origin https://github.com/example/example.git && git -C "$at" add -A && git -C "$at" -c user.name=trial -c user.email=trial@example.com commit -q -m one || return 1
  done
}
# 재는 도구를 부른다: measure <앱> <상황> <회> <--command 이름=폴더>… 폴더는 WORK(work 또는 bare)다. 틀린 판정이나 빈 보고서가 있으면 도구가 0이 아닌 것으로 끝난다.
measure() {
  local apps="$1" situations="$2" rounds="$3"; shift 3
  (cd "$speed" && dotnet run --project src/collab/benchmarks/speed -c Release -- run "$@" --calls installed --apps "$apps" --situations "$situations" --rounds "$rounds" --work "$RUNNER_TEMP/${WORK:-work}") || { lost "measure $apps $situations"; state; }
}
main() {
  echo "=== the command of main, $1"
  measure p10,p200 start,again,edit 5 --command main="$main"
}
# 설치해서 부르는 모양: 켜 둘 프로그램과 시작 파일을 도구의 패키지에 넣는다. 재는 도구가 이 저장소를 폴더째로 받아 사용자처럼 만들고 설치한다.
installed() {
  export MSYS_NO_PATHCONV=1 MSYS2_ARG_CONV_EXCL='*'
  cli="$GITHUB_WORKSPACE/src/collab/src"; [ -n "$x" ] && cli=$(cygpath -m "$cli")
  cp client/Installed/project.xml client/Installed/Installed.csproj && dotnet publish client/Installed -c Release -r $rid -p:AssemblyName=proofmark -o client/out/installed -v q || return 1
  # Debug여야 CLI가 안쪽 형식을 연다.
  dotnet publish server/server.csproj -c Debug -p:Optimize=true -o "$cli/kept" -v q && cp hook/bin/Debug/net11.0/FreshHook.dll "$cli/kept/" && bash sample.sh "$cli/kept" || return 1
  mkdir -p "$cli/shim" && cp client/out/installed/proofmark$x "$cli/shim/" && echo $rid > "$cli/shim/rid.txt" && ls -l "$cli/shim" "$cli/kept" && du -sh "$cli/kept" || return 1
  # 재는 도구가 패키지를 만들 때 다시 컴파일하지 않게 미리 한 번 만들어 둔다. 되지 않아도 도구가 스스로 만든다.
  dotnet pack "$cli/../../engine/src/Proofmark.csproj" -c Release -v q -nologo -o "$RUNNER_TEMP/early-packages" > /dev/null; dotnet pack "$cli/Proofmark.Cli.csproj" -c Release -v q -nologo -o "$RUNNER_TEMP/early-packages" > /dev/null; ls "$RUNNER_TEMP/early-packages"; return 0
}
# 지금 main의 명령과 시제품을 한 작업 안에서 번갈아 잰다: against <앱> <상황> <회> [더 넘길 것]
against() {
  echo "=== installed: $*, in ${WORK:-work}"
  fast="$GITHUB_WORKSPACE"; [ -n "$x" ] && fast=$(cygpath -m "$fast")
  measure "$1" "$2" "$3" --command main="$main" --command fast="$fast"
}
# 처음 실행의 모양만 다른 시제품 셋을 만든다(server/Shape.cs): 지금까지의 것(straight), 먼저 답하고 배우는 것은 뒤에 하는 것(later), 거기에 빌드하는 동안 작은 앱을 판정해 데워 두는 것(early).
shaped() {
  for one in straight later early; do
    at="$RUNNER_TEMP/$one"
    git worktree add -q --detach "$at" HEAD && (cd "$at" && git apply --whitespace=nowarn src/engine/benchmarks/fast-fresh/engine.patch) || return 1
    cp -r "$GITHUB_WORKSPACE/src/collab/src/kept" "$GITHUB_WORKSPACE/src/collab/src/shim" "$at/src/collab/src/" || return 1
    case $one in early) echo "later early";; *) echo $one;; esac > "$at/src/collab/src/kept/shape.txt"
  done
}
# property마다 새 프로세스를 셋씩 띄워 판정하는 정식 명령(#246, 68f3583). 아직 명령줄로 켤 수 없어 켜는 자리만 바꾼 사본을 쓴다.
canonical() {
  at="$RUNNER_TEMP/fresh246"
  git worktree add -q --detach "$at" 68f3583 && sed -i 's/options.ByRejection ? Ask : null/Ask/' "$at/src/collab/src/TestCommand.cs" && git -C "$at" diff | grep "^[-+] "
}
# 처음 실행을 번갈아 잰다: firsts <앱> <회> <명령의 폴더 이름>… 재는 도구가 dotnet test만 돌린 시간도 함께 잰다.
firsts() {
  echo "=== the first run: $*"
  local apps="$1" rounds="$2" some=() at one; shift 2
  for one in "$@"; do at="$RUNNER_TEMP/$one"; [ -n "$x" ] && at=$(cygpath -m "$at"); some+=(--command "$one=$at"); done
  measure "$apps" first "$rounds" "${some[@]}"
}
# 시제품이 말하는, 처음 실행의 단계마다의 때: stages <앱>…
stages() {
  local app one i here
  for app in "$@"; do
    here="$RUNNER_TEMP/work/stages/$app"; mkdir -p "$here" && cp -r "tool/new/$app/app" "tool/new/$app/proofmark" "$here/" || return 1
    for i in 1 2 3; do for one in "straight" "later" "later early"; do
      (cd "$here/app/tests/App.Tests" && rm -rf bin obj ../../src/App/bin ../../src/App/obj && KEPT_SHAPE="$one" KEPT_PROGRAM="$kept" "$ours" test --times 2>&1 > /dev/null | grep "^first\|^judged\|^from" | cut -c1-900 | sed "s/^/$app, $one: /"; KEPT_SHAPE="$one" KEPT_PROGRAM="$kept" "$ours" stop)
    done; done
  done
}
# 기본 사례 수(PropertyOptions.DefaultExamples)만 다른 시제품을 수마다 하나씩 만든다: twos <수>…
twos() {
  local n at from
  for n in "$@"; do
    at="$RUNNER_TEMP/cases$n"; from=$SECONDS
    git worktree add -q --detach "$at" HEAD && (cd "$at" && git apply --whitespace=nowarn src/engine/benchmarks/fast-fresh/engine.patch) || return 1
    sed -i "s/int DefaultExamples = 100;/int DefaultExamples = $n;/" "$at/src/engine/src/Prop.cs" && grep -n "int DefaultExamples" "$at/src/engine/src/Prop.cs" || return 1
    # 공개된 상수가 바뀌면 llms.txt도 달라져 빌드가 막는다(PML001). 그 빌드가 알려 주는 명령으로 다시 만든다.
    (cd "$at" && dotnet build src/engine/src/Proofmark.csproj -p:UpdateLlmsTxt=true -v q -nologo -clp:NoSummary && git diff -U0 -- src/engine/src/llms.txt src/engine/src/public-api.txt | grep "^[-+]") || [ $n = 100 ] || return 1
    cp -r "$GITHUB_WORKSPACE/src/collab/src/kept" "$GITHUB_WORKSPACE/src/collab/src/shim" "$at/src/collab/src/" || return 1
    echo "the copy with $n examples took $((SECONDS - from)) s"
  done
}
# main(사례 100개 그대로)과 시제품을 여러 이름으로 한 작업 안에서 번갈아 잰다: five <앱> <상황> <회> <이름>…
# 이름의 뒤에 붙은 수는 기본 사례 수다. 앞의 글자는 f면 사례마다 새로 만들던 것을 다시 쓰는 판(lean), old면 쓰지 않는 판, one이면 켜 둔 프로세스가 넷이 아니라 하나인 lean이다. 소스는 사례 수마다 하나이고, 나머지는 켜 둔 프로그램이 제가 설치된
# 자리의 이름을 보고 고른다. 정말 그렇게 돌았는지는 켜 둔 프로세스가 답에 실은 것으로 본다(told.py): 다르면 실패다.
# plain이면 처음 빌드를 지금까지처럼 dotnet build에 맡기고(MSBuild와 컴파일러 서버가 남는다), once면 아무것도 켜 두지 않고 명령 하나 안에서만 프로세스를 나눠 쓴다.
# once의 빌드: once500과 once100은 지금의 명령처럼 .NET의 빌드 서버를 쓰고 남기고, onceu는 쓰지도 남기지도 않는다. 모두 lean은 끈다. 열마다 제 서버를 가지므로 main도 이 판도 저마다 제 앞 실행이 남긴 것을 쓰고, 처음 실행에는 아무것도 없다.
export KEPT_NAMED="old100:KEPT_LEAN=0;old500:KEPT_LEAN=0;one500:KEPT_COUNT=1;plain500:KEPT_BUILD=plain$(for n in once500:plain once100:plain oncer500:plain oncej500:plain onceu500:unshared; do printf ";%s:KEPT_ONCE=1;%s:KEPT_LEAN=0;%s:KEPT_BUILD=%s" ${n%:*} ${n%:*} ${n%:*} ${n#*:}; done);oncer500:KEPT_AHEAD=read;oncej500:KEPT_AHEAD=judge"
# oncer와 oncej는 once500과 같고, 빌드하는 동안 앞의 DLL로 미리 읽고 고르고 띄운다(r). j는 한 번 돌려 보기까지 한다. 답은 둘 다 빌드가 끝난 뒤에 돌린 것이다.
# 한 사람이 폴더 여럿을 함께 쓸 때의 메모리와 시간: together <앱들> <이름=앱,앱…;…> <회>
together() { SPEED_GROUPS="$2" five "$1" again,edit,edit-test "$3" plain500 f500 one500 once500; }
five() {
  echo "=== five: $*"
  local apps="$1" situations="$2" rounds="$3" some=(--command main="$main") one at; shift 3
  for one in "$@"; do at="$RUNNER_TEMP/cases${one//[a-z]/}"; [ -n "$x" ] && at=$(cygpath -m "$at"); some+=(--command "$one=$at"); done
  export KEPT_LOG="$RUNNER_TEMP/kept-log.txt" KEPT_LEAN=1; [ -n "$x" ] && KEPT_LOG=$(cygpath -m "$KEPT_LOG"); : > "$KEPT_LOG"
  measure "$apps" "$situations" "$rounds" "${some[@]}"
  $python -X utf8 told.py "$KEPT_LOG" || lost "told $apps $situations"
}
# 설치한 시제품의 사례 100개와 500개를 번갈아 잰다: both <앱> <상황> <회>
both() {
  echo "=== 100 and 500 cases, installed: $*"
  local some=() at
  for n in 100 500; do at="$RUNNER_TEMP/cases$n"; [ -n "$x" ] && at=$(cygpath -m "$at"); some+=(--command "cases$n=$at"); done
  measure "$1" "$2" "$3" "${some[@]}"
}
# property마다 새 프로세스를 셋씩 띄우는 main의 코드(c63243a)와, 그 엔진으로 빌드한 같은 앱
others() {
  other="$RUNNER_TEMP/judge246"
  if [ -n "$COLD_JUDGE" ]; then other="$RUNNER_TEMP/small-beside"; else git worktree add -q --detach "$other" c63243a || return 1; fi
  export SPEED_AT="$speed/src/collab/benchmarks/speed"; [ -n "$x" ] && { other=$(cygpath -m "$other"); SPEED_AT=$(cygpath -m "$SPEED_AT"); }
  $python -X utf8 cold.py build "$other" "$@"
}
# 작은 안: #374(72fe703) 위에, 함께 돌려도 되는 것만 한 프로세스에서 차례로 부르는 것을 더한 명령. 모양(TestCommand.Shape)마다 사본 하나.
smalls() {
  local one at
  $python -X utf8 sizes.py "$speed/src/collab/benchmarks/speed" && $python -X utf8 small-apps.py "$speed/src/collab/benchmarks/speed/Apps.cs" || return 1
  for one in "$@"; do
    at="$RUNNER_TEMP/small-$one"
    git worktree add -q --detach "$at" 72fe703 && (cd "$at" && git apply --whitespace=nowarn "$GITHUB_WORKSPACE/src/engine/benchmarks/fast-fresh/small.patch") \
      && sed -i "s/const string Shape = \"after\"/const string Shape = \"${one/rounds/beside}\"/" "$at/src/collab/src/TestCommand.cs" && grep -n "const string Shape" "$at/src/collab/src/TestCommand.cs" || return 1
    [ "$one" != rounds ] || { sed -i 's/GetEnvironmentVariable("SMALL_RELOAD") ?? ""/GetEnvironmentVariable("SMALL_RELOAD") ?? "rounds"/' "$at/src/collab/src/FreshHost.cs" && grep -n '?? "rounds"' "$at/src/collab/src/FreshHost.cs"; } || return 1
  done
}
# main과 작은 안의 두 모양을 번갈아 잰다: small <앱> <상황> <회>
small() {
  echo "=== small: $*"
  local some=(--command main="$main") one at
  for one in ${SMALL_SHAPES:-after beside}; do at="$RUNNER_TEMP/small-$one"; [ -n "$x" ] && at=$(cygpath -m "$at"); some+=(--command "$one=$at"); done
  measure "$1" "$2" "$3" "${some[@]}"
}
# 지금 명령이 하던 것이 모양마다 남는가: 보통 테스트의 실패, 증거와 봉인, red 기록, 반례, 넘긴 인자. 프레임워크마다의 거르기도 본다.
parity() {
  local at="$RUNNER_TEMP/small-beside" one; [ -n "$x" ] && at=$(cygpath -m "$at")
  export SPEED_AT="$speed/src/collab/benchmarks/speed"; [ -n "$x" ] && SPEED_AT=$(cygpath -m "$SPEED_AT")
  dotnet build "$at/src/collab/src/Proofmark.Cli.csproj" -c Debug -v q -nologo && NO_EARLY=1 COLD_JUDGE=mid $python -X utf8 cold.py build "$at" tool-weak tool-h200 || { lost "parity build"; return; }
  for one in weak h200; do $python -X utf8 parity.py "$at/src/collab/src/bin/Debug/net11.0/Proofmark.Cli.dll" tool/old/$one $one || lost "parity $one"; done
  $python -X utf8 filters.py "$at/src/collab/src/bin/Debug/net11.0/Proofmark.Cli.dll" "$at/src/engine/" || lost "filters"
}
# 재는 앱의 제품과 property에 적힌, 고칠 수 있는 셈
sum='price \* quantity \+ [0-9]+|[0-9]+ \+ quantity \* price'
# 켠 뒤 첫 부름들: 앱마다 다섯 번 새로 켜서, 켤 때마다 첫 다시와 첫 고침(제품 메서드, 테스트 메서드)을 저마다 잰다. 답을 쓴 뒤 스스로 되풀이해 보는 연습을 끈 것과 켠 것을 견준다.
begins() {
  local app at top one here="$PWD"; [ -n "$x" ] && here=$(cygpath -m "$here")
  cp client/Calls/project.xml client/Calls/Calls.csproj && dotnet build client/Calls -c Release -o client/out/calls -v q || return 1
  mkdir -p "$RUNNER_TEMP/work/starts"
  for app in "$@"; do
    cp -r "tool/new/$app" "$RUNNER_TEMP/work/starts/" || return 1
    top="$RUNNER_TEMP/work/starts/$app/app"; [ -n "$x" ] && top=$(cygpath -m "$top"); at="$top/tests/App.Tests"
    dotnet restore "$at" -v q
    for one in 60 0; do
      # 연습을 끈 것은 쉰 뒤의 부름만 견준다. 곧바로 부르면 연습하기 앞이라 같다. 큰 앱은 켜는 데 오래 걸려 연습한 것만 잰다.
      [ $one = 60 ] || [ "$app" != p2000 ] || continue
      echo "=== starts: $app, asking itself $one times while at rest"
      ONLY="${ONLY:-$([ $one = 60 ] || echo rested)}" KEPT_PRACTICE=$one KEPT_PROGRAM="$kept" dotnet client/out/calls/Calls.dll firsts 5 "$at" "$here/client/out/installed/proofmark$x" "test --times" "$(grep -lE "$sum" "$top"/src/App/*.cs | head -1)" "$(grep -lE "$sum" "$at"/*.cs | head -1)" "$sum" | cut -c1-900
      [ "${PIPESTATUS[0]}" = 0 ] || lost "starts $app $one"
    done
  done
}
# 부른 때부터 끝까지를 몫으로 나눈다: split <앱> <켜 둘 프로세스의 수>…. 그 수로 새로 켜고, 바뀐 것 없이 다시(프로젝트 밖의 파일을 고친다), 제품의 메서드, 테스트의 메서드를 고친 뒤를 열다섯 번씩 부른다. 몫은 켜 둔 프로그램이 적은 것(--times)이다.
split() {
  local app="$1" at top here="$PWD" none="$RUNNER_TEMP/none.txt" n what; shift
  [ -f client/out/calls/Calls.dll ] || { cp client/Calls/project.xml client/Calls/Calls.csproj && dotnet build client/Calls -c Release -o client/out/calls -v q; } || { lost "split $app: Calls"; return; }
  top="$RUNNER_TEMP/work/split/$app/app"; [ -n "$x" ] && { top=$(cygpath -m "$top"); none=$(cygpath -m "$none"); }
  at="$top/tests/App.Tests"; echo "price * quantity + 1" > "$none"; dotnet restore "$at" -v q
  export KEPT_PROGRAM="$kept" SAY=all
  for n in "$@"; do
    export KEPT_COUNT=$n; echo "=== split: $app, $n processes, the first answer and a rest"
    dotnet client/out/calls/Calls.dll edits 1 9000 "$at" "$ours" "test --times" "$none" "$sum" | cut -c1-1200
    for what in "$none" "$(grep -lE "$sum" "$top"/src/App/*.cs | head -1)" "$(grep -lE "$sum" "$at"/*.cs | head -1)"; do
      echo "=== split: $app, $n processes, $(case "$what" in "$none") echo "again, nothing changed";; "$at"/*) echo "a test method edited";; *) echo "a product method edited";; esac)"
      dotnet client/out/calls/Calls.dll edits 15 1500 "$at" "$ours" "test --times" "$what" "$sum" | cut -c1-1200; [ "${PIPESTATUS[0]}" = 0 ] || lost "split $app $n $(basename "$what")"
    done
    memory; (cd "$at" && "$ours" stop)
  done
  unset KEPT_PROGRAM KEPT_COUNT SAY
}
# 앞 사례의 Drawer를 붙든 property가 main의 엔진에서 무엇을 보이는가: 반례, 재생 토큰, 예산.
held() {
  local at="$main/src/engine/"; [ -n "$x" ] && at=$(cygpath -m "$main")/src/engine/
  dotnet build "$at/gen/Proofmark.Generators.csproj" -c Release -v q -nologo && dotnet build "$at/src/Proofmark.csproj" -c Release -v q -nologo && dotnet build apps/held/tests/Probe.Tests -p:EngineAt="$at" -v q -nologo || return 1
  echo "=== held: the engine of main"; dotnet apps/held/tests/Probe.Tests/bin/Debug/net11.0/Probe.Tests.dll --output Detailed 2>&1 | grep -v "^ *at " | cut -c1-700; return 0
}
# 켜는 시간을 나눈다: 아무 일도 하지 않는 기계어 파일, 운영체제의 작은 프로그램, 우리 명령의 --version, 켜 둔 프로그램에 묻고 답을 다 쓸 때까지. 한 회 안에서 번갈아 부른다.
calls() {
  cd client && for p in Nothing Calls; do cp $p/project.xml $p/$p.csproj; done && dotnet publish Nothing -c Release -r $rid -o out/nothing -v q && dotnet build Calls -c Release -o out/calls -v q || return 1
  cd .. && here="$PWD"; [ -n "$x" ] && here=$(cygpath -m "$here")
  export KEPT_PROGRAM="$GITHUB_WORKSPACE/src/collab/src/kept/Proofmark.Cli.Tests.dll"; [ -n "$x" ] && KEPT_PROGRAM=$(cygpath -m "$KEPT_PROGRAM")
  ours="$here/client/out/installed/proofmark$x"; small=/usr/bin/true; [ -n "$x" ] && small=C:/Windows/System32/hostname.exe
  for app in p10 p200; do
    # 앱은 커밋이 있는 git 저장소 안에 둔다.
    mkdir -p "$RUNNER_TEMP/work/calls" && cp -r tool/new/$app "$RUNNER_TEMP/work/calls/" || return 1
    at="$RUNNER_TEMP/work/calls/$app/app"; [ -n "$x" ] && at=$(cygpath -m "$at"); top="$at"; at="$at/tests/App.Tests"
    dotnet restore "$at" -v q
    (cd "$at" && "$ours" test --times | tail -3)
    echo "=== calls: $app"
    dotnet client/out/calls/Calls.dll 200 20 "nothing=$at|$here/client/out/nothing/Nothing$x|" "two letters=$at|$here/client/out/nothing/Nothing$x|say" "a small program of the system=$at|$small|" "ours, only its version=$at|$ours|--version" "ours, test again=$at|$ours|test"
    (cd "$at" && for i in 1 2 3; do "$ours" test --times 2>&1 > /dev/null; done; "$ours" stop)
    # 켜자마자 잇는 고침들: 처음 몇 번은 고친 뒤의 길이 아직 데워지지 않았다. 제품의 메서드 30번, 테스트의 메서드 30번을 저마다 새로 켠 데서 잰다.
    for what in "$(grep -lE "$sum" "$top"/src/App/*.cs | head -1)" "$(grep -lE "$sum" "$at"/*.cs | head -1)"; do
      echo "=== edits: $app, $(basename "$what")"
      (cd "$at" && "$ours" test --times 2>&1 > /dev/null | tail -2 | cut -c1-600)
      dotnet client/out/calls/Calls.dll edits 30 300 "$at" "$ours" "test --times" "$what" "$sum" || lost "edits $app $what"
      (cd "$at" && "$ours" stop)
    done
  done
}
kept="$GITHUB_WORKSPACE/src/collab/src/kept/Proofmark.Cli.Tests.dll"; [ -n "$x" ] && kept=$(cygpath -m "$kept"); ours="$PWD/client/out/installed/proofmark$x"
tests=../../../collab/tests/Proofmark.Cli.Tests
if [ "$1" = build ]; then
  bash engine.sh && $python -X utf8 run.py build tools $apps || exit 1
  case "$group" in
    joined) client && base;;
    installed|installed-big|big|big-lean) installed && base;;
    together-*) installed && base && $python -X utf8 sizes.py "$speed/src/collab/benchmarks/speed" && twos 500;;
    whole|once-*|ahead-*) installed && base && $python -X utf8 sizes.py "$speed/src/collab/benchmarks/speed" && twos 100 500;;
    same) base && NO_EARLY=1 others $apps $tool;;
    small-libraries) $python -X utf8 run.py build libraries && base && smalls beside && NO_EARLY=1 COLD_JUDGE=mid others p10;;
    mid-rule) base && NO_EARLY=1 others $apps $tool;;
    mid-cost) $python -X utf8 run.py build libraries && $python -m pip install -q psutil && base && smalls beside && NO_EARLY=1 COLD_JUDGE=mid others p10 tool-h200 tool-p500;;
    mid-times) $python -m pip install -q psutil && base && smalls beside rounds && NO_EARLY=1 COLD_JUDGE=mid others p10 tool-p500;;
    mid-answers) $python -X utf8 run.py build libraries && base && smalls beside && NO_EARLY=1 COLD_JUDGE=mid others $apps $tool;;
    small-same) base && smalls beside && NO_EARLY=1 COLD_JUDGE=mid others $apps $tool;;
    small-whole) base && smalls after beside && NO_EARLY=1 COLD_JUDGE=mid others $apps $tool;;
    small-*) base && smalls after beside;;
    five|five-big) installed && base && $python -X utf8 sizes.py "$speed/src/collab/benchmarks/speed" && twos 100 500;;
    inputs) installed && base && $python -X utf8 sizes.py "$speed/src/collab/benchmarks/speed" && twos 100 500 1000 2000;;
    # 부르는 앱은 빌드하기 앞의 것을 옮겨 둔다.
    parts) installed && base && export SPEED_AT="$speed/src/collab/benchmarks/speed" && { [ -z "$x" ] || SPEED_AT=$(cygpath -m "$SPEED_AT"); } && $python -X utf8 cold.py write $tool && mkdir -p "$RUNNER_TEMP/work/split" && cp -r tool/new/p2000 tool/new/p200 "$RUNNER_TEMP/work/split/" \
      && $python -X utf8 run.py build $tool && for one in $tool; do dotnet build tool/new/${one#tool-}/edit/product/src/App/App.csproj -v q -nologo -clp:NoSummary || exit 1; done;;
    kept) installed && { [ "$group" != "$2" ] || base; };;
    first) installed && base && shaped && canonical && export SPEED_AT="$speed/src/collab/benchmarks/speed" && { [ -z "$x" ] || SPEED_AT=$(cygpath -m "$SPEED_AT"); } && $python -X utf8 cold.py write $tool;;
    starts|starts-big|calls) installed && base && export SPEED_AT="$speed/src/collab/benchmarks/speed" && { [ -z "$x" ] || SPEED_AT=$(cygpath -m "$SPEED_AT"); } && $python -X utf8 cold.py write $tool;;
    cold) base && NO_EARLY=1 others $apps $tool;;
    shares) base && NO_EARLY=1 others $tool;;
    cases) installed && base && twos 100 500 && NO_EARLY=1 others $tool;;
    answers) base && NO_EARLY=1 others $tool;;
    # 하나가 빌드되지 않아도 나머지는 잰다.
    plain) for one in $plain; do $python -X utf8 run.py build $one || echo "@@ not built: $one"; done;;
    holes) dotnet build $tests -v q -nologo -clp:NoSummary;;
    # 이어서 받을 고침들. 씨앗마다 다른 차례이고, 마지막에 모두 처음으로 되돌린다.
    chain) for seed in 1 2 3; do $python -X utf8 chain.py 100 $seed || exit 1; done;;
    overlap-*) for seed in 0 1 2 3 4; do $python -X utf8 chain.py 100 ${2#overlap-}$seed || exit 1; done;;
  esac
  exit
fi
case "$group" in
  times)
    go A=1 "folder N10 BIG"
    go KEPT_COUNT=1,2,4 TIMES=100 "times N10 BIG mstest"
    go KEPT_COUNT=1,4 TIMES=30 WARM=20 "times B2000"
    go MOST=8 "micro micro"
    go MOST=2 "micro N10 BIG"
    go A=1 "distinct N10 BIG mstest micro";;
  settings)
    # 런타임의 설정을 하나씩 바꾼다. 견줄 바탕은 PGO만 끈 것이다.
    for one in "" "DOTNET_TieredPGO=1" "DOTNET_TC_CallCountingDelayMs=0" "DOTNET_TC_CallCountingDelayMs=0;DOTNET_TieredPGO=1" "DOTNET_TieredCompilation=0" "DOTNET_GCgen0size=4000000" "DOTNET_TC_CallCountingDelayMs=0;DOTNET_GCgen0size=4000000"; do
      go "KEPT_ENV=$one" KEPT_COUNT=1,4 TIMES=100 "times N10 BIG"
      go "KEPT_ENV=$one" KEPT_COUNT=1 WARM=0 TIMES=5 "times N10 BIG"
    done
    go KEPT_TIDY=1 KEPT_ENV=DOTNET_GCgen0size=4000000 KEPT_COUNT=1,4 TIMES=100 "times N10 BIG";;
  joined)
    # 설치한 명령을 부른 때부터 답을 다 쓰고 끝난 때까지.
    export CLIENT="$PWD/client/tools/tryshim$x" NOTHING="$PWD/client/out/nothing/Nothing$x"; [ -n "$x" ] && { CLIENT=$(cygpath -m "$CLIENT"); NOTHING=$(cygpath -m "$NOTHING"); }
    # 기계마다 빠르기가 다르므로 main의 명령을 우리 것의 앞, 가운데, 뒤에 재어 이 작업 안에서만 견준다.
    main before
    go KEPT_COUNT=1 TIMES=200 "joined p10 p200 N10 BIG"
    main between
    go KEPT_COUNT=2,4 TIMES=200 "joined p10 p200 N10 BIG"
    main after;;
  whole) whole || exit 1;;
  # 새 기준의 크기: property 100, 500, 1,000, 2,000개. 시간과 함께 메모리를 프로그램의 종류마다(@@MEM), 켜 둔 프로세스가 스스로 답한 것(@@TOLD)을 적는다.
  five)
    five p100 again,edit,edit-test 5 f100 f500 old100 old500 one500
    five p500 again,edit,edit-test 5 f100 f500 old100 old500 one500
    five p100,p500 first 3 f100 f500;;
  # property 200개에서 입력(사례)의 수만 바꾼다. 켜 둔 프로세스는 넷이고 모두 lean이다.
  inputs) five p200 again,edit,edit-test 5 f100 f500 f1000 f2000;;
  # 폴더 하나씩과, 크기가 다른 폴더 넷을 한꺼번에.
  together-mix) together p100,p500,p1000,p2000 "mix=p100,p500,p1000,p2000;p100=p100;p500=p500;p1000=p1000;p2000=p2000" 3;;
  # 같은 앱의 사본 넷(저마다의 폴더에서 일하는 에이전트 넷)과 하나. 처음 실행은 켜 둔 것이 없는 데서 세 번.
  together-same)
    together p500 "same=p500,p500,p500,p500;p500=p500" 5
    five p100,p500 first 3 f500 once500;;
  # 켜 두지 않고 명령 하나 안에서만 프로세스를 나눠 쓰는 판을 main과 번갈아.
  once-p100) five p100 first,again,edit,edit-test 5 once500 once100 onceu500;;
  ahead-*) five ${group#ahead-} first,again,edit,edit-test 5 once500 oncer500 oncej500;;
  once-*) five ${group#once-} first,again,edit,edit-test 5 once500 once100;;
  small-whole)
    # 재는 모양 그대로 한 번 끝까지: 모든 앱과 사본. 답도 견준다.
    COLD_JUDGE=mid $python -X utf8 cold.py small tool-weak tool-p200 mstest || lost "answers"
    small p100,p500,p1000,p2000,h200,h500,s1,s5,s10 first,again,edit,edit-test 1
    small h200,h500 edit-plain 1;;
  small-same) for again in 1 2; do COLD_JUDGE=mid $python -X utf8 cold.py small tool-weak tool-p200 tool-mixed N10 p10 mstest xunit nunit tunit shapes state leaks seeds weak10 time clocks effects pweak unseen odd chance || lost "answers $again"; done;;
  small-parity) parity;;
  # 정적 상태를 property마다 새로 얻는 두 방법의 답을 새 프로세스의 답과 견준다: 새로 싣는 문맥, 그리고 정적 생성자를 다시 돌리되 도는 때가 답을 바꿀 수 있는 것은 새 프로세스로 보내기.
  mid-answers)
    COLD_JUDGE=mid $python -X utf8 cold.py small $tool $apps || lost "answers together"
    told="$RUNNER_TEMP/told"; [ -n "$x" ] && told=$(cygpath -m "$told"); mkdir -p "$told"
    for how in rounds rounds each; do echo "=== $how"; SMALL_RELOAD=$how SMALL_TOLD="$told" COLD_JUDGE=mid $python -X utf8 cold.py small $tool $apps || lost "answers with new load contexts, $how"; done
    sort "$told"/*.txt | tail -60
    # 부딪힘을 무시하고 모두 함께 돌린 판. 여기서 다르게 나오지 않는 사례는 아무것도 시험하지 않는 것이다.
    echo "=== blind, must differ"; SMALL_RELOAD=blind COLD_JUDGE=mid $python -X utf8 cold.py small restarts shapes state && lost "blind runs did not differ"
    SMALL="after/cold/mid/bin/Debug/net11.0/Proofmark.Cli.Tests.dll" $python -X utf8 run.py libraries || lost "libraries";;
  mid-times)
    SMALL_SHAPES="beside rounds" small p500,o31,g31,s31,h500 first,again,edit,edit-test 5
    at="$RUNNER_TEMP/small-beside"; [ -n "$x" ] && at=$(cygpath -m "$at"); cli="$at/src/collab/src/bin/Debug/net11.0/Proofmark.Cli.dll"
    copies="$RUNNER_TEMP/work/parity"; [ -n "$x" ] && copies=$(cygpath -m "$copies")
    $python -X utf8 parity.py "$cli" tool/old/p500 p500 normal || lost "parity p500"
    $python -X utf8 runs.py "$cli" "$copies/p500/normal/beside" reload || lost "reload p500";;
  mid-rule) for again in 1 2; do go KEPT_ALONE=1 TIMES=1 OTHERS=1 COUNTS=4 "@cold $tool $apps"; done;;
  mid-cost)
    at="$RUNNER_TEMP/small-beside"; [ -n "$x" ] && at=$(cygpath -m "$at"); cli="$at/src/collab/src/bin/Debug/net11.0/Proofmark.Cli.dll"
    copies="$RUNNER_TEMP/work/parity"; [ -n "$x" ] && copies=$(cygpath -m "$copies")
    for one in h200 p500; do
      $python -X utf8 parity.py "$cli" tool/old/$one $one normal || lost "parity $one"
      $python -X utf8 runs.py "$cli" "$copies/$one/normal/beside" reload || lost "reload $one"
    done
    for one in launch memory; do $python -X utf8 runs.py "$cli" "$copies/h200/normal/beside" $one || lost "$one"; done
    bash first-local.sh || lost "first"
    SMALL="after/cold/mid/bin/Debug/net11.0/Proofmark.Cli.Tests.dll" $python -X utf8 run.py libraries || lost "libraries";;
  # 진짜 라이브러리의 공개 메서드 가운데 바뀔 수 있는 정적 상태에 닿는 것
  small-libraries) SMALL="after/cold/mid/bin/Debug/net11.0/Proofmark.Cli.Tests.dll" $python -X utf8 run.py libraries || lost "libraries";;
  small-h*) small ${group#small-} first,again,edit,edit-test,edit-plain 5;;
  small-*) small ${group#small-} first,again,edit,edit-test 5;;
  # 그 판의 답과, main의 코드로 property마다 새 프로세스를 띄운 답을 property마다, 틀린 코드마다 견준다.
  same)
    # 켜 두지 않는 판이 실제로 내는 답이다: 함께 돌릴 수 없다고 본 것은 이 판도 새 프로세스에서 답한다(KEPT_ALONE=1). 우연히 달라진 것을 가르려고 두 번 한다.
    for again in 1 2; do go KEPT_ALONE=1 TIMES=1 OTHERS=1 COUNTS=4 "@cold tool-weak tool-p200 tool-mixed N10 p10 mstest xunit nunit tunit shapes state leaks seeds weak10 time clocks effects pweak unseen odd chance"; done;;
  five-big)
    five p2000 again,edit,edit-test 5 f100 f500 old100 old500 one500
    five p1000 again,edit,edit-test 5 f100 f500 old100 old500 one500
    five p2000,p1000 first 3 f100 f500;;
  # property 2,000개. 재지 못하면 거기서 끝낸다.
  big) against p2000 again,edit,edit-test 5; [ ${#bad[@]} = 0 ] || exit 1; against p2000 start,again 5;;
  # 사례마다 새로 만들던 것을 다시 쓰는 판(lean). 답이 같은지는 alone과 cases가 본다.
  big-lean) KEPT_LEAN=1 against p2000 again,edit,edit-test 5; [ ${#bad[@]} = 0 ] || exit 1; KEPT_LEAN=1 against p10,p200,mixed again 9;;
  parts)
    # 큰 앱의 판정에서 시간이 어디서 나는가: 켜 둘 프로세스 1, 2, 4개, 사례마다 새로 만들던 것을 다시 쓰는 것의 끔과 켬.
    go KEPT_LEAN=0 KEPT_COUNT=1,2,4 TIMES=15 WARM=20 "times tool-p2000"
    [ ${#bad[@]} = 0 ] || exit 1
    split p2000 1 2 4
    # 답하는 동안 시키는 쪽을 켜 둔 프로세스들보다 먼저 돌게 하는 것의 끔, 부른 스레드만, 프로세스 전체. Windows에서만 다르다.
    if [ -n "$x" ]; then
      for one in 0 thread process process thread 0; do go KEPT_RISE=$one KEPT_COUNT=4 TIMES=15 WARM=20 "times tool-p2000 tool-p200"; done
      echo "=== split without the raise"; export KEPT_RISE=0; split p2000 4; echo "=== split with only the caller raised"; export KEPT_RISE=thread; split p2000 4; unset KEPT_RISE
    fi
    for one in "KEPT_LEAN=1" "KEPT_LEAN=1" "KEPT_LEAN=0"; do go $one KEPT_COUNT=1,2,4 TIMES=15 WARM=20 "times tool-p2000 tool-p200"; done
    split p200 1 4;;
  installed)
    # 틀린 판정이 있는지부터 본다.
    against weak again,edit,edit-test 5
    # 같은 고침을 두 번 재지 않으므로 고치는 상황은 8회까지만 된다. start는 켜지는 시간만이다.
    against p10,mixed start,again 15
    against p10,mixed edit,edit-test 8
    against mixed edit-plain 8
    # .gitignore가 없는 저장소에서
    WORK=bare against p10 again,edit,edit-test 5;;
  installed-big)
    # 사례마다 새로 만들던 것을 다시 쓰는 판(lean)이 먼저다. 그다음이 지금 방식이다.
    for lean in 1 0; do
      echo "=== KEPT_LEAN=$lean"; export KEPT_LEAN=$lean
      against p2000 again,edit,edit-test 5; [ ${#bad[@]} = 0 ] || exit 1
      against p200 again,edit,edit-test 8
    done
    KEPT_LEAN=1 against p200 start,again 15;;
  calls)
    calls || lost "calls";;
  kept)
    # 재는 모양 그대로 한 번 끝까지: 답이 모두 맞는가, 이어서 고쳐도 맞는가.
    KEPT_PROGRAM="$kept" bash answers.sh "$ours" quick || lost "quick"
    KEPT_PROGRAM="$kept" bash answers.sh "$ours" edits || lost "edits"
    # 폴더 밖과 링크 너머의 소스를 고친 것(심볼릭 링크까지)
    KEPT_PROGRAM="$kept" bash outside.sh "$ours" || lost "outside"
    # 처음 물은 때, 빌드하거나 배우는 동안 고친 것
    KEPT_PROGRAM="$kept" bash between.sh "$ours" || lost "between"
    # 앞 사례의 Drawer를 붙든 property가 지금 엔진에서 보이는 것. 떨어지게 만든 property들이라 종료 코드는 보지 않는다.
    [ "$group" != "$2" ] || held || lost "held";;
  alone)
    # 답을 적지 못하고 끝나는 길: 약한 것이 하나도 증명되지 않는가. 번호를 붙이기 전의 판(1a2020d)에서도 이 함정들은 걸리지 않았으므로, 걸리는지를 보는 자리는 두지 않는다.
    go TIMES=20 SAY=1 "alone endings shapes"
    go KEPT_LEAN=1 TIMES=5 SAY=1 "alone shapes"
    # 우연에 닿는 것을 새 프로세스의 길까지 넣어 20번. 규칙을 끄면 걸리는가.
    go TRAP=1 KEPT_STRICT=0 TIMES=20 "alone seeds"
    go TIMES=20 SAY=1 "alone seeds chance leaks unseen"
    go TIMES=5 SAY=1 "alone state time clocks effects pweak weak10 mstest xunit nunit tunit odd"
    # 단언이 아닌 예외로 끝난 사례의 흔한 정도
    go A=1 "passed N10 example mstest xunit nunit tunit clocks effects time state leaks seeds chance shapes weak10 pweak odd oddest throws nulls";;
  overlapped)
    # 컴파일하는 동안 고친 메서드에 닿지 않는 property를 먼저 돌린다.
    KEPT_OVERLAP=1 against p10,p200 edit,edit-test 8
    KEPT_OVERLAP=1 KEPT_COUNT=1 against p200 edit,edit-test 8;;
  starts)
    # 켠 뒤 첫 부름. 100배의 목표에 넣을지 정할 값이라 따로 가장 먼저 본다.
    begins p10 mixed || lost "starts";;
  starts-big)
    begins p200 || lost "starts p200"
    ONLY=rested begins p2000 || lost "starts p2000";;
  first)
    # 켜 둔 것이 하나도 없는 때의 명령 전체. 부른 때부터 판정이 나온 때와 명령이 끝난 때를 main, 시제품의 세 모양, #246의 정식 명령에서 번갈아 잰다.
    firsts p10,mixed 5 main straight later early fresh246
    firsts p200 5 main straight later early
    firsts p200 1 main later fresh246
    firsts p2000 2 main straight later early
    stages p10 mixed p200 p2000 || lost "stages"
    firsts p2000 1 main fresh246;;
  cold)
    # 두 방법의 판정이 property마다, 틀린 코드마다 같은가.
    go TIMES=1 OTHERS=1 COUNTS=1 "@cold tool-weak N10 mstest xunit nunit tunit shapes state leaks seeds weak10 time clocks effects pweak unseen odd chance"
    # 새 프로세스로 보내는 것까지 시제품이 새 프로세스에서 판정하면 그것들도 같은가.
    go KEPT_ALONE=1 TIMES=1 OTHERS=1 COUNTS=1 "@cold pweak shapes leaks seeds unseen"
    # 곧장 부르는 메서드만 틀린 코드로만 증명되던 맞는 property가 있는가: 앞의 모양과 새 모양의 답을 property마다 적는다.
    for one in "KEPT_BOTH=0" "KEPT_ODD=0" "A=1"; do go $one TIMES=1 "each mstest xunit nunit tunit shapes state leaks seeds weak10 time clocks effects pweak odd oddest"; done
    TIMES=1 $python -X utf8 run.py each odd > each-odd.txt 2>&1; $python -X utf8 match.py each-odd.txt odd/table.txt
    # 단언이 아닌 예외로 끝난 사례에서 멈출 때와 지나칠 때의 답을, 씨앗 20개에서 견준다.
    all="odd oddest mstest xunit nunit tunit shapes state leaks seeds weak10 time clocks effects pweak unseen"
    go SEEDS=20 "spread $all"
    # 엉뚱한 답이 떨어뜨린 사례를 늘 다시 확인하는 것과, 첫 사례면 건너뛰는 것. 코드 하나로 내는 것과 사례마다 다른 코드로 내는 것.
    go WHAT=confirm SEEDS=20 "spread $all"
    go WHAT=salt SEEDS=20 "spread $all"
    # 사례 하나가 거부될 확률
    go CASES=3000 "rates odd oddest weak10 pweak shapes mstest xunit nunit tunit time";;
  shares)
    # 규칙마다의 시간: 앞의 모양(KEPT_BOTH=0), 두 기본 stub만, 빈 값이 아닌 답까지, 엉뚱한 답까지(하나도 거부하지 못했을 때만; 모두에게). 차례를 뒤집어 한 번 더 잰다.
    set -- "KEPT_BOTH=0" "KEPT_TOLD=0 KEPT_ODD=0" "KEPT_ODD=0" "A=1" "KEPT_ODD=all"
    for one in "$@" "$5" "$4" "$3" "$2" "$1"; do go $one KEPT_COUNT=1,4 TIMES=60 "times tool-p10 tool-p200 tool-mixed"; done
    for one in "$@" "$5" "$4" "$3" "$2" "$1"; do go $one KEPT_COUNT=4 TIMES=15 WARM=20 "times tool-p2000"; done
    # 기본 둘로 거부하지 못하는 것이 많은 앱에서 엉뚱한 답이 드는 시간. oddest는 property 200개 모두가 엉뚱한 답까지 간다: 가장 나쁜 때다. 첫 사례에서 떨어진 것도 다시 확인할 때와, 코드 하나로 낼 때도 견준다.
    set -- "KEPT_ODD=0" "KEPT_SALT=one" "KEPT_CONFIRM=always" "A=1"
    for one in "$@" "$4" "$3" "$2" "$1"; do go $one KEPT_COUNT=1,4 TIMES=60 "times oddest odd"; done
    # 단언이 아닌 예외로 끝난 사례를 지나치며 끝까지 찾는 것이 더 드는 시간. nulls는 두 기본 stub의 모든 사례가 빈 값(null)을 읽다 끝나는 property 200개다: 가장 나쁜 때다. throws에서는 빈 배열과 빈 사전과 빈 글을 읽다 .NET이 던지는 예외들이다. 예외 하나의 시간은 property마다의 시간을 예외의 수(200)로 나눈 것이다.
    go KEPT_COUNT=1 TIMES=20 "each nulls throws" > each-nulls.txt; awk '/^(##|===)/ { on = 0; print; next } /again 20:/ { on = 1 } on || !/^      /' each-nulls.txt
    for one in "KEPT_SKIP=0" "KEPT_SKIP=1" "KEPT_SKIP=1" "KEPT_SKIP=0"; do go $one KEPT_COUNT=1,4 TIMES=60 "times nulls throws odd"; done;;
  cases)
    # 설치한 명령에서 100개와 500개를 번갈아. 끝난 때로 견준다.
    both p10,p200,weak,mixed start,again 11
    both p10,p200,weak,mixed edit,edit-test 8
    both p2000 again,edit,edit-test 7
    both p10,p200,weak,mixed,p2000 first 3
    # 늘어나는 몫: 원래 코드로 끝까지, 틀린 코드에서 떨어지는 사례를 찾는 것, 다시 확인하는 것
    for one in 100 500 500 100; do go KEPT_CASES=$one KEPT_COUNT=1,4 TIMES=40 "times tool-p10 tool-p200 tool-mixed tool-weak odd oddest"; done
    for one in 100 500 500 100; do go KEPT_CASES=$one KEPT_COUNT=1,4 TIMES=9 WARM=12 "times tool-p2000 nulls"; done
    # 줄이는 방법 하나(재기만 한다): 사례마다 새로 만들던 것을 다시 쓴다. 답이 같은지는 answers가 본다.
    for one in "KEPT_LEAN=0" "KEPT_LEAN=1" "KEPT_LEAN=1" "KEPT_LEAN=0"; do for n in 500 100; do go $one KEPT_CASES=$n KEPT_COUNT=1,4 TIMES=40 "times tool-p10 tool-p200 tool-mixed"; go $one KEPT_CASES=$n KEPT_COUNT=4 TIMES=9 WARM=12 "times tool-p2000"; done; done
    # 사례 하나가 0.1ms(10개), 1ms(2개)쯤인 property가 싼 것 200개에 섞였을 때
    for one in 100 500 500 100; do go KEPT_CASES=$one KEPT_COUNT=1,4 TIMES=5 WARM=5 "times dear01 dear1"; done
    go KEPT_CASES=500 KEPT_COUNT=1 TIMES=1 "each dear01 dear1" > each-dear.txt; grep "^##\|^===\|S_Dear\|@@" each-dear.txt;;
  answers)
    # 사례가 100개일 때와 500개일 때, 사례마다 새로 만들 때와 다시 쓸 때의 답을 씨앗 20개에서 property마다 견준다.
    go WHAT=cases SEEDS=20 "spread tool-weak N10 odd oddest nulls mstest xunit nunit tunit shapes state leaks seeds weak10 effects pweak"
    go WHAT=cases SEEDS=3 "spread time clocks"
    go WHAT=lean SEEDS=20 "spread tool-weak N10 odd oddest nulls mstest xunit nunit tunit shapes state leaks seeds weak10 effects pweak"
    go WHAT=lean SEEDS=3 "spread time clocks";;
  thrown)
    # 예외로 끝난 사례를 지나치는 시간을 줄이는 두 방법: 형식을 한 번만 가리는 것(type), 모든 사례가 그렇게 끝난다는 것을 본문에서 보였으면 한 사례만 도는 것(site). 답이 모두 같은지부터 본다.
    go WHAT=thrown SEEDS=20 "spread nulls throws odd oddest mstest xunit nunit tunit shapes state leaks seeds weak10 time clocks effects pweak unseen N10"
    for one in "" type site site type ""; do go KEPT_THROWN=$one KEPT_COUNT=1,4 TIMES=40 "times nulls throws odd BIG"; done
    for one in "" type site; do go KEPT_THROWN=$one KEPT_CASES=500 KEPT_COUNT=1,4 TIMES=15 WARM=20 "times nulls throws"; done;;
  kinds)
    # 돌리지 않고 센다. 해시와 늘어서는 차례는 새 프로세스 100개에서 견준다.
    go A=1 "kinds ${apps#orders libraries }"
    go A=1 "seeds"
    go A=1 "libraries";;
  plain)
    for one in $plain; do go TIMES=200 "plain $one"; done
    # 보통 테스트를 고르지 않을 때의 시간
    for one in $plain; do go KEPT_PLAIN=0 TIMES=200 "plain $one"; done;;
  rules)
    # 규칙과 시험을 쓰는 데 넘길 자료: 늘어서는 차례, 형식마다의 해시, 허락한 멤버 모두. 기록에 파일째 적는다.
    export RULES_OUT="$PWD/rules-out"; [ -n "$x" ] && RULES_OUT=$(cygpath -m "$RULES_OUT"); mkdir -p "$RULES_OUT"
    go TIMES=100 "orders"
    go TIMES=100 "sweep"
    go A=1 "seeds"
    go A=1 "libraries"
    dotnet --list-runtimes; $python -c "import platform; print(platform.platform())"
    for file in orders hashes members; do echo "@@FILE $file.tsv"; cat "$RULES_OUT/$file.tsv"; echo "@@END"; done;;
  again)
    # 떨어진 사례 하나만 되풀이할 때, 부를 때마다 달라지는 값에 기대는 약한 property가 거짓으로 증명되는 수
    go TIMES=100000 PAIRS=1,2,4,8,20 "chance chance"
    # 한 번만 정하고 되돌리지 않는 값(new Random으로 채운 읽기 전용 정적 값): 정적 필드가 두 코드에 하나일 때와 따로일 때. 새 프로세스마다 값이 다르다.
    go STARTS=60 TIMES=20 PAIRS=20 "chance chance"
    go KEPT_APART=1 STARTS=60 TIMES=20 PAIRS=20 "chance chance"
    # 한 번 부르는 데 1초쯤 걸리는 property. 되풀이의 모양마다
    for one in only upto whole; do go KEPT_AGAIN=$one KEPT_PAIRS=20 KEPT_LONGEST=900000 KEPT_COUNT=1 TIMES=1 "each costly"; done
    go KEPT_AGAIN=only KEPT_PAIRS=1 KEPT_LONGEST=900000 KEPT_COUNT=1 TIMES=1 "each costly"
    # 모두에게 쓰면
    for one in "only 1" "only 20" "upto 20" "upto 20" "only 20" "only 1"; do set -- $one; go KEPT_AGAIN=$1 KEPT_CHANCY=all KEPT_PAIRS=$2 KEPT_COUNT=1 TIMES=100 "times N10 BIG"; done;;
  # 값의 해시가 프로세스마다 다른 형식을 GetHashCode의 IL로 가린 것이, 새 프로세스 100개에서 정말 물어본 것과 맞는가.
  hashes) go TIMES=100 "sweep";;
  libraries) go A=1 "libraries";;
  chance)
    # 부를 때마다 달라지는 값에 기대는 약한 property를 한 프로세스에서 십만 번씩 판정한다. 되풀이의 수마다 거짓으로 증명된 수를 센다.
    go TIMES=100000 PAIRS=1,2,4,8,20 "chance chance"
    # 모든 property가 되풀이해야 하는 것이면 다시 돌릴 때 얼마나 더 드는가. 차례를 바꿔 두 번씩 잰다.
    for one in 1 8 20 20 8 1; do go KEPT_CHANCY=all KEPT_PAIRS=$one KEPT_COUNT=1 TIMES=100 "times N10 BIG"; done;;
  costs)
    go A=1 "scanned N10"
    # 켜 둔 런타임은 읽어 둔 Debug 어셈블리를 고칠 수 있게 띄운다. 끄면 얼마나 빨라지는가. 차례를 바꿔 두 번씩 잰다.
    for one in DOTNET_MODIFIABLE_ASSEMBLIES=debug DOTNET_MODIFIABLE_ASSEMBLIES=none DOTNET_MODIFIABLE_ASSEMBLIES=none DOTNET_MODIFIABLE_ASSEMBLIES=debug; do go "KEPT_ENV=$one" TIMES=60 "times heavy heavyo N10"; done;;
  holes)
    HOLES_TOLD="$PWD/holes.txt" dotnet test --project $tests --no-build --output Detailed --filter "FullyQualifiedName~Kept_picks_before" 2>&1 | tail -40
    cat holes.txt;;
  chain)
    for seed in 1 2 3; do go A=1 "chain:apps/chain/steps-$seed.txt chain"; done
    go KEPT_LAY=0 "chain:apps/chain/steps-1.txt chain"
    head -30 apps/chain/steps-2.txt > apps/chain/steps-alone.txt
    go ALONE=1 "chain:apps/chain/steps-alone.txt chain";;
  overlap-*)
    # 고친 소스를 컴파일하는 동안 고친 메서드에 닿지 않는 property를 먼저 돌린다. 고침마다 새로 띄워 처음부터 모두 돌린 것과 견준다.
    for seed in 0 1 2 3 4; do go KEPT_OVERLAP=1 "chain:apps/chain/steps-${2#overlap-}$seed.txt chain"; done;;
  pick)
    # 이어 쓴 고르기가 처음부터 다시 고른 것과 같은가. 그다음에는 이어 고르기를 한 곳씩 망가뜨려, 이 시험이 그것을 찾아내는지 본다.
    go SEED=1 TIMES=1500 "repick N10 p200 mstest xunit nunit tunit shapes state leaks"
    go SEED=1 TIMES=500 "repick BIG"
    for one in 1 2 3 4 5 6 7 8; do go PICK_BREAK=$one SEED=1 TIMES=300 "repick mstest tunit shapes state leaks"; done
    # 틀린 값을 넣은 이미지를 읽는 데 더 드는 시간과, 이어 쓰지 않을 때의 시간
    for one in A=1 PICK_PLAIN=1 PICK_WHOLE=1; do go $one KEPT_COUNT=1 TIMES=60 "times N10 p200 BIG mstest"; done;;
  often-*) go TIMES=250 "often seeds";;
  verdicts-shapes) go TIMES=1000 "compare shapes"; go TIMES=300 "compare shapesr";;
  verdicts-leaks) go TIMES=1000 "compare leaks state seeds weak10";;
  verdicts-apps) go TIMES=1000 "compare mstest xunit nunit tunit time clocks effects N10"; go TIMES=1000 KEPT_COUNT=4 "compare mstest BIG";;
esac
[ ${#bad[@]} = 0 ] || { echo "@@ ${#bad[@]} of the parts FAILED:"; printf '@@   %s\n' "${bad[@]}"; exit 1; }
echo "끝"
