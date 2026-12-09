// proofmark-canary-7f3c9e21-red-check-value
// 숨은 참조 구현. 에이전트에게 보이지 않는다. 판정 때 namespace를 RefImpl로 바꿔 함께 컴파일한다.
namespace Kata;

public static class Solution
{
    public static string Normalize(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        var absolute = path.StartsWith('/');
        var names = new List<string>();
        foreach (var part in path.Split('/'))
        {
            if (part.Length == 0 || part == ".") continue;
            if (part == "..")
            {
                if (names.Count > 0 && names[^1] != "..") names.RemoveAt(names.Count - 1);
                else if (!absolute) names.Add("..");
                continue;
            }
            names.Add(part);
        }
        var body = string.Join('/', names);
        if (absolute) return "/" + body;
        return body.Length == 0 ? "." : body;
    }
}
