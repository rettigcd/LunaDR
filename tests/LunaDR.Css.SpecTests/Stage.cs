namespace LunaDR.CssSpecTests;

/// <summary>
/// The build stages of spec.md's "Build order", used as the "Stage" trait on every test, so one stage can be run on its own:
/// <c>dotnet test --filter Stage=2.Unscramble</c>.
/// </summary>
internal static class Stage {
	public const string Name = "Stage";
	public const string Given = "0.Given";
	public const string UnlockErrors = "1.UnlockErrors";
	public const string Unscramble = "2.Unscramble";
	public const string AttackPattern = "3.AttackPattern";
	public const string CryptKey = "4.CryptKey";
	public const string Unlock = "5.Unlock";
}
