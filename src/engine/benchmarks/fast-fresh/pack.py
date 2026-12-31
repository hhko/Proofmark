"""시제품을 글 파일 셋으로 묶거나 푼다. python pack.py <묶을 폴더>  |  python pack.py unpack   (묶은 폴더 안에서)"""
import pathlib, shutil, subprocess, sys
F = pathlib.Path(__file__).resolve().parent
APPS = 'mstest shop state leaks seeds weak10 time clocks effects xunit nunit tunit'.split()  # 나머지는 apps.py가 만든다
if sys.argv[1] == 'unpack':
    for part in (F / 'bundle.txt').read_text(encoding='utf-8').split('\n=====FILE ')[1:]:
        name, text = part.split('\n', 1)
        path = F / name; path.parent.mkdir(parents=True, exist_ok=True); path.write_text(text, encoding='utf-8', newline='\n')
    subprocess.run([sys.executable, '-X', 'utf8', 'apps.py'], cwd=F, check=True)
    sys.exit()
to = pathlib.Path(sys.argv[1]); to.mkdir(parents=True, exist_ok=True)
files = [F / n for n in ('apps.py', 'run.py', 'cold.py', 'chain.py', 'match.py', 'engine.sh', 'trial.sh', 'Directory.Build.props', 'Directory.Build.targets', 'Directory.Packages.props', '.editorconfig')]
files += [*(F / 'driver').glob('*.cs'), F / 'driver/driver.csproj', F / 'hook/Hook.cs', F / 'hook/WrongAnswer.cs', F / 'hook/hook.csproj', F / 'after/cold/judge246/Program.cs', F / 'after/cold/judge246/project.xml', F / 'tool-apps/project.xml', F / 'tool-apps/Program.cs', *(F / 'odd').glob('*.cs'), F / 'odd/table.txt', *(F / 'orders').glob('*.cs'), F / 'orders/orders.csproj', F / 'libraries/Program.cs', F / 'libraries/libraries.csproj']
files += [F / 'client' / n for n in ('Directory.Build.props', 'Directory.Build.targets', 'Directory.Packages.props', 'Command/Program.cs', 'Command/project.xml', 'Nothing/Program.cs', 'Nothing/project.xml', 'Shim/project.xml', 'Installed/Program.cs', 'Installed/project.xml', 'Calls/Program.cs', 'Calls/project.xml')]
files += [*sorted((F / 'server').glob('*.cs')), F / 'server/server.csproj', *sorted((F / 'server/edit').glob('*.cs'))]
for a in APPS: files += [f for f in (F / 'apps' / a).rglob('*') if f.suffix in ('.cs', '.csproj') and not {'bin', 'obj'} & set(f.relative_to(F).parts)]
(to / 'bundle.txt').write_text(''.join(f'\n=====FILE {f.relative_to(F).as_posix()}\n{f.read_text(encoding="utf-8")}' for f in files), encoding='utf-8', newline='\n')
subprocess.run(['git', '-C', str(F / 'repo'), 'add', '-N', 'src'], check=True)
patch = subprocess.run(['git', '-C', str(F / 'repo'), 'diff'], check=True, capture_output=True).stdout
(to / 'engine.patch').write_bytes(patch); shutil.copy(__file__, to / 'pack.py')
print(len(files), 'files', *(f'{p.name} {p.stat().st_size}' for p in sorted(to.iterdir())))
