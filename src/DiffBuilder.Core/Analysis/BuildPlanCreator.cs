using DiffBuilder.Core.Models;

namespace DiffBuilder.Core.Analysis;

public static class BuildPlanCreator
{
	public static BuildPlan Create(
		MappingResult mapping,
		IReadOnlyList<BuildModule> allModules,
		string repoPath)
	{
		// Group affected projects by module
		var projectsByModule = mapping.AffectedProjects
			.GroupBy(x => x.Module.DirectoryPath, StringComparer.OrdinalIgnoreCase)
			.ToDictionary(g => g.Key, g => g.ToList(), StringComparer.OrdinalIgnoreCase);

		var steps = new List<BuildStep>();

		foreach (var module in allModules)
		{
			var isQgl = mapping.QglModulePaths.Contains(module.DirectoryPath);
			var hasProjects = projectsByModule.ContainsKey(module.DirectoryPath);

			if (!isQgl && !hasProjects)
				continue;

			if (isQgl)
			{
				// QGL full build — no individual projects
				var slnxPath = Path.Combine(module.DirectoryPath, ".update.slnx");
				steps.Add(new BuildStep(module, BuildStepKind.QglFullBuild, [], [], slnxPath));
			}
			else
			{
				var affectedProjects = projectsByModule[module.DirectoryPath]
					.Select(x => x.Project)
					.ToList();

				// Resolve transitive dependencies
				var (affected, references) = DependencyResolver.ResolveTransitiveDependencies(
					affectedProjects, module, repoPath);

				var slnxPath = Path.Combine(module.DirectoryPath, ".update.slnx");
				steps.Add(new BuildStep(module, BuildStepKind.ProjectBuild, affected, references, slnxPath));
			}
		}

		// allModules is already sorted shallowest first; we need submodules (deepest) first
		steps.Reverse();

		return new BuildPlan(steps);
	}
}
