using Tests.Infrastructure;

namespace Tests;

public sealed class UnsafeModifierTests : IDisposable
{
	private readonly CompilerRunner _compiler = new();

	[Fact]
	public void UnsafeModifier_CallsInsideUnsafeContextsRunAndPrintExpectedOutput()
	{
		string exePath = _compiler.Compile("Unsafe", ["UnsafeModifier.cev"]);

		string[] expectedLines =
		[
			"22",
		];

		TestAssertions.AssertOutputLines(exePath, _compiler.WorkDir, expectedLines);
	}

	[Fact]
	public void UnsafeConstructorAndDestructorBodiesCompileAndRun()
	{
		string exePath = _compiler.Compile("Unsafe", ["UnsafeModifierCtorDtor.cev"]);

		string[] expectedLines =
		[
			"11",
		];

		TestAssertions.AssertOutputLines(exePath, _compiler.WorkDir, expectedLines);
	}

	public void Dispose()
	{
		_compiler.Dispose();
		GC.SuppressFinalize(this);
	}
}
