using Tests.Infrastructure;

namespace Tests;

public sealed class NumericOpsTests : IDisposable
{
	private readonly CompilerRunner _compiler = new();

	[Fact]
	public void NumericOps_CompilesRunsAndPrintsExpectedOutput()
	{
		string exePath = _compiler.Compile("NumericOps", ["NumericOps.cev"]);

		string[] expectedLines =
		[
			"300",
			"3000",
			"60000",
			"120",
			"1",
			"1",
			"1",
			"-3",
			"9.50",
			"3.75",
			"3.75",
			"7",
			"3.00",
			"7.00",
			"1.25",
			"1",
			"1",
			"1",
			"44",
			"1",
		];

		TestAssertions.AssertOutputLines(exePath, _compiler.WorkDir, expectedLines);
	}

	public void Dispose()
	{
		_compiler.Dispose();
		GC.SuppressFinalize(this);
	}
}
