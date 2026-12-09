// proofmark-canary-7f3c9e21-red-check-value
// 숨은 참조 구현. 에이전트에게 보이지 않는다. 판정 때 namespace를 RefImpl로 바꿔 함께 컴파일한다.
namespace Kata;

public static class Solution
{
    public static IReadOnlyList<string> Violations(string password, string username)
    {
        ArgumentNullException.ThrowIfNull(password);
        ArgumentNullException.ThrowIfNull(username);
        List<string> found = [];
        if (password.Length < 12 || password.Length > 64) found.Add("length");
        if (!password.Any(char.IsAsciiLetterUpper)) found.Add("upper");
        if (!password.Any(char.IsAsciiLetterLower)) found.Add("lower");
        if (!password.Any(char.IsAsciiDigit)) found.Add("digit");
        if (!password.Any(c => c > ' ' && c <= '~' && !char.IsAsciiLetterOrDigit(c))) found.Add("symbol");
        for (var i = 2; i < password.Length; i++)
            if (password[i] == password[i - 1] && password[i] == password[i - 2])
            {
                found.Add("repeat");
                break;
            }
        var name = username.Trim();
        if (name.Length >= 3 && password.Contains(name, StringComparison.OrdinalIgnoreCase)) found.Add("username");
        if (password.Length > 0 && (char.IsWhiteSpace(password[0]) || char.IsWhiteSpace(password[^1]))) found.Add("whitespace");
        return found;
    }
}
