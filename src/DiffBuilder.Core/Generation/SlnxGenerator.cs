using System.Xml.Linq;
using DiffBuilder.Core.Models;
using Serilog;

namespace DiffBuilder.Core.Generation;

public static class SlnxGenerator
{
	public static void Write(BuildStep step, bool includeSolutionOrderDependencies = false)
	{
		var baseDir = step.Module.DirectoryPath;
		var allProjects = step.Projects.Concat(step.ReferenceProjects).ToList();

		Dictionary<string, List<string>> dependencies;

		if (includeSolutionOrderDependencies)
		{
			// Map each project to its solution index (Build.xml declaration order)
			var solutionIndex = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
			for (var i = 0; i < step.Module.Solutions.Count; i++)
			{
				foreach (var projPath in step.Module.Solutions[i].ProjectPaths)
					solutionIndex.TryAdd(projPath, i);
			}

			dependencies = BuildSolutionOrderDependencies(allProjects, solutionIndex, baseDir);
		}
		else
		{
			dependencies = [];
		}

		// Generate slnx
		var solutionElement = new XElement("Solution");

		foreach (var proj in step.Projects.OrderBy(p => p.AbsolutePath, StringComparer.OrdinalIgnoreCase))
		{
			var relPath = Path.GetRelativePath(baseDir, proj.AbsolutePath);
			solutionElement.Add(CreateProjectElement(relPath, dependencies));
		}

		if (step.ReferenceProjects.Count > 0)
		{
			var folder = new XElement("Folder", new XAttribute("Name", "/.references/"));
			foreach (var proj in step.ReferenceProjects.OrderBy(p => p.AbsolutePath, StringComparer.OrdinalIgnoreCase))
			{
				var relPath = Path.GetRelativePath(baseDir, proj.AbsolutePath);
				folder.Add(CreateProjectElement(relPath, dependencies));
			}
			solutionElement.Add(folder);
		}

		new XDocument(solutionElement).Save(step.UpdateSlnxPath);
		Log.Debug("SlnxGenerator: wrote {Path} ({Changed} changed, {Ref} referenced, {Deps} solution-order deps)",
			step.UpdateSlnxPath, step.Projects.Count, step.ReferenceProjects.Count, dependencies.Count);
	}

	/// <summary>
	/// For each pair of consecutive solutions (per Build.xml order), creates dependencies
	/// from every project in the later solution to every project in the earlier solution.
	/// This ensures MSBuild respects Build.xml solution ordering.
	/// </summary>
	static Dictionary<string, List<string>> BuildSolutionOrderDependencies(
		IReadOnlyList<CsProject> allProjects,
		Dictionary<string, int> solutionIndex,
		string baseDir)
	{
		// Group projects by solution index, sorted by index
		var groups = allProjects
			.Select(p => (Project: p, Index: solutionIndex.GetValueOrDefault(p.AbsolutePath, int.MaxValue)))
			.GroupBy(x => x.Index)
			.OrderBy(g => g.Key)
			.Select(g => g.Select(x => x.Project).ToList())
			.ToList();

		var deps = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);

		for (var i = 1; i < groups.Count; i++)
		{
			var previousGroup = groups[i - 1];
			var currentGroup = groups[i];

			// Each project in current group depends on all projects in previous group
			var prevRelPaths = previousGroup
				.Select(p => Path.GetRelativePath(baseDir, p.AbsolutePath))
				.ToList();

			foreach (var proj in currentGroup)
			{
				var relPath = Path.GetRelativePath(baseDir, proj.AbsolutePath);
				if (!deps.TryGetValue(relPath, out var list))
					deps[relPath] = list = [];
				list.AddRange(prevRelPaths);
			}
		}

		return deps;
	}

	static XElement CreateProjectElement(string relPath, Dictionary<string, List<string>> dependencies)
	{
		var elem = new XElement("Project", new XAttribute("Path", relPath));

		if (dependencies.TryGetValue(relPath, out var deps))
		{
			foreach (var dep in deps)
				elem.Add(new XElement("Dependency", new XAttribute("Project", dep)));
		}

		return elem;
	}
}
