namespace DiffBuilder.Core.Models;

public sealed record BuildPlan(IReadOnlyList<BuildStep> Steps, IReadOnlyList<string> UncoveredFiles);

public sealed record BuildStep(
	BuildModule Module,
	BuildStepKind Kind,
	IReadOnlyList<CsProject> Projects,
	IReadOnlyList<CsProject> ReferenceProjects,
	string UpdateSlnxPath);

public enum BuildStepKind
{
	ProjectBuild,
	QglFullBuild,
}
