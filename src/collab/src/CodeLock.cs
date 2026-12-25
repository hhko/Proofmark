using System.Collections.Concurrent;
using System.Security.Cryptography;

namespace Proofmark.Cli;

/// <summary>
/// 사본에서 실행에 쓰이는 파일(<see cref="AppImage.IsCode"/>)을 쓰거나 지우거나 이름을 바꿀 수 없게 열어 둔다(#226). 끝난 뒤에 견주는 것으로는 바꿨다가 되돌린 것을 모르고, 올라간 DLL도 이름은 바꿀 수 있다.
/// 연 뒤에 내용을 견주므로 그 뒤로는 틈이 없다. 호스트를 띄우기 전에 연다: .NET은 우리 훅이 돌기 전에 deps.json과 시작 어셈블리를 읽는다. 열린 파일이 든 폴더도 이름을 바꿀 수 없다.
/// 다른 OS의 잠금은 지키지 않는 프로그램을 막지 못하므로 Windows에서만 열고, 거기서는 끝난 뒤에 견준다(<see cref="AppImage.ChangedCode"/>).
/// </summary>
internal sealed class CodeLock : IDisposable
{
    readonly ConcurrentDictionary<string, (FileStream File, byte[] Hash)> held = [with(AppImage.Names)];

    public bool Has(string name) => held.ContainsKey(name);

    public byte[]? HashOf(string name) => held.TryGetValue(name, out var known) ? known.Hash : null;

    /// <summary>내용이 <paramref name="want"/>와 같은 것만 계속 열어 둔다.</summary>
    public void Keep(AppImage.Content want)
    {
        foreach (var (name, (file, hash)) in held)
        {
            if (want.Files.TryGetValue(name, out var part) && hash.AsSpan().SequenceEqual(part.Hash)) continue;
            held.TryRemove(name, out _);
            file.Dispose();
        }
    }

    /// <summary>
    /// 아직 열지 않은 것을 연다. 열어 보니 있어야 할 내용이 아닌 것 하나를 돌려준다. <paramref name="started"/> 뒤에 쓰인 것은 테스트가 만든 것이라 다시 쓸 수 있어야 하므로 열지 않는다.
    /// </summary>
    public string? Take(string folder, AppImage.Content want, DateTime started)
    {
        if (!OperatingSystem.IsWindows()) return null;
        ConcurrentBag<string> changed = [];
        Parallel.ForEach(want.Files.Where(entry => entry.Value.Written < started && AppImage.IsCode(entry.Key) && !Has(entry.Key)), entry =>
        {
            try
            {
                var file = AppImage.Patiently(() => new FileStream(Path.Combine(folder, entry.Key), FileMode.Open, FileAccess.Read, FileShare.Read, 1, FileOptions.SequentialScan));
                var hash = SHA256.HashData(file);
                if (!hash.AsSpan().SequenceEqual(entry.Value.Hash)) changed.Add(entry.Key);
                held[entry.Key] = (file, hash);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                changed.Add(entry.Key);
            }
        });
        return changed.Order(StringComparer.Ordinal).FirstOrDefault();
    }

    public void Dispose()
    {
        foreach (var (file, _) in held.Values) file.Dispose();
        held.Clear();
    }
}
