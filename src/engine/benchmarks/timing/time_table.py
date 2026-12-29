# 시간 표(#275, #239, #276). 앱마다 셋을 번갈아 잰다.
#   only  dotnet test만
#   now   PR #274의 방법: 사용자의 테스트가 끝난 뒤에 틀린 코드를 돌린다
#   new   새 방법: 사용자의 테스트 옆에서 함께 준비하고 돌린다
# 사용자와 같은 조건이다: Proofmark(엔진, 생성기, CLI)는 Release DLL이고, 앱은 Debug이며, 빌드도 함께 잰다.
# 쓰는 법: python time_table.py --now <사본> --new <사본> --work <폴더> [--rounds 5] [--cores 0] [--out <파일>] 앱…
import argparse, collections, ctypes, glob, json, os, re, shutil, sqlite3, statistics, subprocess, sys, threading, time

HERE = os.path.dirname(os.path.abspath(__file__)).replace('\\', '/')
WINDOWS = os.name == 'nt'
parser = argparse.ArgumentParser()
parser.add_argument('--now', required=True)
parser.add_argument('--new', required=True)
parser.add_argument('--work', required=True)
parser.add_argument('--rounds', type=int, default=5)
parser.add_argument('--cores', type=int, default=0)
parser.add_argument('--out', default='')
parser.add_argument('apps', nargs='+')
given = parser.parse_args()
TREES = {'now': os.path.abspath(given.now).replace('\\', '/'), 'new': os.path.abspath(given.new).replace('\\', '/')}
WORK = os.path.abspath(given.work).replace('\\', '/')
DATA = f'{WORK}/data'
COLUMNS = {'only': 'new', 'now': 'now', 'new': 'new'}
# 프로젝트 파일의 본. 두 방법마다 다른 DLL을 가리키게 채워 쓴다. 그대로는 빌드되지 않으므로 csproj라고 부르지 않는다.
PROJECT = 'project.xml'


def read(path):
    with open(path, encoding='utf-8-sig') as f: return f.read()


def write(path, text):
    os.makedirs(os.path.dirname(path), exist_ok=True)
    with open(path, 'w', encoding='utf-8', newline='\n') as f: f.write(text)


def say(*words): print(*words, flush=True)


def fail(why, output=b''):
    say('FAILED', why, output.decode('utf-8', 'replace')[-3000:])
    sys.exit(1)


# ---- 앱 ----

def fill(text, tree):
    return text.replace('@ENGINE@', f'{TREES[tree]}/src/engine').replace('@PRODUCTS@', f'{WORK}/{tree}/products').replace('@DATA@', DATA)


def build(folder):
    made = subprocess.run(['dotnet', 'build', folder, '-v', 'q', '--nologo'], capture_output=True, stdin=subprocess.DEVNULL, cwd=WORK)
    if made.returncode: fail('build ' + folder, made.stdout)


def products(tree):
    for at, _, files in os.walk(f'{HERE}/products'):
        for name in files:
            path = f'{at}/{name}'.replace('\\', '/')
            folder = at.replace('\\', '/').replace(f'{HERE}/products', f'{WORK}/{tree}/products')
            write(f'{folder}/{os.path.basename(folder) + ".csproj" if name == PROJECT else name}', fill(read(path), tree))
    # 프로젝트가 아니라 DLL로 참조하는 것이 있어 먼저 빌드한다.
    build(f'{WORK}/{tree}/products/Hub')


def shop(tree):
    """저장소의 예제. 소스를 그대로 옮기고 Proofmark의 참조만 DLL로 바꾼다."""
    folder, engine = f'{WORK}/{tree}/shop', f'{TREES[tree]}/src/engine'
    shutil.copytree(f'{TREES[tree]}/examples/order-service', folder, ignore=shutil.ignore_patterns('bin', 'obj'))
    write(f'{folder}/Directory.Build.props', '<Project><PropertyGroup><TargetFramework>net11.0</TargetFramework><LangVersion>15</LangVersion><Nullable>enable</Nullable><ImplicitUsings>enable</ImplicitUsings></PropertyGroup></Project>\n')
    project = f'{folder}/tests/OrderService.Tests/OrderService.Tests.csproj'
    text = read(project)
    text, engines = re.subn(r'<ProjectReference Include="[^"]*Proofmark\.csproj"\s*/>', lambda _: f'<Reference Include="Proofmark"><HintPath>{engine}/src/bin/Release/net11.0/Proofmark.dll</HintPath></Reference>', text)
    text, makers = re.subn(r'<ProjectReference Include="[^"]*Proofmark\.Generators\.csproj"[^>]*/>', lambda _: f'<Analyzer Include="{engine}/gen/bin/Release/netstandard2.0/Proofmark.Generators.dll" />', text)
    if engines != 1 or makers != 1: fail('the references of the example')
    if 'Proofmark.targets' not in text: text = text.replace('</Project>', f'<Import Project="{engine}/src/build/Proofmark.targets" /></Project>')
    write(project, text)
    return os.path.dirname(project)


def app(name, tree):
    if name == 'shop': folder = shop(tree)
    else:
        folder = f'{WORK}/{tree}/{name}.Tests'
        for file in os.listdir(f'{HERE}/apps/{name}'): write(f'{folder}/{name + ".Tests.csproj" if file == PROJECT else file}', fill(read(f'{HERE}/apps/{name}/{file}'), tree))
    build(folder)
    return folder


def empty(folder):
    os.makedirs(folder, exist_ok=True)
    for file in glob.glob(folder + '/*'): os.remove(file)


def seed_files():
    empty(f'{DATA}/Out/in')
    write(f'{DATA}/Out/in/seed.txt', '7')
    write(f'{DATA}/Out/source.txt', '5')


def database(path, *commands):
    made = sqlite3.connect(path)
    for command in commands: made.execute(command)
    made.commit()
    made.close()


def seed_db():
    empty(f'{DATA}/Db/in')
    database(f'{DATA}/Db/in/a.db', 'create table seed(v)', 'insert into seed values(7)')


def seed_ef():
    # 칸들이 DB 하나를 함께 쓴다. 맞는 코드로 한 번 만든 것을 떠 두고, 돌 때마다 그것으로 되돌린다: 앞 칸이 남긴 것이 다음 칸의 판정을 바꾸지 않는다.
    empty(f'{DATA}/EF/in')
    if os.path.exists(f'{DATA}/EF/first'): shutil.copyfile(f'{DATA}/EF/first', f'{DATA}/EF/in/ef.db')


CLEAN = {'files': seed_files, 'db': seed_db, 'EF': seed_ef}


def make(name):
    for folder in ('Hold', 'Stage', 'NearCount', 'Webkestrel', 'Webtest', 'Webfactory', 'Out', 'Db', 'EF', 'S3', 'S10'): os.makedirs(f'{DATA}/{folder}/in', exist_ok=True)
    if name in ('S3', 'S10') and not os.path.exists(f'{DATA}/{name}/in/pre.db'):
        database(f'{DATA}/{name}/in/pre.db', 'create table t(id,v)', 'insert into t values(7,7)')
        os.utime(f'{DATA}/{name}/in/pre.db', (1.7e9, 1.7e9))
    folders = {tree: app(name, tree) for tree in TREES}
    if name == 'EF':
        seed_ef()
        subprocess.run(['dotnet', 'test', '--project', folders['new']], capture_output=True, stdin=subprocess.DEVNULL, cwd=WORK)
        shutil.copyfile(f'{DATA}/EF/in/ef.db', f'{DATA}/EF/first')
    return folders


# ---- 재기 ----

if WINDOWS:
    from ctypes import wintypes
    k32 = ctypes.WinDLL('kernel32', use_last_error=True)

    class Accounting(ctypes.Structure): _fields_ = [('user', ctypes.c_longlong), ('kernel', ctypes.c_longlong), ('a', ctypes.c_longlong), ('b', ctypes.c_longlong), ('c', wintypes.DWORD), ('d', wintypes.DWORD), ('e', wintypes.DWORD), ('f', wintypes.DWORD)]
    class Ids(ctypes.Structure): _fields_ = [('assigned', wintypes.DWORD), ('count', wintypes.DWORD), ('ids', ctypes.c_size_t * 512)]
    class Memory(ctypes.Structure): _fields_ = [('cb', wintypes.DWORD), ('faults', wintypes.DWORD)] + [(x, ctypes.c_size_t) for x in ('peakws', 'ws', 'a', 'b', 'c', 'd', 'page', 'peakpage', 'private')]
    k32.CreateJobObjectW.restype = wintypes.HANDLE
    k32.AssignProcessToJobObject.argtypes = [wintypes.HANDLE, wintypes.HANDLE]
    k32.QueryInformationJobObject.argtypes = [wintypes.HANDLE, ctypes.c_int, ctypes.c_void_p, wintypes.DWORD, ctypes.c_void_p]
    k32.OpenProcess.restype = wintypes.HANDLE
    k32.OpenProcess.argtypes = [wintypes.DWORD, wintypes.BOOL, wintypes.DWORD]
    k32.K32GetProcessMemoryInfo.argtypes = [wintypes.HANDLE, ctypes.c_void_p, wintypes.DWORD]
    k32.CloseHandle.argtypes = [wintypes.HANDLE]
    k32.GetCurrentProcess.restype = wintypes.HANDLE
    k32.SetProcessAffinityMask.argtypes = [wintypes.HANDLE, ctypes.c_size_t]


class Meter:
    """시킨 프로그램과 그 자손이 쓴 프로세서 시간의 합과, 한때 함께 쥔 가장 큰 메모리(자기만 쓰는 것). 컴파일러의 서버처럼 나무 밖에 남는 것은 빠진다."""
    def __init__(self, process):
        self.process, self.peak, self.over = process, 0, threading.Event()
        if WINDOWS:
            self.job = k32.CreateJobObjectW(None, None)
            k32.AssignProcessToJobObject(self.job, int(process._handle))
        else:
            import resource
            self.usage = lambda: sum(resource.getrusage(resource.RUSAGE_CHILDREN)[:2])
            self.before = self.usage()
        self.thread = threading.Thread(target=self.look)
        self.thread.start()

    def look(self):
        while not self.over.wait(.1): self.peak = max(self.peak, self.memory())

    def memory(self):
        total = 0
        if WINDOWS:
            ids = Ids()
            k32.QueryInformationJobObject(self.job, 3, ctypes.byref(ids), ctypes.sizeof(ids), None)
            for i in range(ids.count):
                handle = k32.OpenProcess(0x1000 | 0x10, False, ids.ids[i])
                if not handle: continue
                memory = Memory()
                memory.cb = ctypes.sizeof(memory)
                if k32.K32GetProcessMemoryInfo(handle, ctypes.byref(memory), memory.cb): total += memory.private
                k32.CloseHandle(handle)
            return total
        parents = {}
        for entry in os.listdir('/proc'):
            if entry.isdigit():
                try:
                    with open(f'/proc/{entry}/stat') as f: parents[int(entry)] = int(f.read().rpartition(')')[2].split()[1])
                except OSError: pass
        for pid in parents:
            at = pid
            while at and at != self.process.pid: at = parents.get(at, 0)
            if not at: continue
            try:
                with open(f'/proc/{pid}/statm') as f: sizes = f.read().split()
                total += (int(sizes[1]) - int(sizes[2])) * 4096
            except (OSError, IndexError): pass
        return total

    def end(self):
        self.over.set()
        self.thread.join()
        if not WINDOWS: return self.usage() - self.before, self.peak / 2**20
        accounting = Accounting()
        k32.QueryInformationJobObject(self.job, 1, ctypes.byref(accounting), ctypes.sizeof(accounting), None)
        k32.CloseHandle(self.job)
        return (accounting.user + accounting.kernel) / 1e7, self.peak / 2**20


def verdicts(output):
    """S_는 증명되어야 하는 것, W_는 증명되면 안 되는 것, N_은 어느 쪽도 좋은 것이다. 이름에 표시가 없는 것(예제)은 맞는 것이다."""
    names = collections.Counter()
    for one in json.loads(output)['properties']:
        name = one['id'].split('.')[-1]
        names[(name[0] if name[1:2] == '_' else 'S') + ('+' if one['verdict'] == 'proven' else '-')] += 1
    return ' '.join(f'{k}:{n}' for k, n in sorted(names.items()))


def measure(column, name, folder):
    CLEAN.get(name, lambda: None)()
    tree = TREES[COLUMNS[column]]
    command = ['dotnet', 'test', '--project', folder] if column == 'only' else ['dotnet', 'exec', f'{tree}/src/collab/src/bin/Release/net11.0/Proofmark.Cli.dll', 'test', '--', '--project', folder]
    start = time.perf_counter()
    process = subprocess.Popen(command, stdout=subprocess.PIPE, stderr=subprocess.PIPE, stdin=subprocess.DEVNULL, cwd=WORK)
    meter = Meter(process)
    output, errors = process.communicate()
    seconds = time.perf_counter() - start
    cpu, memory = meter.end()
    errors = errors.decode('utf-8', 'replace')
    result = dict(app=name, column=column, total=round(seconds, 2), test=round(seconds, 2), cpu=round(cpu, 1), memory=round(memory), exit=process.returncode, verdicts='')
    if column != 'only':
        took = re.search(r'dotnet test took ([\d.]+) s', errors)
        result['test'] = float(took[1]) if took else None
        try: result['verdicts'] = verdicts(output)
        except (ValueError, KeyError): result['verdicts'] = '?? ' + (output.decode('utf-8', 'replace') + errors)[-600:]
        result['says'] = says(errors, result)
    elif process.returncode: result['verdicts'] = 'exit ' + str(process.returncode)
    return result


def says(errors, result):
    """도구가 스스로 잰 시간과, 뜻밖의 값(뒤가 길거나, 맞는 것이 증명되지 않음)의 까닭."""
    lines = [line for line in errors.splitlines() if line.startswith('proofmark: ')]
    # 명령이 스스로 말한 시간보다 훨씬 오래 걸렸으면 무엇을 헛되이 기다린 것이다(한도가 10초인 것이 여럿 있다).
    told = re.search(r'dotnet test took ([\d.]+) s; [^(]*? took ([\d.]+) s', errors)
    lost = result['total'] - sum(map(float, told.groups())) if told else 0
    odd = result['test'] is None or result['total'] - result['test'] > 8 or (result['column'] == 'new' and 'S-' in result['verdicts'])
    return [line[11:600] for line in lines if 'dotnet test took' in line or (odd and '.W_' not in line and '.N_' not in line)][:12] + ([f'LOST {lost:.1f} s that the command does not explain'] if lost > 5 else [])


subprocess.run(['dotnet', 'build-server', 'shutdown'], capture_output=True, stdin=subprocess.DEVNULL)
if given.cores:
    # 자식은 이 제한을 물려받는다. 컴파일러의 서버도 이 뒤에 새로 뜬다.
    if WINDOWS: k32.SetProcessAffinityMask(k32.GetCurrentProcess(), (1 << given.cores) - 1)
    else: os.sched_setaffinity(0, set(range(given.cores)))
os.makedirs(WORK, exist_ok=True)
# 앱은 저장소 밖의 사용자 프로젝트처럼 빌드한다: dotnet test의 방식만 물려받고, 저장소의 빌드 설정은 물려받지 않는다.
shutil.copyfile(f'{TREES["new"]}/global.json', f'{WORK}/global.json')
for name in ('Directory.Build.props', 'Directory.Build.targets'): write(f'{WORK}/{name}', '<Project />\n')
for tree in TREES: products(tree)
made = {name: make(name) for name in given.apps}
say('built', time.strftime('%H:%M:%S'), 'cores', given.cores or os.cpu_count())
for name, folders in made.items():
    for column, tree in COLUMNS.items():
        one = measure(column, name, folders[tree])
        say(f'warm {name:11} {column:5} {one["total"]:7.2f} {one["verdicts"]}')
        for line in one.get('says', []): say('     ', line)
results = []
for turn in range(given.rounds):
    for name, folders in made.items():
        for column in list(COLUMNS)[::1 if turn % 2 == 0 else -1]:
            one = measure(column, name, folders[COLUMNS[column]])
            results.append(dict(one, round=turn + 1))
            say(f'{turn + 1} {name:11} {column:5} {one["total"]:7.2f} (test {one["test"]}) cpu {one["cpu"]} memory {one["memory"]} {one["verdicts"]}')
            for line in one.get('says', []): say('     ', line)
            if given.out: write(given.out, json.dumps(results, ensure_ascii=False, indent=1))
say(f'{"app":11} ' + ' '.join(f'{c:>24}' for c in COLUMNS))
for name in made:
    of = lambda column, key: [one[key] for one in results if one['app'] == name and one['column'] == column and one[key] is not None] or [float('nan')]
    say(f'{name:11} ' + ' '.join(f'{statistics.median(of(c, "total")):8.1f} [{min(of(c, "total")):5.1f}-{max(of(c, "total")):5.1f}]' for c in COLUMNS))
    say(f'{"  test":11} ' + ' '.join(f'{statistics.median(of(c, "test")):8.1f}' + ' ' * 14 for c in COLUMNS))
    say(f'{"  cpu/MB":11} ' + ' '.join(f'{statistics.median(of(c, "cpu")):8.0f} / {statistics.median(of(c, "memory")):5.0f}' + ' ' * 6 for c in COLUMNS))
    for column in COLUMNS:
        if column != 'only': say(f'  {column}: {sorted({one["verdicts"] for one in results if one["app"] == name and one["column"] == column})}')
