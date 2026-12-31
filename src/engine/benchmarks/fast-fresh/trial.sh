# trial.sh <build|run> <묶음>   GitHub의 러너에서 앱을 빌드하고 돌린다.
cd "$(dirname "$0")"; python="$(command -v python3 || command -v python)"
go() { echo "=== $*"; env "${@:1:$(($# - 1))}" bash -c "$python -X utf8 run.py ${!#}"; }
case "$2" in
  times) apps="N10 BIG B2000 mstest micro";;
  settings) apps="N10 BIG";;
  joined) apps="N10 BIG p10 p200";;
  hashes) apps="orders";;
  libraries) apps="libraries";;
  chance|again) apps="chance costly N10 BIG";;
  rules) apps="orders libraries";;
  kinds) apps="orders mstest xunit nunit tunit N10 BIG example clocks p10 p200 pweak time effects shapes state leaks seeds weak10 unseen";;
  pick) apps="N10 p200 BIG mstest xunit nunit tunit shapes state leaks";;
  often-*) apps="seeds";;
  verdicts-shapes) apps="shapes shapesr";;
  verdicts-leaks) apps="leaks state seeds weak10";;
  verdicts-apps) apps="mstest xunit nunit tunit time clocks effects N10 BIG";;
  chain|holes|installed) apps="";;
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
  git fetch -q --unshallow --tags origin '+refs/heads/*:refs/remotes/origin/*' && git worktree add -q --detach "$speed" de169fc && git worktree add -q --detach "$main" b122887e9c3a6168705b7207c567bf6acf26f68d && mkdir -p "$RUNNER_TEMP/work"
}
main() {
  echo "=== the command of main, $1"
  (cd "$speed" && dotnet run --project src/collab/benchmarks/speed -c Release -- run --command main="$main" --calls installed --apps p10,p200 --situations start,again,edit --rounds 5 --work "$RUNNER_TEMP/work") || echo "exit $?"
}
# 설치해서 부르는 모양: 켜 둘 프로그램과 시작 파일을 도구의 패키지에 넣는다. 재는 도구가 이 저장소를 폴더째로 받아 사용자처럼 만들고 설치한다.
installed() {
  export MSYS_NO_PATHCONV=1 MSYS2_ARG_CONV_EXCL='*'
  cli="$GITHUB_WORKSPACE/src/collab/src"; [ -n "$x" ] && cli=$(cygpath -m "$cli")
  cp client/Installed/project.xml client/Installed/Installed.csproj && dotnet publish client/Installed -c Release -r $rid -p:AssemblyName=proofmark -o client/out/installed -v q || return 1
  dotnet publish server/server.csproj -p:Optimize=true -o "$cli/kept" -v q && cp hook/bin/Debug/net11.0/FreshHook.dll "$cli/kept/" || return 1
  mkdir -p "$cli/shim" && cp client/out/installed/proofmark$x "$cli/shim/" && echo $rid > "$cli/shim/rid.txt" && ls -l "$cli/shim" "$cli/kept" && du -sh "$cli/kept"
}
# 지금 main의 명령과 시제품을 한 작업 안에서 번갈아 잰다: against <앱> <상황> <회> [더 넘길 것]
against() {
  echo "=== installed: $*"
  fast="$GITHUB_WORKSPACE"; [ -n "$x" ] && fast=$(cygpath -m "$fast")
  (cd "$speed" && dotnet run --project src/collab/benchmarks/speed -c Release -- run --command main="$main" --command fast="$fast" --calls installed --apps "$1" --situations "$2" --rounds "$3" --work "$RUNNER_TEMP/work") || echo "exit $?"
}
# 켜는 시간을 나눈다: 아무 일도 하지 않는 기계어 파일, 운영체제의 작은 프로그램, 우리 명령의 --version, 켜 둔 프로그램에 묻고 답을 다 쓸 때까지. 한 회 안에서 번갈아 부른다.
calls() {
  cd client && for p in Nothing Calls; do cp $p/project.xml $p/$p.csproj; done && dotnet publish Nothing -c Release -r $rid -o out/nothing -v q && dotnet build Calls -c Release -o out/calls -v q || return 1
  cd .. && here="$PWD"; [ -n "$x" ] && here=$(cygpath -m "$here")
  export KEPT_PROGRAM="$GITHUB_WORKSPACE/src/collab/src/kept/Proofmark.Cli.Tests.dll"; [ -n "$x" ] && KEPT_PROGRAM=$(cygpath -m "$KEPT_PROGRAM")
  ours="$here/client/out/installed/proofmark$x"; small=/usr/bin/true; [ -n "$x" ] && small=C:/Windows/System32/hostname.exe
  for app in p10 p200; do
    dotnet restore apps/$app/tests/Probe.Tests -v q; at="$here/apps/$app/tests/Probe.Tests"
    (cd "$at" && "$ours" test --times | tail -3)
    echo "=== calls: $app"
    dotnet client/out/calls/Calls.dll 200 20 "nothing=$at|$here/client/out/nothing/Nothing$x|" "two letters=$at|$here/client/out/nothing/Nothing$x|say" "a small program of the system=$at|$small|" "ours, only its version=$at|$ours|--version" "ours, test again=$at|$ours|test"
    (cd "$at" && for i in 1 2 3; do "$ours" test --times 2>&1 > /dev/null; done; "$ours" stop)
  done
}
tests=../../../collab/tests/Proofmark.Cli.Tests
if [ "$1" = build ]; then
  bash engine.sh && $python -X utf8 run.py build tools $apps || exit 1
  case "$2" in
    joined) client && base;;
    installed) installed && base;;
    holes) dotnet build $tests -v q -nologo -clp:NoSummary;;
    # 이어서 받을 고침들. 씨앗마다 다른 차례이고, 마지막에 모두 처음으로 되돌린다.
    chain) for seed in 1 2 3; do $python -X utf8 chain.py 100 $seed || exit 1; done;;
  esac
  exit
fi
case "$2" in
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
  installed)
    against p10,p200 start,again,edit,edit-test 15
    against p10,p200 first 2
    against weak again 2
    calls;;
  kinds)
    # 돌리지 않고 센다. 해시와 늘어서는 차례는 새 프로세스 100개에서 견준다.
    go A=1 "kinds ${apps#orders }"
    go TIMES=100 "orders"
    go A=1 "seeds";;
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
echo "끝"
