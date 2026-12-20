using Tests.Infrastructure;

namespace Tests;

public sealed class LogicalBitwiseTests : IDisposable
{
	private readonly CompilerRunner _compiler = new();

	[Fact]
	public void LogicalAndBitwiseValues_CompilesRunsAndPrintsExpectedOutput()
	{
		string exePath = _compiler.Compile("LogicalBitwise", ["LogicalBitwiseValues.cev"]);

		string[] expectedLines =
		[
			"1",
			"7",
			"6",
			"1",
			"7",
			"6",
			"1",
			"1",
			"1",
			"1",
			"1",
			"1",
			"0",
			"1",
			"0",
			"1",
			"1",
			"0",
			"0",
			"0",
			"1",
			"1",
			"1",
			"0",
			"1",
			"1",
			"1",
			"0",
			"1",
			"0",
			"1",
		];

		TestAssertions.AssertOutputLines(exePath, _compiler.WorkDir, expectedLines);
	}

	[Theory]
	[InlineData(-1, "1\nR0\n3\n4\nR0\n5\n6\nR1\n7\nR0\n10\nR1\n12\n13\nR1\n14\n15\nR0\n16\nR1\n19\n21\nR1\n22\nR1\n100\nB\n101\nB\n102\nB\nEND1\nEND2\nK\n301\nK\nEND3\nM\n401\nEND4")]
	[InlineData(5, "1\n2\nR0\n3\nR0\n5\nR0\n7\nR0\n10\nR1\n12\n13\nR1\n14\n15\nR0\n16\nR1\n19\n21\nR1\n22\nR1\n100\nB\n101\nB\n102\nB\nEND1\nEND2\nK\n301\nK\nEND3\nM\n401\nEND4")]
	[InlineData(15, "1\n2\nR0\n3\nR0\n5\nR0\n7\n8\nR0\n10\n11\nR0\n12\nR1\n14\nR1\n16\nR1\n19\n21\nR1\n22\nR1\n100\nB\n101\nB\n102\nB\nEND1\nEND2\nK\n301\nK\nEND3\nM\n401\nEND4")]
	public void LogicalShortCircuit_EvaluatesInExpectedOrder(int pivot, string expectedOutput)
	{
		string exePath = _compiler.Compile("LogicalBitwise", ["LogicalShortCircuit.cev"]);

		string[] expectedLines = expectedOutput.Split('\n');

		TestAssertions.AssertOutputLines(
			exePath,
			_compiler.WorkDir,
			expectedLines,
			standardInput: pivot + "\n");
	}

	public void Dispose()
	{
		_compiler.Dispose();
		GC.SuppressFinalize(this);
	}
}
