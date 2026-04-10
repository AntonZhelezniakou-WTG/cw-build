using DiffBuilder.Core.Models;
using DiffBuilder.Core.Parsing;

namespace DiffBuilder.Core.Analysis;

public sealed class ProjectMapper
{
	readonly string _repoPath;
	readonly IReadOnlyList<BuildModule> _modules;
	readonly Dictionary<string, CsProject> _projectCache = new(StringComparer.OrdinalIgnoreCase);

	public ProjectMapper(string repoPath, IReadOnlyList<BuildModule> modules)
	{
		_repoPath = repoPath;
		_modules = modules;
	}

	public MappingResult Map(IReadOnlyList<ChangedFile> changedFiles)
	{
		var affectedProjects = new Dictionary<string, (CsProject Project, SolutionInfo Solution, BuildModule Module)>(
			StringComparer.OrdinalIgnoreCase);
		var qglModules = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

		foreach (var file in changedFiles)
		{
			var absPath = Path.GetFullPath(Path.Combine(_repoPath, file.RelativePath));
			var module = FindOwningModule(absPath);
			if (module is null)
				continue;

			var (project, solution) = FindOwningProject(absPath, module);
			if (project is not null && solution is not null)
			{
				affectedProjects.TryAdd(project.AbsolutePath, (project, solution, module));
			}
			else
			{
				// Loose file — module needs QGL full build
				qglModules.Add(module.DirectoryPath);
			}
		}

		return new MappingResult(
			affectedProjects.Values.ToList(),
			qglModules);
	}

	BuildModule? FindOwningModule(string absPath)
	{
		BuildModule? best = null;
		foreach (var module in _modules)
		{
			if (absPath.StartsWith(module.DirectoryPath, StringComparison.OrdinalIgnoreCase)
				&& (best is null || module.DirectoryPath.Length > best.DirectoryPath.Length))
			{
				best = module;
			}
		}
		return best;
	}

	(CsProject? Project, SolutionInfo? Solution) FindOwningProject(string absPath, BuildModule module)
	{
		CsProject? bestProject = null;
		SolutionInfo? bestSolution = null;
		var bestDirLen = -1;

		foreach (var solution in module.Solutions)
		{
			foreach (var projPath in solution.ProjectPaths)
			{
				var project = GetOrParseProject(projPath);
				if (project is null)
					continue;

				var projDir = Path.GetDirectoryName(project.AbsolutePath)!;
				if (absPath.StartsWith(projDir, StringComparison.OrdinalIgnoreCase)
					&& projDir.Length > bestDirLen)
				{
					bestProject = project;
					bestSolution = solution;
					bestDirLen = projDir.Length;
				}
			}
		}

		return (bestProject, bestSolution);
	}

	CsProject? GetOrParseProject(string csprojPath)
	{
		if (_projectCache.TryGetValue(csprojPath, out var cached))
			return cached;

		if (!File.Exists(csprojPath))
		{
			_projectCache[csprojPath] = null!;
			return null;
		}

		try
		{
			var project = CsProjectParser.Parse(csprojPath, _repoPath);
			_projectCache[csprojPath] = project;
			return project;
		}
		catch
		{
			_projectCache[csprojPath] = null!;
			return null;
		}
	}
}

public sealed record MappingResult(
	IReadOnlyList<(CsProject Project, SolutionInfo Solution, BuildModule Module)> AffectedProjects,
	IReadOnlySet<string> QglModulePaths);
