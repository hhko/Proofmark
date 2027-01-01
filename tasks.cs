#!/usr/bin/env -S dotnet --
#:include tools/RepoTools/Commits/CommitMessage.cs
#:include tools/RepoTools/Commits/CommitsCommands.cs
#:include tools/RepoTools/Commits/Evidence.cs
#:include tools/RepoTools/Commits/Rounds.cs
#:include tools/RepoTools/Core/Args.cs
#:include tools/RepoTools/Core/Cli.cs
#:include tools/RepoTools/Core/DocSyntax.cs
#:include tools/RepoTools/Core/Hooks.cs
#:include tools/RepoTools/Core/Links.cs
#:include tools/RepoTools/Llm/LlmCommands.cs
#:include tools/LlmRun/Live.cs
#:include tools/LlmRun/Subjects.cs
#:include tools/RepoTools/Core/Msg.cs
#:include tools/RepoTools/Core/Proc.cs
#:include tools/RepoTools/Core/Repo.cs
#:include tools/RepoTools/Core/Rules.cs
#:include tools/RepoTools/Core/ToolException.cs
#:include tools/RepoTools/Experiments/Experiments.cs
#:include tools/RepoTools/Experiments/ExperimentsCommands.cs
#:include tools/RepoTools/Experiments/ExperimentsDoc.cs
#:include tools/RepoTools/Github/GithubCommands.cs
#:include tools/RepoTools/Glossary/Glossary.cs
#:include tools/RepoTools/Glossary/GlossaryCommands.cs
#:include tools/RepoTools/Glossary/GlossaryDoc.cs
#:include tools/RepoTools/Ids/DecisionsDoc.cs
#:include tools/RepoTools/Ids/Ids.cs
#:include tools/RepoTools/Ids/IdsCommands.cs
#:include tools/RepoTools/Ids/ReviewChecks.cs
#:include tools/RepoTools/Interview/Interview.cs
#:include tools/RepoTools/Interview/InterviewCommands.cs
#:include tools/RepoTools/Interview/InterviewDoc.cs
#:include tools/RepoTools/Layout/Layout.cs
#:include tools/RepoTools/Layout/LayoutCommands.cs
#:include tools/RepoTools/Layout/LayoutDoc.cs
#:include tools/RepoTools/Matrix/Matrix.cs
#:include tools/RepoTools/Matrix/MatrixCommands.cs
#:include tools/RepoTools/Matrix/MatrixDoc.cs
#:include tools/RepoTools/Matrix/Plan.cs
#:include tools/RepoTools/Quality/Quality.cs
#:include tools/RepoTools/Quality/QualityCommands.cs
#:include tools/RepoTools/Quality/RoadmapDoc.cs
#:include tools/RepoTools/Reference/ReferenceCommands.cs
#:include tools/RepoTools/Reference/Sources.cs
#:include tools/RepoTools/Reference/SourcesDoc.cs
#:include tools/RepoTools/Schemas/SchemaCommands.cs
#:include tools/RepoTools/Tutorials/TutorialCommands.cs
#:include tools/RepoTools/Tutorials/Tutorials.cs

// 저장소 작업의 단일 진입점입니다. 로직은 tools/RepoTools에 있고, 이 파일은 그 소스를 함께 컴파일해 인자를 넘기기만 합니다.
// Windows: dotnet tasks.cs -- <명령>    Linux, macOS: ./tasks.cs <명령>    명령 목록: dotnet tasks.cs -- help
// #:include는 와일드카드 없이 파일마다 적습니다(와일드카드는 빌드 캐시를 끕니다). 셸 스크립트(.sh, .ps1)는 두지 않습니다.
return await RepoTools.Core.Cli.RunAsync(args);
