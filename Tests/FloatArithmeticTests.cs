using Tests.Infrastructure;

namespace Tests;

public sealed class FloatArithmeticTests : IDisposable
{
	private readonly CompilerRunner _compiler = new();

	[Fact]
	public void FloatArithmetic_CompilesRunsAndPrintsExpectedOutput()
	{
		string exePath = _compiler.Compile("FloatArithmetic", ["FloatArithmetic.cev"]);

		string[] expectedLines =
		{
			"10.00",
			"5.00",
			"18.75",
			"3.00",
			"9.50",
			"7",
			"3.00",
			"1.00",
			"1",
			"0",
			"1",
			"1",
			"3.50",
			"3",
		};

		TestAssertions.AssertOutputLines(exePath, _compiler.WorkDir, expectedLines);
	}

	public void Dispose()
	{
		_compiler.Dispose();
		GC.SuppressFinalize(this);
	}
}
