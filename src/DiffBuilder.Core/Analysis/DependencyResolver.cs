using DiffBuilder.Core.Models;
using DiffBuilder.Core.Parsing;

namespace DiffBuilder.Core.Analysis;

public static class DependencyResolver
{
	public static (IReadOnlyList<CsProject> Affected, IReadOnlyList<CsProject> References) ResolveTransitiveDependencies(
		IReadOnlyList<CsProject> affectedProjects,
		BuildModule module,
		string repoPath)
	{
		// Collect all known projects in the module
		var allProjects = new Dictionary<string, CsProject>(StringComparer.OrdinalIgnoreCase);
		foreach (var solution in module.Solutions)
		{
			foreach (var projPath in solution.ProjectPaths)
			{
				if (allProjects.ContainsKey(projPath) || !File.Exists(projPath))
					continue;

				try
				{
					allProjects[projPath] = CsProjectParser.Parse(projPath, repoPath);
				}
				catch
				{
					// skip unparseable projects
				}
			}
		}

		// Track which projects are directly affected
		var affectedSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		var result = new Dictionary<string, CsProject>(StringComparer.OrdinalIgnoreCase);
		var queue = new Queue<string>();

		foreach (var proj in affectedProjects)
		{
			affectedSet.Add(proj.AbsolutePath);
			result[proj.AbsolutePath] = proj;
			foreach (var refPath in proj.ProjectReferencePaths)
				queue.Enqueue(refPath);
		}

		// BFS through ProjectReference dependencies
		while (queue.Count > 0)
		{
			var path = queue.Dequeue();
			if (result.ContainsKey(path))
				continue;

			if (allProjects.TryGetValue(path, out var project))
			{
				result[path] = project;
				foreach (var refPath in project.ProjectReferencePaths)
					queue.Enqueue(refPath);
			}
			else if (File.Exists(path))
			{
				// Project from outside this module's solutions — parse it on-demand
				try
				{
					var parsed = CsProjectParser.Parse(path, repoPath);
					result[path] = parsed;
					foreach (var refPath in parsed.ProjectReferencePaths)
						queue.Enqueue(refPath);
				}
				catch
				{
					// skip
				}
			}
		}

		var affected = new List<CsProject>();
		var references = new List<CsProject>();

		foreach (var proj in result.Values)
		{
			if (affectedSet.Contains(proj.AbsolutePath))
				affected.Add(proj);
			else
				references.Add(proj);
		}

		return (affected, references);
	}
}
