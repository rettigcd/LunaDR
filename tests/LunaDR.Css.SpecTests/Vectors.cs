namespace LunaDR.CssSpecTests;

/// <summary>Reads the known-answer vector files in Vectors/ (copied next to the test assembly). Lines starting with '#' are comments.</summary>
internal static class Vectors {
	public static IEnumerable<string[]> Read(string file) =>
		File.ReadLines(Path.Combine(AppContext.BaseDirectory, "Vectors", file))
			.Select(l => l.Trim())
			.Where(l => l.Length > 0 && !l.StartsWith('#'))
			.Select(l => l.Split(' ', StringSplitOptions.RemoveEmptyEntries));
}
