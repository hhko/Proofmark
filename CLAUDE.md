@AGENTS.md

# Claude Code 전용

## 코드 색인 (codebase-memory-mcp)

머신 로컬이며 버전 관리하지 않습니다(`.mcp.json`은 git이 무시). 설정 순서:
1. v0.12.1 릴리스 실행 파일을 설치하고 PATH에 두거나 `CBM_EXE`로 가리킵니다.
2. 환경 변수 `CBM_CACHE_DIR`(인덱스), `CBM_RUNTIME_DIR`(런타임 설정)을 나만 접근할 수 있는 폴더로 정합니다. 상위 폴더도 다른 사용자가 쓸 수 없어야 합니다. 이 도구는 Windows에서 폴더 권한을 검사하므로 거기서는 반드시 설정하고, 다른 OS에서는 설정하지 않으면 기본 위치를 씁니다.
3. `claude mcp add --scope project`로 등록하고, `dotnet tasks.cs -- reference index`로 `reference/<분류>/<저장소>`마다 색인합니다.
