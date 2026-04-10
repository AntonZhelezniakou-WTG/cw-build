using System.Xml.Linq;
using DiffBuilder.Core.Models;

namespace DiffBuilder.Core.Parsing;

public static class BuildXmlParser
{
	static readonly XNamespace Ns = "http://wisetechglobal.com/DevTools/Build.xsd";

	public static BuildModule Parse(string buildXmlPath, string repoPath)
	{
		var dir = Path.GetDirectoryName(buildXmlPath)!;
		var name = Path.GetRelativePath(repoPath, dir).Replace('\\', '/');
		if (name == ".")
			name = string.Empty;

		var doc = XDocument.Load(buildXmlPath);
		var root = doc.Root!;

		var solutions = ParseSolutions(root, dir, repoPath);
		var submodules = ParseSubmodules(root);
		var dependencies = ParseDependencies(root);

		return new BuildModule(name, dir, buildXmlPath, solutions, submodules, dependencies);
	}

	static List<SolutionInfo> ParseSolutions(XElement root, string moduleDir, string repoPath)
	{
		var results = new List<SolutionInfo>();

		// <Solutions><Solution Filename="..."/>
		var solutionsElement = root.Element(Ns + "Solutions");
		if (solutionsElement is not null)
		{
			foreach (var sol in solutionsElement.Elements(Ns + "Solution"))
			{
				var filename = sol.Attribute("Filename")?.Value;
				if (string.IsNullOrEmpty(filename))
					continue;

				var absPath = Path.GetFullPath(Path.Combine(moduleDir, filename));
				if (!File.Exists(absPath))
					continue;

				var relPath = Path.GetRelativePath(repoPath, absPath).Replace('\\', '/');
				var projectPaths = SolutionParser.Parse(absPath);
				results.Add(new SolutionInfo(absPath, relPath, projectPaths));
			}
		}

		// <BuildDefinitions><DotNet>path</DotNet>
		var buildDefs = root.Element(Ns + "BuildDefinitions");
		if (buildDefs is not null)
		{
			foreach (var dotnet in buildDefs.Elements(Ns + "DotNet"))
			{
				var path = dotnet.Value?.Trim();
				if (string.IsNullOrEmpty(path))
					continue;

				var absPath = Path.GetFullPath(Path.Combine(moduleDir, path));
				if (!File.Exists(absPath))
					continue;

				var relPath = Path.GetRelativePath(repoPath, absPath).Replace('\\', '/');
				var projectPaths = SolutionParser.Parse(absPath);
				results.Add(new SolutionInfo(absPath, relPath, projectPaths));
			}
		}

		return results;
	}

	static List<string> ParseSubmodules(XElement root)
	{
		var submodulesElement = root.Element(Ns + "Submodules");
		if (submodulesElement is null)
			return [];

		return submodulesElement
			.Elements(Ns + "Submodule")
			.Select(e => e.Value.Trim())
			.Where(v => v.Length > 0)
			.ToList();
	}

	static List<DependencyCopy> ParseDependencies(XElement root)
	{
		var depsElement = root.Element(Ns + "Dependencies");
		if (depsElement is null)
			return [];

		var results = new List<DependencyCopy>();
		foreach (var dep in depsElement.Elements(Ns + "Dependency"))
		{
			foreach (var copy in dep.Elements(Ns + "Copy"))
			{
				var source = copy.Attribute("Source")?.Value;
				if (string.IsNullOrEmpty(source))
					continue;

				var target = copy.Attribute("Target")?.Value;
				results.Add(new DependencyCopy(source, target));
			}
		}

		return results;
	}
}
