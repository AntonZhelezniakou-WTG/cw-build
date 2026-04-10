using DiffBuilder.Core.Models;
using DiffBuilder.Core.Parsing;

namespace DiffBuilder.Core.Analysis;

public static class ModuleDiscovery
{
	public static IReadOnlyList<BuildModule> Discover(string repoPath)
	{
		var buildXmlFiles = Directory.EnumerateFiles(repoPath, "Build.xml", SearchOption.AllDirectories);

		var modules = new List<BuildModule>();
		foreach (var path in buildXmlFiles)
		{
			try
			{
				modules.Add(BuildXmlParser.Parse(path, repoPath));
			}
			catch (Exception ex)
			{
				Console.Error.WriteLine($"Warning: Failed to parse {path}: {ex.Message}");
			}
		}

		// Sort by directory depth (shallowest first)
		modules.Sort((a, b) => a.DirectoryPath.Length.CompareTo(b.DirectoryPath.Length));

		return modules;
	}
}
