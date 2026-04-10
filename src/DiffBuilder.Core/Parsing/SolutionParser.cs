using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace DiffBuilder.Core.Parsing;

public static partial class SolutionParser
{
	public static IReadOnlyList<string> Parse(string solutionPath)
	{
		var ext = Path.GetExtension(solutionPath);
		return ext.Equals(".slnx", StringComparison.OrdinalIgnoreCase)
			? ParseSlnx(solutionPath)
			: ParseSln(solutionPath);
	}

	static List<string> ParseSlnx(string slnxPath)
	{
		var dir = Path.GetDirectoryName(slnxPath)!;
		var doc = XDocument.Load(slnxPath);
		var results = new List<string>();

		CollectProjects(doc.Root!, dir, results);

		return results;
	}

	static void CollectProjects(XElement element, string baseDir, List<string> results)
	{
		foreach (var proj in element.Elements("Project"))
		{
			var path = proj.Attribute("Path")?.Value;
			if (string.IsNullOrEmpty(path))
				continue;

			var absPath = Path.GetFullPath(Path.Combine(baseDir, path));
			if (absPath.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase) && File.Exists(absPath))
				results.Add(absPath);
		}

		foreach (var folder in element.Elements("Folder"))
			CollectProjects(folder, baseDir, results);
	}

	static List<string> ParseSln(string slnPath)
	{
		var dir = Path.GetDirectoryName(slnPath)!;
		var results = new List<string>();

		foreach (var line in File.ReadLines(slnPath))
		{
			var match = SlnProjectRegex().Match(line);
			if (!match.Success)
				continue;

			var relPath = match.Groups[1].Value;
			if (!relPath.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase))
				continue;

			var absPath = Path.GetFullPath(Path.Combine(dir, relPath));
			if (File.Exists(absPath))
				results.Add(absPath);
		}

		return results;
	}

	[GeneratedRegex("""^Project\(".*?"\)\s*=\s*".*?",\s*"(.*?)".*$""")]
	private static partial Regex SlnProjectRegex();
}
