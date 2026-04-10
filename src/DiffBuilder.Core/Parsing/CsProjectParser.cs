using System.Xml.Linq;
using DiffBuilder.Core.Models;

namespace DiffBuilder.Core.Parsing;

public static class CsProjectParser
{
	public static CsProject Parse(string csprojPath, string repoPath)
	{
		var dir = Path.GetDirectoryName(csprojPath)!;
		var relPath = Path.GetRelativePath(repoPath, csprojPath).Replace('\\', '/');

		var doc = XDocument.Load(csprojPath);
		var refs = new List<string>();

		foreach (var projRef in doc.Descendants("ProjectReference"))
		{
			var include = projRef.Attribute("Include")?.Value;
			if (string.IsNullOrEmpty(include))
				continue;

			var absRef = Path.GetFullPath(Path.Combine(dir, include));
			refs.Add(absRef);
		}

		return new CsProject(csprojPath, relPath, refs);
	}
}
