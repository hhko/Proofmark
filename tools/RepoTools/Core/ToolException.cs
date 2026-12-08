namespace RepoTools.Core;

/// <summary>사용자에게 한 줄 오류로 보여 줄 실패. 스택 트레이스 없이 종료 코드 1로 끝난다.</summary>
internal sealed class ToolException(string message) : Exception(message);
