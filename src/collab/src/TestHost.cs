using System.Collections.Concurrent;

namespace Proofmark.Cli;

/// <summary>
/// 구현을 돌린 테스트 호스트 하나(#226). Folder는 테스트 앱의 출력 폴더, App은 그 앱의 어셈블리 이름이다. Runs는 그 프로세스가 불러온 property가 있는 어셈블리마다 하나다: 실행(결과 파일의 run),
/// 빌드, 파일의 자리. Started는 그 프로세스가 시작한 시각(UTC의 Ticks)이다. 호스트가 자신을 알리는 길은 아직 들어오지 않았다(#275).
/// </summary>
internal sealed record TestHost(string Folder, string App, string Process, string Entry, string Directory, string Base, IReadOnlyList<string> Arguments,
    IReadOnlyDictionary<string, string> Environment, ConcurrentDictionary<Guid, (Guid Build, string Location)> Runs, long Started);
